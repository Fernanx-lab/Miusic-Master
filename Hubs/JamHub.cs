using Microsoft.AspNetCore.SignalR;
using ImageMagick;
using MiusicMaster.Models;
using MiusicMaster.Services;

namespace MiusicMaster.Hubs;

public class JamHub(RoomManager rooms, MetadataService metadata, YouTubeDataService youtube, ILogger<JamHub> logger, RoomEntryGuard guard, Soundboard soundboard) : Hub
{
    private string? ClientIp()
    {
        var ip = Context.GetHttpContext()?.Connection.RemoteIpAddress;
        return ip is { IsIPv4MappedToIPv6: true } ? ip.MapToIPv4().ToString() : ip?.ToString();
    }

    // ---------- Entrar / sair ----------

    public async Task<JoinResult> CreateRoom(string name)
    {
        await HandleLeave();
        var (room, me) = rooms.CreateRoom(Context.ConnectionId, name, guard.TryVoter(Context) ?? guard.TryBrowser(Context), ClientIp());
        await Groups.AddToGroupAsync(Context.ConnectionId, room.Code);
        logger.LogInformation("Sala criada");
        lock (room.Sync) return new JoinResult(me.Id, room.Snapshot(), room.Messages.ToArray(), me.MediaToken);
    }

    public async Task<JoinResult> JoinRoom(string code, string name)
    {
        var browser = guard.Browser(Context);
        var target = guard.Resolve(browser, () => code is { Length: <= 12 } ? rooms.Get(code) : null);
        await HandleLeave();
        var (room, me, notice) = rooms.JoinRoom(Context.ConnectionId, target, name, guard.TryVoter(Context) ?? browser, ClientIp());
        await Groups.AddToGroupAsync(Context.ConnectionId, room.Code);
        await Clients.OthersInGroup(room.Code).SendAsync("ChatMessage", room.Code, notice);
        await Broadcast(room);
        lock (room.Sync) return new JoinResult(me.Id, room.Snapshot(), room.Messages.ToArray(), me.MediaToken);
    }

    public async Task LeaveRoom()
    {
        await HandleLeave();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        await HandleLeave();
        await base.OnDisconnectedAsync(exception);
    }

    private async Task HandleLeave()
    {
        var (room, notice, newHost, voteNotice) = rooms.LeaveCurrent(Context.ConnectionId);
        if (room is null) return;
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, room.Code);
        if (notice is null) return;
        await Clients.Group(room.Code).SendAsync("ChatMessage", room.Code, notice);
        if (newHost is not null)
            await Clients.Group(room.Code).SendAsync("Notice", $"{newHost} agora é o host.");
        await Broadcast(room, voteNotice);
    }

    public async Task SendMessage(string text, string? gif)
    {
        var (code, message) = rooms.SendMessage(Context.ConnectionId, text, gif);
        await Clients.Group(code).SendAsync("ChatMessage", code, message);
    }

    public Task Reply(string text, string? gif, long replyTo) =>
        SendChat(rooms.SendMessage(Context.ConnectionId, text, gif, replyTo));

    public Task CreatePoll(string question, string[] options) =>
        SendChat(rooms.CreatePoll(Context.ConnectionId, question, options));

    public Task VotePoll(long id, int option) =>
        SendChat(rooms.UpdatePoll(Context.ConnectionId, id, option));

    public Task ClosePoll(long id) => SendChat(rooms.UpdatePoll(Context.ConnectionId, id, null));

    public async Task PlaySound(string name)
    {
        var clip = soundboard.Find(name ?? "") ?? throw new HubException("Som não encontrado.");
        var result = rooms.PlaySound(Context.ConnectionId, clip);
        await Clients.Group(result.Code).SendAsync("ChatSound", result.Code, clip.Url);
        await SendChat(result);
    }

    public Task SetSounds(bool enabled) => Broadcast(rooms.SetSounds(Context.ConnectionId, enabled));

    private Task SendChat((string Code, ChatMessage Message) result) =>
        Clients.Group(result.Code).SendAsync("ChatMessage", result.Code, result.Message);

    public async Task ReactToMessage(long id, string emoji)
    {
        var (code, message) = rooms.ReactToMessage(Context.ConnectionId, id, emoji);
        await Clients.Group(code).SendAsync("ChatMessage", code, message);
    }

    public async Task DeleteMessage(long id)
    {
        var (code, message) = rooms.DeleteMessage(Context.ConnectionId, id);
        await Clients.Group(code).SendAsync("ChatMessage", code, message);
    }

    // ---------- Fila ----------

    public async Task AddTrack(string url)
    {
        rooms.EnsureCanAdd(Context.ConnectionId);
        if (url is null || url.Length > 500 || !MusicLinkParser.TryParse(url, out var link) || link is null)
            throw new HubException("Link não reconhecido. Use um link do YouTube, YouTube Music ou Spotify.");

        var meta = await metadata.FetchAsync(link, Context.ConnectionAborted);
        var room = rooms.AddTrack(Context.ConnectionId, link, meta);
        await Broadcast(room);
    }

    /// <summary>Busca músicas no YouTube pelo nome.</summary>
    public async Task<IReadOnlyList<YouTubeSearchResult>> SearchYouTube(string query)
    {
        rooms.EnsureCanAdd(Context.ConnectionId);
        return await youtube.SearchAsync(query ?? "", Context.ConnectionAborted);
    }

    /// <summary>Coloca na fila as músicas de uma playlist do YouTube / YouTube Music.</summary>
    public async Task<ImportResult> ImportPlaylist(string url)
    {
        if (url is null || url.Length > 500 || !MusicLinkParser.TryParsePlaylist(url, out var playlistId, out var isMusic))
            throw new HubException("Link de playlist não reconhecido.");
        if (playlistId.StartsWith("RD"))
            throw new HubException("Mixes automáticos do YouTube não podem ser importados. Use uma playlist criada por alguém.");
        if (playlistId is "LL" or "WL" or "LM")
            throw new HubException("Essa playlist é privada da sua conta. Crie uma playlist pública ou não listada.");

        rooms.EnsureCanImport(Context.ConnectionId);
        var items = await youtube.GetPlaylistAsync(playlistId, RoomManager.MaxQueue, Context.ConnectionAborted);
        if (items.Count == 0) throw new HubException("A playlist está vazia ou só tem vídeos privados.");

        var provider = isMusic ? Provider.YouTubeMusic : Provider.YouTube;
        var tracks = items.Select(i => (
            new ParsedLink(provider, i.VideoId, isMusic
                ? $"https://music.youtube.com/watch?v={i.VideoId}"
                : $"https://www.youtube.com/watch?v={i.VideoId}"),
            new TrackMetadata(i.Title, i.Channel, i.Thumbnail)));

        var (room, added, stopped) = rooms.AddTracks(Context.ConnectionId, tracks);
        if (added > 0) await Broadcast(room);
        logger.LogInformation("Playlist {Playlist} importada: {Added} de {Total}", playlistId, added, items.Count);
        return new ImportResult(added, items.Count, stopped);
    }

    public async Task RemoveTrack(string trackId)
    {
        await Broadcast(rooms.RemoveTrack(Context.ConnectionId, trackId));
    }

    public async Task MoveTrack(string trackId, int newIndex)
    {
        await Broadcast(rooms.MoveTrack(Context.ConnectionId, trackId, newIndex));
    }

    // ---------- Reprodução ----------

    public async Task Play() => await Broadcast(rooms.Play(Context.ConnectionId));

    public async Task Pause() => await Broadcast(rooms.Pause(Context.ConnectionId));

    public async Task Seek(double seconds) => await Broadcast(rooms.Seek(Context.ConnectionId, seconds));

    public async Task Skip() => await Broadcast(rooms.Skip(Context.ConnectionId));

    public async Task SkipOwnTrack(string trackId) =>
        await Broadcast(rooms.SkipOwnTrack(Context.ConnectionId, trackId));

    public Task SetBandVisible(bool visible) => Broadcast(rooms.SetBandVisible(Context.ConnectionId, visible));

    public async Task Dance(int mask)
    {
        var room = rooms.Dance(Context.ConnectionId, mask);
        if (room == null) return;

        // Agrupa também os cliques simultâneos dos demais participantes.
        await Task.Delay(80);
        DancePulse[] pulses;
        lock (room.Sync) pulses = room.Dance.Snapshot(flush: true);
        if (pulses.Length > 0) await Clients.Group(room.Code).SendAsync("DancePulse", room.Code, pulses);
    }

    public async Task SetAutoSkipDislikes(bool enabled) =>
        await Broadcast(rooms.SetAutoSkipDislikes(Context.ConnectionId, enabled));

    public RankedTrack[] Ranking(bool liked) => rooms.Ranking(Context.ConnectionId, liked);

    public RankedTrack[] WeeklyRanking() => rooms.Ranking(Context.ConnectionId, true, true);

    public async Task QueueWeekly(string trackId) =>
        await Broadcast(rooms.QueueRanked(Context.ConnectionId, trackId, true, true));

    public async Task SetResenha(bool enabled) => await Broadcast(rooms.SetResenha(Context.ConnectionId, enabled));

    public async Task SetResenhaWeekly(bool weekly) => await Broadcast(rooms.SetResenhaWeekly(Context.ConnectionId, weekly));

    public Task SetDiscovery(bool enabled) => Broadcast(rooms.SetDiscovery(Context.ConnectionId, enabled));

    public Task QueueDiscovered(string videoId) => Broadcast(rooms.QueueDiscovered(Context.ConnectionId, videoId));

    public async Task Roulette(bool draw) => await Broadcast(rooms.Roulette(Context.ConnectionId, draw));

    public async Task QueueRanked(string trackId, bool liked) =>
        await Broadcast(rooms.QueueRanked(Context.ConnectionId, trackId, liked));

    public async Task React(string trackId, int choice)
    {
        var (room, totals, skipped) = rooms.React(Context.ConnectionId, trackId, choice, guard.TryVoter(Context));
        if (totals is null) return;
        await Clients.Group(room.Code).SendAsync("Reactions", totals, choice);
        if (!skipped) return;
        await Broadcast(room);
        await Clients.Group(room.Code).SendAsync("Notice", $"A sala pulou a música por rejeição de pelo menos {Room.ApprovalPercent}%.");
    }

    public async Task PlayTrack(string trackId) => await Broadcast(rooms.PlayTrack(Context.ConnectionId, trackId));

    public async Task TrackEnded(string trackId)
    {
        var room = rooms.TrackEnded(Context.ConnectionId, trackId);
        if (room is not null) await Broadcast(room);
    }

    /// <summary>Chamado periodicamente pelo host para manter todos alinhados.</summary>
    public async Task SyncPosition(double seconds, bool playing)
    {
        var (room, isHost) = rooms.SyncPosition(Context.ConnectionId, seconds, playing);
        if (isHost)
            await Clients.OthersInGroup(room.Code).SendAsync("PositionSync", seconds, playing);
    }

    // ---------- Host ----------

    public async Task SetPermission(string participantId, string permission, bool value)
    {
        var room = rooms.SetPermission(Context.ConnectionId, participantId, permission, value);
        await Broadcast(room);
    }

    public async Task SetDefaultPermission(string permission, bool value)
    {
        var room = rooms.SetDefaultPermission(Context.ConnectionId, permission, value);
        await Broadcast(room);
    }

    public async Task Kick(string participantId)
    {
        var (room, kicked, voteNotice) = rooms.Kick(Context.ConnectionId, participantId);
        await Clients.Client(kicked.ConnectionId).SendAsync("Kicked");
        await Groups.RemoveFromGroupAsync(kicked.ConnectionId, room.Code);
        await Clients.Group(room.Code).SendAsync("Notice", $"{kicked.Name} foi removido da sala.");
        await Broadcast(room, voteNotice);
    }

    public async Task ProposeHost(string hostId)
    {
        var (room, notice) = rooms.ProposeHost(Context.ConnectionId, hostId);
        await Broadcast(room, notice);
    }

    public async Task VoteHost(Guid proposalId, bool support)
    {
        var (room, notice) = rooms.VoteHost(Context.ConnectionId, proposalId, support);
        await Broadcast(room, notice);
    }

    public async Task ProposeRedCard(string hostId, string targetId)
    {
        if (string.IsNullOrEmpty(targetId)) throw new HubException("Escolha um participante.");
        var (room, notice) = rooms.ProposeHost(Context.ConnectionId, hostId, targetId);
        await Broadcast(room, notice);
    }

    public async Task TransferHost(string participantId)
    {
        var room = rooms.TransferHost(Context.ConnectionId, participantId);
        var newHost = room.Participants.FirstOrDefault(p => p.IsHost);
        await Clients.Group(room.Code).SendAsync("Notice", $"{newHost?.Name} agora é o host.");
        await Broadcast(room);
    }

    // Partes pequenas respeitam o limite de 8 KB de cada mensagem SignalR.
    public async Task SetPhoto(string participantId, IAsyncEnumerable<byte[]> chunks)
    {
        const int maxBytes = 48 * 1024;
        using var data = new MemoryStream();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Context.ConnectionAborted);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        await foreach (var chunk in chunks.WithCancellation(timeout.Token))
        {
            if (chunk is not { Length: > 0 } || data.Length + chunk.Length > maxBytes)
                throw new HubException("A foto precisa ter até 48 KB.");
            data.Write(chunk);
        }

        var bytes = data.ToArray();
        if (bytes is not [0xff, 0xd8, 0xff, ..]) throw new HubException("Foto inválida.");
        try
        {
            using var image = new MagickImage();
            image.Ping(bytes, new MagickReadSettings { Format = MagickFormat.Jpeg });
            if (image.Width != image.Height || image.Width is 0 or > 320)
                throw new HubException("A foto deve ser quadrada e ter até 320 pixels.");
            image.Read(bytes, MagickFormat.Jpeg);
            image.Strip();
            image.Quality = 80;
            bytes = image.ToByteArray(MagickFormat.Jpeg);
            if (bytes.Length > maxBytes) throw new HubException("Escolha uma foto mais simples.");
        }
        catch (MagickException)
        {
            throw new HubException("Não foi possível abrir a foto.");
        }
        await Broadcast(rooms.SetPhoto(Context.ConnectionId, participantId, new(Guid.NewGuid(), bytes)));
    }

    public async Task RemovePhoto(string participantId) =>
        await Broadcast(rooms.SetPhoto(Context.ConnectionId, participantId, null));

    public async Task Rename(string name)
    {
        if (rooms.Rename(Context.ConnectionId, name) is { } room) await Broadcast(room);
    }

    private async Task Broadcast(Room room, ChatMessage? notice = null)
    {
        if (notice != null) await Clients.Group(room.Code).SendAsync("ChatMessage", room.Code, notice);
        RoomState snapshot;
        lock (room.Sync) { snapshot = room.Snapshot(); }
        await Clients.Group(room.Code).SendAsync("StateUpdated", snapshot);
    }
}
