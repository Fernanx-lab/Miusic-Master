using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using MiusicMaster.Models;

namespace MiusicMaster.Services;

/// <summary>Estado em memória de todas as salas. Toda regra de permissão vive aqui.</summary>
public partial class RoomManager(StickerStore stickers, RankingStore rankingStore)
{
    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    // Limites para ninguém lotar o servidor ou a fila dos outros.
    public const int MaxRooms = 100;
    public const int MaxParticipantsPerRoom = 50;
    public const int MaxQueue = 200;
    public const int MaxQueuedPerPerson = 15;
    private const int MaxHistory = 50;
    private const int MaxChatMessages = 200;
    private const double MaxPositionSeconds = 24 * 3600;
    private readonly ConcurrentDictionary<string, Room> _rooms = new();
    private readonly ConcurrentDictionary<string, (string Code, string ParticipantId)> _connections = new();

    // Credencial individual de mídia, válida somente enquanto a pessoa participa da sala.
    private readonly ConcurrentDictionary<Guid, Room> _mediaSessions = new();

    public Room? MediaRoom(HttpRequest request) =>
        Guid.TryParse(request.Headers["X-Media-Token"], out var token)
            && _mediaSessions.TryGetValue(token, out var room) ? room : null;

    internal Room? Get(string code) =>
        _rooms.TryGetValue(Normalize(code), out var room) ? room : null;

    public List<RoomPreview> ActiveRooms()
    {
        var previews = new List<RoomPreview>();
        foreach (var room in _rooms.Values.OrderBy(r => r.CreatedAt))
        {
            lock (room.Sync)
            {
                if (room.Participants.Count == 0) continue;
                TrackPreview? track = null;
                if (room.Current is { } current)
                {
                    var thumbnail = current.Thumbnail;
                    if (thumbnail is null && current.Provider != Provider.Spotify)
                        thumbnail = $"https://i.ytimg.com/vi/{current.ExternalId}/mqdefault.jpg";
                    track = new(current.Title, current.Author, thumbnail, room.IsPlaying);
                }
                previews.Add(new(room.Participants.Count, track));
            }
        }
        return previews;
    }

    public static string Normalize(string code) => (code ?? "").Trim().ToUpperInvariant();

    internal List<AdminRoom> AdminRooms(IReadOnlyDictionary<string, string> machineNames)
    {
        var snapshots = new List<AdminRoom>();
        foreach (var room in _rooms.Values.OrderBy(r => r.CreatedAt))
        {
            lock (room.Sync)
            {
                if (room.Participants.Count == 0) continue;
                var host = room.Participants.Find(p => p.Id == room.HostId);
                var participants = room.Participants.Select(p => new AdminRoomParticipant(p.Name, p.RemoteIpAddress,
                    p.Id == room.HostId, p.RemoteIpAddress is { } ip ? machineNames.GetValueOrDefault(ip) : null)).ToArray();
                snapshots.Add(new(room.Code, host?.Name, participants));
            }
        }
        return snapshots;
    }

    public (Room Room, Participant Me) CreateRoom(string connectionId, string name, Guid? browser = null, string? ipAddress = null)
    {
        name = CleanName(name);

        if (_rooms.Count >= MaxRooms)
            throw new HubException("O servidor já tem salas demais abertas. Entre em uma sala existente.");

        Room room;
        do
        {
            room = new Room { Code = GenerateCode() };
        } while (!_rooms.TryAdd(room.Code, room));

        var host = new Participant
        {
            BrowserId = browser,
            RemoteIpAddress = ipAddress,
            ConnectionId = connectionId,
            Name = name,
            IsHost = true,
            Permissions = Permissions.All()
        };

        lock (room.Sync)
        {
            room.HostId = host.Id;
            room.Participants.Add(host);
            _mediaSessions[host.MediaToken] = room;
        }
        _connections[connectionId] = (room.Code, host.Id);
        return (room, host);
    }

    public (Room Room, Participant Me, ChatMessage Notice) JoinRoom(string connectionId, Room room, string name,
        Guid? browser = null, string? ipAddress = null)
    {
        name = CleanName(name);

        var me = new Participant
        {
            BrowserId = browser,
            RemoteIpAddress = ipAddress,
            ConnectionId = connectionId,
            Name = name,
            Permissions = room.DefaultPermissions.Clone()
        };

        lock (room.Sync)
        {
            if (Get(room.Code) != room) throw new HubException("Essa sala foi encerrada.");
            if (room.Participants.Count >= MaxParticipantsPerRoom)
                throw new HubException("A sala está cheia.");
            me.RedCardUntil = room.RedCards.GetValueOrDefault(me.PersonId);
            room.Participants.Add(me);
            _mediaSessions[me.MediaToken] = room;
            _connections[connectionId] = (room.Code, me.Id);
            var notice = ParticipantNotice(room, me, "entrou na sala.");
            return (room, me, notice);
        }
    }

    /// <summary>Retorna a sala mesmo quando vazia para remover a conexão do grupo SignalR.</summary>
    public (Room? Room, ChatMessage? Notice, string? NewHost, ChatMessage? VoteNotice) LeaveCurrent(string connectionId)
    {
        if (!_connections.TryRemove(connectionId, out var entry)) return default;
        if (!_rooms.TryGetValue(entry.Code, out var room)) return default;

        lock (room.Sync)
        {
            var left = room.Participants.FirstOrDefault(p => p.Id == entry.ParticipantId);
            if (left is null) return (room, null, null, null);
            room.Participants.Remove(left);
            _mediaSessions.TryRemove(left.MediaToken, out _);
            RemoveParticipantFeedback(room, left);

            if (room.Participants.Count == 0)
            {
                foreach (var file in room.ChatImages.Values) file.Dispose();
                room.ChatImages.Clear();
                _rooms.TryRemove(room.Code, out _);
                return (room, null, null, null);
            }

            string? newHost = null;
            if (left.IsHost)
            {
                var next = room.Participants.OrderBy(p => p.JoinedAt).First();
                PromoteHost(room, next);
                newHost = next.Name;
            }
            var notice = ParticipantNotice(room, left, "abandonou os coleguinhas");
            return (room, notice, newHost, ReviewHostVote(room));
        }
    }

    public (string Code, ChatMessage Message) SendMessage(string connectionId, string? text, string? gif,
        long? replyTo = null, ChatPoll? poll = null, FileStream? image = null, Participant? uploader = null)
    {
        var (room, me) = Require(connectionId);
        text = text?.Trim() ?? "";
        if (text.Length > 500 || (text.Length == 0 && gif is null && image is null))
            throw new HubException("Escreva até 500 caracteres ou escolha um GIF.");

        if (gif is not null && !ValidGif(gif) && !stickers.ContainsUrl(gif))
            throw new HubException("Escolha um GIF da galeria.");

        lock (room.Sync)
        {
            if (!room.Participants.Contains(me)) throw new HubException("Você saiu da sala.");
            var now = DateTimeOffset.UtcNow;
            if (now - me.LastMessageAt < TimeSpan.FromMilliseconds(600))
                throw new HubException("Aguarde um instante para enviar outra mensagem.");
            if (replyTo != null && !room.Messages.Any(m => m.Id == replyTo && !m.Deleted && !m.IsNotice))
                throw new HubException("A mensagem original não está mais disponível.");
            var mentions = FindMentions(room, text);
            Guid? imageId = null;
            if (image != null)
            {
                if (me != uploader) throw new HubException("Você saiu da sala.");
                imageId = Guid.NewGuid();
                room.ChatImages.Add(imageId.Value, image);
            }
            me.LastMessageAt = now;
            var message = new ChatMessage(++room.LastMessageId, me.Id, me.Name, text, gif, now,
                ReplyTo: replyTo, Mentions: mentions, ImageId: imageId, Poll: poll);
            RememberMessage(room, message);
            return (room.Code, message);
        }
    }

    public (string Code, ChatMessage Message) DeleteMessage(string connectionId, long id)
    {
        var (room, me) = Require(connectionId);
        lock (room.Sync)
        {
            var index = room.Messages.FindIndex(m => m.Id == id);
            if (index < 0) throw new HubException("Essa mensagem já saiu do histórico.");
            var message = room.Messages[index];
            if (!room.Participants.Contains(me)) throw new HubException("Você saiu da sala.");
            if (message.IsNotice) throw new HubException("Avisos da sala não podem ser apagados.");
            if (message.AuthorId != me.Id && room.HostId != me.Id)
                throw new HubException("Você só pode apagar suas próprias mensagens.");
            if (message.Deleted) return (room.Code, message);
            ReleaseMessage(room, message);
            var deleted = new ChatMessage(id, message.AuthorId, message.Author, "", null, message.SentAt,
                Deleted: true, Revision: message.Revision + 1);
            room.Messages[index] = deleted;
            return (room.Code, deleted);
        }
    }

    public (string Code, ChatMessage Message) ReactToMessage(string connectionId, long id, string emoji)
    {
        var (room, me) = Require(connectionId);
        if (emoji is not ("😂" or "❤️" or "🔥" or "👏" or "👍" or "💀"))
            throw new HubException("Escolha uma das reações disponíveis.");
        lock (room.Sync)
        {
            if (!room.Participants.Contains(me)) throw new HubException("Você saiu da sala.");
            var index = room.Messages.FindIndex(m => m.Id == id && !m.Deleted && !m.IsNotice);
            if (index < 0) throw new HubException("Essa mensagem não está disponível.");
            var message = room.Messages[index];
            if (!room.MessageVotes.TryGetValue(id, out var votes)) room.MessageVotes[id] = votes = new();
            if (votes.GetValueOrDefault(me.PersonId) == emoji) votes.Remove(me.PersonId);
            else votes[me.PersonId] = emoji;
            var updated = message with {
                Reactions = votes.Values.CountBy(value => value).ToDictionary(),
                Revision = message.Revision + 1
            };
            room.Messages[index] = updated;
            return (room.Code, updated);
        }
    }

    private static bool ValidGif(string gif) =>
        gif is "/gifs/bis.gif" or "/gifs/amei.gif" or "/gifs/hit.gif" or "/gifs/dj.gif"
            or "/gifs/kkk.gif" or "/gifs/danca.gif"
        || System.Text.RegularExpressions.Regex.IsMatch(gif,
            @"\Ahttps://media\.gifsnap\.com/gifs/[A-Za-z0-9_-]{1,240}\.(gif|webp)\z")
        || (gif.Length <= 500 && System.Text.RegularExpressions.Regex.IsMatch(gif,
            @"\Ahttps://media[0-9]?\.tenor\.com/[A-Za-z0-9_-]+/[A-Za-z0-9_%-]+\.gif\z"))
        || (gif.Length <= 1024 && System.Text.RegularExpressions.Regex.IsMatch(gif,
            @"\Ahttps://media[0-4]?\.giphy\.com/media/(?:[a-zA-Z0-9_=-]+(?:\.[a-zA-Z0-9_=-]+)*/)*[a-zA-Z0-9_-]+\.gif(?:\?[a-zA-Z0-9_=&%.-]+)?\z"));

    // ---------- Fila ----------

    public RankedTrack[] Ranking(string connectionId, bool liked, bool weekly = false)
    {
        Require(connectionId);
        return rankingStore.Top(liked, weekly);
    }

    public Room QueueRanked(string connectionId, string trackId, bool liked, bool weekly = false)
    {
        var (room, me) = Require(connectionId);
        var track = rankingStore.Top(liked, weekly).FirstOrDefault(s => s.Track.Id == trackId)?.Track
            ?? throw new HubException("A música saiu do ranking.");
        lock (room.Sync)
        {
            var link = new ParsedLink(track.Provider, track.ExternalId, track.Url);
            var meta = new TrackMetadata(track.Title, track.Author, track.Thumbnail);
            Enqueue(room, me, NewTrack(link, meta, me));
        }
        return room;
    }

    public Room QueueDiscovered(string connectionId, string videoId)
    {
        var (room, me) = Require(connectionId);
        lock (room.Sync)
        {
            var suggestion = room.DiscoveryEnabled
                ? room.DiscoverySuggestions?.FirstOrDefault(song => song.VideoId == videoId)
                : null;
            if (suggestion is null) throw new HubException("A música saiu das sugestões.");
            if ((room.Current is { } current && MatchesYouTube(current)) || room.Queue.Any(MatchesYouTube))
                throw new HubException("Essa música já está na fila ou tocando.");

            var link = new ParsedLink(Provider.YouTube, suggestion.VideoId, $"https://www.youtube.com/watch?v={suggestion.VideoId}");
            var meta = new TrackMetadata(suggestion.Title, suggestion.Channel, suggestion.Thumbnail);
            Enqueue(room, me, NewTrack(link, meta, me));
        }
        return room;

        bool MatchesYouTube(Track track) => track.Provider != Provider.Spotify && track.ExternalId == videoId;
    }

    public Room AddTrack(string connectionId, ParsedLink link, TrackMetadata meta)
    {
        var (room, me) = Require(connectionId);
        lock (room.Sync) Enqueue(room, me, NewTrack(link, meta, me));
        return room;
    }

    private static void Enqueue(Room room, Participant me, Track track)
    {
        if (!room.Participants.Contains(me)) throw new HubException("Você saiu da sala.");
        Demand(me, nameof(Permissions.AddTracks), "adicionar músicas");
        if (room.Queue.Count >= MaxQueue)
            throw new HubException("A fila está cheia. Espere algumas músicas tocarem.");
        if (!me.IsHost && room.Queue.Count(t => t.AddedById == me.Id) >= MaxQueuedPerPerson)
            throw new HubException($"Você já tem {MaxQueuedPerPerson} músicas na fila. Espere algumas tocarem.");
        PlaceTrack(room, me, track);
    }

    private static void PlaceTrack(Room room, Participant me, Track track)
    {
        var priority = room.RouletteWinner == me.Id;
        if (priority) room.RouletteWinner = null;
        if (room.Current is null)
        {
            room.Current = track;
            room.SetPosition(0, true);
        }
        else if (priority) room.Queue.Insert(0, track);
        else room.Queue.Add(track);
    }

    /// <summary>Confere se a pessoa está numa sala e pode adicionar músicas (usado antes de gastar cota do YouTube).</summary>
    public void EnsureCanAdd(string connectionId)
    {
        var (_, me) = Require(connectionId);
        Demand(me, nameof(Permissions.AddTracks), "adicionar músicas");
    }

    /// <summary>Confere se a pessoa pode importar playlist (o host pode bloquear).</summary>
    public void EnsureCanImport(string connectionId)
    {
        var (_, me) = Require(connectionId);
        Demand(me, nameof(Permissions.AddTracks), "adicionar músicas");
        Demand(me, nameof(Permissions.ImportPlaylists), "importar playlists");
    }

    /// <summary>
    /// Adiciona várias músicas de uma vez (importação de playlist), até onde os limites deixam.
    /// Retorna quantas entraram e, se parou antes, o motivo.
    /// </summary>
    public (Room Room, int Added, string? StoppedBecause) AddTracks(string connectionId,
        IEnumerable<(ParsedLink Link, TrackMetadata Meta)> tracks)
    {
        var (room, me) = Require(connectionId);
        var added = 0;
        string? stopped = null;
        lock (room.Sync)
        {
            if (!room.Participants.Contains(me)) throw new HubException("Você saiu da sala.");
            Demand(me, nameof(Permissions.AddTracks), "adicionar músicas");
            Demand(me, nameof(Permissions.ImportPlaylists), "importar playlists");
            foreach (var (link, meta) in tracks)
            {
                if (room.Current is not null && room.Queue.Count >= MaxQueue)
                {
                    stopped = "a fila está cheia";
                    break;
                }
                if (!me.IsHost && room.Queue.Count(t => t.AddedById == me.Id) >= MaxQueuedPerPerson)
                {
                    stopped = $"cada pessoa pode ter até {MaxQueuedPerPerson} músicas na fila";
                    break;
                }

                PlaceTrack(room, me, NewTrack(link, meta, me));
                added++;
            }
        }
        return (room, added, stopped);
    }

    private static Track NewTrack(ParsedLink link, TrackMetadata meta, Participant me) => new()
    {
        Provider = link.Provider,
        ExternalId = link.ExternalId,
        Url = link.NormalizedUrl,
        Title = meta.Title,
        Author = meta.Author,
        Thumbnail = meta.Thumbnail,
        AddedById = me.Id,
        AddedByName = me.Name
    };

    public Room RemoveTrack(string connectionId, string trackId)
    {
        var (room, me) = Require(connectionId);
        lock (room.Sync)
        {
            var track = room.Queue.FirstOrDefault(t => t.Id == trackId)
                        ?? throw new HubException("Música não está mais na fila.");
            if (track.AddedById != me.Id)
                Demand(me, nameof(Permissions.RemoveTracks), "remover músicas de outras pessoas");
            room.Queue.Remove(track);
        }
        return room;
    }

    public Room MoveTrack(string connectionId, string trackId, int newIndex)
    {
        var (room, me) = Require(connectionId);
        Demand(me, nameof(Permissions.RemoveTracks), "reordenar a fila");
        lock (room.Sync)
        {
            var idx = room.Queue.FindIndex(t => t.Id == trackId);
            if (idx < 0) throw new HubException("Música não está mais na fila.");
            var track = room.Queue[idx];
            room.Queue.RemoveAt(idx);
            newIndex = Math.Clamp(newIndex, 0, room.Queue.Count);
            room.Queue.Insert(newIndex, track);
        }
        return room;
    }

    // ---------- Reprodução ----------

    public Room Play(string connectionId)
    {
        var (room, me) = Require(connectionId);
        Demand(me, nameof(Permissions.ControlPlayback), "controlar a reprodução");
        lock (room.Sync)
        {
            if (room.Current is null) throw new HubException("Nada para tocar.");
            room.SetPosition(room.CurrentPosition(), true);
        }
        return room;
    }

    public Room Pause(string connectionId)
    {
        var (room, me) = Require(connectionId);
        Demand(me, nameof(Permissions.ControlPlayback), "controlar a reprodução");
        lock (room.Sync)
        {
            room.SetPosition(room.CurrentPosition(), false);
        }
        return room;
    }

    public Room Seek(string connectionId, double seconds)
    {
        var (room, me) = Require(connectionId);
        Demand(me, nameof(Permissions.ControlPlayback), "controlar a reprodução");
        if (!ValidPosition(seconds)) throw new HubException("Posição inválida.");
        lock (room.Sync)
        {
            room.SetPosition(seconds, room.IsPlaying);
            room.SeekRevision++;
        }
        return room;
    }

    public Room SetResenha(string connectionId, bool enabled)
    {
        var (room, me) = RequireHost(connectionId);
        lock (room.Sync)
        {
            if (room.HostId != me.Id) throw new HubException("Somente o host pode alterar o modo.");
            room.Resenha = enabled;
            if (enabled && room.Current is null) StartResenha(room);
        }
        return room;
    }

    public Room SetResenhaWeekly(string connectionId, bool weekly)
    {
        var (room, me) = RequireHost(connectionId);
        lock (room.Sync)
        {
            if (room.HostId != me.Id) throw new HubException("Somente o host pode alterar o ranking do sorteio.");
            if (room.ResenhaWeekly != weekly)
            {
                room.ResenhaWeekly = weekly;
                if (room.DiscoveryEnabled) InvalidateDiscovery(room);
            }
            if (room.UsesRankingDraw && room.Current is null) StartResenha(room);
        }
        return room;
    }

    public Room SetDiscovery(string connectionId, bool enabled)
    {
        var (room, me) = RequireHost(connectionId);
        lock (room.Sync)
        {
            if (room.HostId != me.Id) throw new HubException("Somente o host pode alterar as descobertas.");
            if (room.DiscoveryEnabled == enabled) return room;
            room.DiscoveryEnabled = enabled;
            room.DiscoveryFallbackPaused = false;
            InvalidateDiscovery(room);
            return room;
        }
    }

    private static void InvalidateDiscovery(Room room)
    {
        room.DiscoveryVersion++;
        room.DiscoverySuggestions = null;
        room.DiscoveryRefreshAfter = default;
    }

    internal async Task<bool> RefreshDiscovery(Room room, Participant me, YouTubeDataService youtube, CancellationToken ct)
    {
        int version;
        bool weekly;
        lock (room.Sync)
        {
            if (!room.DiscoveryEnabled || room.HostId != me.Id || DateTimeOffset.UtcNow < room.DiscoveryRefreshAfter) return false;
            version = room.DiscoveryVersion;
            weekly = room.ResenhaWeekly;
            room.DiscoveryRefreshAfter = DateTimeOffset.MaxValue;
        }

        MusicSuggestion[] suggestions = [];
        try
        {
            if (youtube.Enabled)
                suggestions = rankingStore.ExcludeRankedSongs(await youtube.DiscoverAsync(rankingStore.DiscoverySeeds(weekly), ct));
        }
        catch (Exception error) when (error is HubException or JsonException or HttpRequestException or OperationCanceledException
            or Microsoft.Data.Sqlite.SqliteException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            // A busca opcional nunca interrompe a fila nem o sorteio do ranking.
        }

        lock (room.Sync)
        {
            if (room.DiscoveryVersion != version || room.Participants.Count == 0) return false;
            if (ct.IsCancellationRequested)
            {
                room.DiscoveryRefreshAfter = default;
                return false;
            }
            room.DiscoveryRefreshAfter = DateTimeOffset.UtcNow.AddMinutes(5);
            var roomTracks = room.History.Concat(room.Queue).Where(track => track.Provider != Provider.Spotify)
                .Select(track => track.ExternalId).ToHashSet(StringComparer.Ordinal);
            if (room.Current is { Provider: not Provider.Spotify } current) roomTracks.Add(current.ExternalId);
            room.DiscoverySuggestions = suggestions.Where(song => !roomTracks.Contains(song.VideoId)).Take(6).ToArray();
            if (room.DiscoveryFallback && room.Current is null && room.Queue.Count == 0) StartResenha(room);
            return true;
        }
    }

    public Room Roulette(string connectionId, bool draw)
    {
        var (room, me) = RequireHost(connectionId);
        lock (room.Sync)
        {
            if (room.HostId != me.Id) throw new HubException("Somente o host pode sortear.");
            if (!draw) room.RouletteWinner = null;
            else
            {
                if (room.RouletteWinner != null) throw new HubException("Já há um sorteio em andamento.");
                if (room.Queue.Count >= MaxQueue) throw new HubException("A fila está cheia.");
                var eligible = room.Participants.Where(p => !p.Suspended && (p.IsHost || (p.Permissions.AddTracks &&
                    room.Queue.Count(t => t.AddedById == p.Id) < MaxQueuedPerPerson))).ToArray();
                if (eligible.Length == 0) throw new HubException("Ninguém pode adicionar músicas no momento.");
                room.RouletteWinner = eligible[RandomNumberGenerator.GetInt32(eligible.Length)].Id;
            }
        }
        return room;
    }

    public Room SetBandVisible(string connectionId, bool visible)
    {
        var (room, me) = RequireHost(connectionId);
        lock (room.Sync)
        {
            if (room.HostId != me.Id) throw new HubException("Somente o host pode alterar a visibilidade da banda.");
            room.BandVisible = visible;
            if (!visible) room.Dance.Stop();
            return room;
        }
    }

    public Room? Dance(string connectionId, int mask)
    {
        var (room, me) = Require(connectionId);
        lock (room.Sync)
        {
            if (!room.BandVisible || !room.Participants.Contains(me)) return null;
            return room.Dance.Tap(me.Id, mask) ? room : null;
        }
    }

    public Room SetAutoSkipDislikes(string connectionId, bool enabled)
    {
        var (room, me) = RequireHost(connectionId);
        lock (room.Sync)
        {
            if (room.HostId != me.Id) throw new HubException("Somente o host pode alterar essa regra.");
            room.AutoSkipDislikes = enabled;
            if (Rejected(room)) Advance(room);
        }
        return room;
    }

    private static bool Rejected(Room room) => room.AutoSkipDislikes && room.Current != null
        && room.Participants.Count > 0
        && room.Ratings.ActiveDislikes >= room.DislikesNeeded;

    public (Room Room, ReactionTotals? Totals, bool Skipped) React(string connectionId, string trackId, int choice, Guid? voterId)
    {
        var (room, me) = Require(connectionId);
        lock (room.Sync)
        {
            if (!room.Participants.Contains(me)) throw new HubException("Você saiu da sala.");
            if (choice is < -1 or > 1) throw new HubException("Reação inválida.");
            if (room.Current is not { } track || track.Id != trackId)
                throw new HubException("Essa música já terminou.");
            var dj = room.Participants.Find(p => p.Id == track.AddedById)?.Name ?? track.AddedByName;
            Action? saveVote = voterId is Guid id ? () => rankingStore.RecordVote(track, id, choice) : null;
            if (!room.Ratings.React(track, me, choice, dj, saveVote))
                return (room, null, false);
            var totals = room.Ratings.Totals(track);
            var skipped = Rejected(room);
            if (skipped) Advance(room);
            return (room, totals, skipped);
        }
    }

    // Chamado depois de tirar a participação da lista.
    private void RemoveParticipantFeedback(Room room, Participant left)
    {
        if (room.RouletteWinner == left.Id) room.RouletteWinner = null;
        // Fechar uma aba não retira os votos de quem continua na sala por outra.
        if (!room.Participants.Any(p => p.PersonId == left.PersonId))
        {
            room.Proposal?.Supporters.Remove(left.PersonId);
            room.Ratings.Leave(left.PersonId);
        }
        if (Rejected(room)) Advance(room);
    }

    public Room SkipOwnTrack(string connectionId, string trackId)
    {
        var (room, me) = Require(connectionId);
        lock (room.Sync)
        {
            if (!room.Participants.Contains(me)) throw new HubException("Você saiu da sala.");
            if (room.Current is null || room.Current.Id != trackId)
                throw new HubException("Essa música já terminou.");
            if (room.Current.AddedById != me.Id)
                throw new HubException("Você só pode pular músicas que adicionou.");
            Advance(room);
        }
        return room;
    }

    public Room Skip(string connectionId)
    {
        var (room, me) = Require(connectionId);
        Demand(me, nameof(Permissions.Skip), "pular músicas");
        lock (room.Sync) { Advance(room); }
        return room;
    }

    public Room PlayTrack(string connectionId, string trackId)
    {
        var (room, me) = Require(connectionId);
        Demand(me, nameof(Permissions.Skip), "pular para uma música");
        lock (room.Sync)
        {
            var idx = room.Queue.FindIndex(t => t.Id == trackId);
            if (idx < 0) throw new HubException("Música não está mais na fila.");
            AddToHistory(room, room.Current);
            room.Current = room.Queue[idx];
            room.Queue.RemoveAt(idx);
            room.SetPosition(0, true);
        }
        return room;
    }

    /// <summary>Só o host informa o fim da faixa: o player dele é a fonte da verdade.</summary>
    public Room? TrackEnded(string connectionId, string trackId)
    {
        var (room, me) = Require(connectionId);
        if (!me.IsHost) return null;
        lock (room.Sync)
        {
            if (room.Current is not { } current || current.Id != trackId) return null;
            // Alguns players reportam fim imediatamente quando a mídia está bloqueada.
            if (room.UsesRankingDraw && current.AddedById.Length == 0 && room.History.Count >= 2 &&
                room.History.TakeLast(2).All(t => t.AddedById.Length == 0 &&
                    t.AddedAt > DateTimeOffset.UtcNow.AddSeconds(-15)))
            {
                room.Resenha = false;
                room.DiscoveryFallbackPaused = true;
            }
            Advance(room);
        }
        return room;
    }

    public (Room Room, bool IsHost) SyncPosition(string connectionId, double seconds, bool playing)
    {
        var (room, me) = Require(connectionId);
        if (!me.IsHost || !ValidPosition(seconds)) return (room, false);
        lock (room.Sync)
        {
            room.SetPosition(seconds, playing);
        }
        return (room, true);
    }

    // ---------- Host / permissões ----------

    public Room SetPermission(string connectionId, string participantId, string permission, bool value)
    {
        var (room, me) = RequireHost(connectionId);
        lock (room.Sync)
        {
            var target = room.Participants.FirstOrDefault(p => p.Id == participantId)
                         ?? throw new HubException("Participante não encontrado.");
            if (target.IsHost) throw new HubException("O host sempre tem todas as permissões.");
            if (!target.Permissions.TrySet(permission, value))
                throw new HubException("Permissão desconhecida.");
            if (target.Id == room.RouletteWinner && !target.Permissions.AddTracks) room.RouletteWinner = null;
        }
        return room;
    }

    public Room SetDefaultPermission(string connectionId, string permission, bool value)
    {
        var (room, _) = RequireHost(connectionId);
        lock (room.Sync)
        {
            if (!room.DefaultPermissions.TrySet(permission, value))
                throw new HubException("Permissão desconhecida.");
        }
        return room;
    }

    public (Room Room, Participant Kicked, ChatMessage? VoteNotice) Kick(string connectionId, string participantId)
    {
        var (room, me) = RequireHost(connectionId);
        lock (room.Sync)
        {
            if (room.HostId != me.Id) throw new HubException("Somente o host pode fazer isso.");
            var target = room.Participants.FirstOrDefault(p => p.Id == participantId)
                     ?? throw new HubException("Participante não encontrado.");
            if (target.Id == me.Id) throw new HubException("Você não pode remover a si mesmo.");
            room.Participants.Remove(target);
            _mediaSessions.TryRemove(target.MediaToken, out _);
            RemoveParticipantFeedback(room, target);
            _connections.TryRemove(target.ConnectionId, out _);
            return (room, target, ReviewHostVote(room));
        }
    }

    public (Room Room, ChatMessage? Notice) ProposeHost(string connectionId, string hostId, string? redCardTarget = null)
    {
        var (room, me) = Require(connectionId);
        lock (room.Sync)
        {
            if ((me.IsHost && redCardTarget == null) || !room.Participants.Contains(me) || room.HostId != hostId)
                throw new HubException("A sala mudou. Confira quem é o host.");
            if (room.ActiveProposal != null) throw new HubException("Já existe uma votação em andamento.");
            if (redCardTarget == null && me.PersonId == room.PersonOf(room.HostId))
                throw new HubException("Você já é o host em outra aba deste navegador.");
            if (room.NextProposals.GetValueOrDefault(me.PersonId) > DateTimeOffset.UtcNow)
                throw new HubException("Aguarde dois minutos entre propostas.");
            var target = room.Participants.Find(p => p.Id == redCardTarget);
            if (redCardTarget != null && (target == null || target.PersonId == me.PersonId || target.Suspended))
                throw new HubException("Esta pessoa não pode receber um cartão agora.");
            room.Proposal = new HostVote(me.Id, me.PersonId, redCardTarget);
            Room.SetDeadline(room.NextProposals, me.PersonId, room.Proposal.Deadline);
            if (ReviewHostVote(room) is { } approved) return (room, approved);
            if (target != null)
                return (room, ParticipantNotice(room, me, $"propôs cartão vermelho para {target.Name}. Vote acima do chat!"));
            return (room, ParticipantNotice(room, me, "iniciou um Golpe de Estado para assumir como host. Vote acima do chat!"));
        }
    }

    public (Room Room, ChatMessage? Notice) VoteHost(string connectionId, Guid proposalId, bool support)
    {
        var (room, me) = Require(connectionId);
        lock (room.Sync)
        {
            if (room.ActiveProposal is not { } vote || vote.Id != proposalId || !room.Participants.Contains(me))
                throw new HubException("Esta votação já terminou.");
            if (me.PersonId == room.PersonOf(vote.TargetId(room.HostId))) throw new HubException("A pessoa alvo não pode votar nesta proposta.");
            if (support) vote.Supporters.Add(me.PersonId);
            else if (me.PersonId == vote.CandidatePerson)
            {
                room.Proposal = null;
                return (room, ParticipantNotice(room, me, "cancelou a votação."));
            }
            else vote.Supporters.Remove(me.PersonId);
            return (room, ReviewHostVote(room));
        }
    }

    // Chamado sob o lock da sala após a proposta, cada voto ou saída.
    private static ChatMessage? ReviewHostVote(Room room)
    {
        if (room.ActiveProposal is not { } vote) return null;
        var candidate = room.Participants.Find(p => p.Id == vote.CandidateId);
        var target = room.Participants.Find(p => p.Id == vote.RedCardTarget);
        if (candidate == null || (vote.RedCardTarget != null && target == null))
        {
            room.Proposal = null;
            var notice = new ChatMessage(++room.LastMessageId, "", "", "Votação cancelada por saída de participante envolvido.",
                null, DateTimeOffset.UtcNow, IsNotice: true);
            RememberMessage(room, notice);
            return notice;
        }
        if (vote.Supporters.Count < room.HostVotesNeeded(vote)) return null;
        if (target != null)
        {
            room.Proposal = null;
            var until = DateTimeOffset.UtcNow.AddMinutes(5);
            Room.SetDeadline(room.RedCards, target.PersonId, until);
            foreach (var tab in room.Participants.Where(p => p.PersonId == target.PersonId))
            {
                tab.RedCardUntil = until;
                if (room.RouletteWinner == tab.Id) room.RouletteWinner = null;
            }
            return ParticipantNotice(room, target, "recebeu cartão vermelho! 🟥 5 minutos sem adicionar músicas.");
        }
        var eligible = room.EligibleHostVoters(vote);
        PromoteHost(room, candidate);
        return ParticipantNotice(room, candidate,
            $"venceu o Golpe de Estado com {vote.Supporters.Count} de {eligible} votos e agora é o host! 👑");
    }

    public Room TransferHost(string connectionId, string participantId)
    {
        var (room, me) = RequireHost(connectionId);
        lock (room.Sync)
        {
            if (room.HostId != me.Id) throw new HubException("Somente o host pode fazer isso.");
            var target = room.Participants.FirstOrDefault(p => p.Id == participantId)
                         ?? throw new HubException("Participante não encontrado.");
            PromoteHost(room, target);
        }
        return room;
    }

    private static ChatMessage ParticipantNotice(Room room, Participant participant, string action)
    {
        var notice = new ChatMessage(++room.LastMessageId, participant.Id, participant.Name,
            $"{participant.Name} {action}", null, DateTimeOffset.UtcNow, IsNotice: true);
        RememberMessage(room, notice);
        return notice;
    }

    private static void RememberMessage(Room room, ChatMessage message)
    {
        room.Messages.Add(message);
        if (room.Messages.Count > MaxChatMessages)
        {
            ReleaseMessage(room, room.Messages[0]);
            room.Messages.RemoveAt(0);
        }
    }

    public Room SetPhoto(string connectionId, string participantId, ParticipantPhoto? photo)
    {
        var (room, me) = Require(connectionId);
        lock (room.Sync)
        {
            if (me.Id != participantId || !room.Participants.Contains(me))
                throw new HubException("Você saiu da sala.");
            me.Photo = photo;
        }
        return room;
    }

    public Room? Rename(string connectionId, string name)
    {
        var (room, me) = Require(connectionId);
        if (string.IsNullOrWhiteSpace(name)) throw new HubException("Digite um apelido.");
        var newName = CleanName(name);
        lock (room.Sync)
        {
            if (!room.Participants.Contains(me)) throw new HubException("Você saiu da sala.");
            if (me.Name == newName) return null;
            me.Name = newName;
            room.Ratings.RenameDj(me.Id, newName);
            return room;
        }
    }

    // ---------- Internos ----------

    private static void PromoteHost(Room room, Participant next)
    {
        if (room.Proposal?.RedCardTarget == null) room.Proposal = null;
        foreach (var p in room.Participants)
        {
            if (p.IsHost)
            {
                p.IsHost = false;
                p.Permissions = room.DefaultPermissions.Clone();
                if (room.RouletteWinner == p.Id && !p.Permissions.AddTracks) room.RouletteWinner = null;
            }
        }
        next.IsHost = true;
        next.Permissions = Permissions.All();
        room.HostId = next.Id;
    }

    private static bool ValidPosition(double seconds) =>
        double.IsFinite(seconds) && seconds >= 0 && seconds <= MaxPositionSeconds;

    private static void AddToHistory(Room room, Track? track)
    {
        if (track is null) return;
        room.Ratings.EndTrack();
        room.History.Add(track);
        if (room.History.Count > MaxHistory) room.History.RemoveRange(0, room.History.Count - MaxHistory);
    }

    private void StartResenha(Room room)
    {
        int? week = room.ResenhaWeekly ? RankingStore.WeekOf(DateTimeOffset.UtcNow) : null;
        RankedSong[] eligibleSongs;
        try { eligibleSongs = rankingStore.SongsWithPositiveBalance(week); }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            room.Resenha = false;
            room.DiscoveryFallbackPaused = true;
            return;
        }
        if (eligibleSongs.Length == 0) return;

        var drawnSongs = room.ResenhaDrawnSongs;
        if (week.HasValue)
        {
            drawnSongs = room.ResenhaWeeklyDrawnSongs;
            if (room.ResenhaWeek != week)
            {
                drawnSongs.Clear();
                room.ResenhaWeek = week;
            }
        }

        var candidates = eligibleSongs.Where(song => !drawnSongs.Contains(song.Id)).ToList();
        if (candidates.Count == 0)
        {
            drawnSongs.Clear();
            candidates.AddRange(eligibleSongs);
        }

        // Evita repetir a última faixa na transição entre rodadas ou ao sair da fila manual.
        if (candidates.Count > 1 && room.History.LastOrDefault() is { } last)
            candidates.RemoveAll(song => song.ExternalId == last.ExternalId &&
                (song.Provider == Provider.Spotify) == (last.Provider == Provider.Spotify));

        var song = candidates[RandomNumberGenerator.GetInt32(candidates.Count)];
        drawnSongs.Add(song.Id);
        room.Current = new Track {
            Provider = song.Provider, ExternalId = song.ExternalId, Url = song.Url,
            Title = song.Title, Author = song.Author, Thumbnail = song.Thumbnail,
            AddedById = "", AddedByName = "Modo Resenha"
        };
        room.SetPosition(0, true);
    }

    private void Advance(Room room)
    {
        if (Rejected(room)) room.Ratings.Rejected(room.Current!);
        AddToHistory(room, room.Current);
        if (room.Queue.Count > 0)
        {
            room.Current = room.Queue[0];
            room.Queue.RemoveAt(0);
            room.SetPosition(0, true);
        }
        else
        {
            room.Current = null;
            room.SetPosition(0, false);
            if (room.UsesRankingDraw && room.Participants.Count > 0) StartResenha(room);
        }
    }

    private (Room Room, Participant Me) Require(string connectionId)
    {
        if (!_connections.TryGetValue(connectionId, out var entry))
            throw new HubException("Você não está em uma sala.");
        if (!_rooms.TryGetValue(entry.Code, out var room))
            throw new HubException("A sala foi encerrada.");
        Participant? me;
        lock (room.Sync)
        {
            me = room.Participants.FirstOrDefault(p => p.Id == entry.ParticipantId);
        }
        if (me is null) throw new HubException("Você não está mais nesta sala.");
        return (room, me);
    }

    private (Room Room, Participant Me) RequireHost(string connectionId)
    {
        var pair = Require(connectionId);
        if (!pair.Me.IsHost) throw new HubException("Somente o host pode fazer isso.");
        return pair;
    }

    private static void Demand(Participant p, string permission, string action)
    {
        if (permission == nameof(Permissions.AddTracks) && p.Suspended)
            throw new HubException("Cartão vermelho! Aguarde o fim da suspensão para adicionar músicas.");
        if (p.IsHost) return;
        if (!p.Permissions.Has(permission))
            throw new HubException($"Você não tem permissão para {action}. Peça ao host.");
    }

    private static string CleanName(string? name)
    {
        // sem caracteres de controle nem invisíveis (quebras de linha, zero-width etc.)
        name = new string((name ?? "")
            .Where(c => char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.Format)
            .Select(c => char.IsControl(c) ? ' ' : c)
            .ToArray());
        name = string.Join(' ', name.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (name.Length == 0) name = "Anônimo";
        return name.Length > 24 ? name[..24] : name;
    }

    private static string GenerateCode()
    {
        Span<char> chars = stackalloc char[6];
        for (var i = 0; i < chars.Length; i++)
            chars[i] = CodeAlphabet[RandomNumberGenerator.GetInt32(CodeAlphabet.Length)];
        return new string(chars);
    }
}
