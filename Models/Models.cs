namespace MiusicMaster.Models;

public enum Provider
{
    YouTube,
    YouTubeMusic,
    Spotify
}

/// <summary>Permissões que um participante pode ter dentro da sala.</summary>
public class Permissions
{
    public bool AddTracks { get; set; } = true;
    public bool RemoveTracks { get; set; }
    public bool ControlPlayback { get; set; }
    public bool Skip { get; set; }
    /// <summary>Importar playlist inteira. Começa liberado; o host pode bloquear.</summary>
    public bool ImportPlaylists { get; set; } = true;

    public static readonly string[] Names = [nameof(AddTracks), nameof(RemoveTracks), nameof(ControlPlayback), nameof(Skip), nameof(ImportPlaylists)];

    public static Permissions All() => new()
    {
        AddTracks = true,
        RemoveTracks = true,
        ControlPlayback = true,
        Skip = true,
        ImportPlaylists = true
    };

    public Permissions Clone() => (Permissions)MemberwiseClone();

    public bool Has(string name) => name switch
    {
        nameof(AddTracks) => AddTracks,
        nameof(RemoveTracks) => RemoveTracks,
        nameof(ControlPlayback) => ControlPlayback,
        nameof(Skip) => Skip,
        nameof(ImportPlaylists) => ImportPlaylists,
        _ => false
    };

    public bool TrySet(string name, bool value)
    {
        switch (name)
        {
            case nameof(AddTracks): AddTracks = value; return true;
            case nameof(RemoveTracks): RemoveTracks = value; return true;
            case nameof(ControlPlayback): ControlPlayback = value; return true;
            case nameof(Skip): Skip = value; return true;
            case nameof(ImportPlaylists): ImportPlaylists = value; return true;
            default: return false;
        }
    }
}

public class Participant
{
    public Guid MediaToken { get; } = Guid.NewGuid();
    public ParticipantPhoto? Photo { get; set; }
    public DateTimeOffset LastMessageAt { get; set; }
    public DateTimeOffset LastImageAt { get; set; }
    public DateTimeOffset RedCardUntil { get; set; }
    internal Guid? BrowserId { get; init; }
    /// <summary>Quem está por trás da participação: abas do mesmo navegador contam como uma pessoa só.
    /// Vem de um cookie; nunca enviar aos clientes.</summary>
    internal string PersonId => BrowserId?.ToString("N") ?? Id;
    internal string? RemoteIpAddress { get; init; }
    public bool Suspended => RedCardUntil > DateTimeOffset.UtcNow;
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public required string ConnectionId { get; set; }
    public required string Name { get; set; }
    public bool IsHost { get; set; }
    public Permissions Permissions { get; set; } = new();
    public DateTimeOffset JoinedAt { get; init; } = DateTimeOffset.UtcNow;
}

public class Track
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public required Provider Provider { get; init; }
    /// <summary>ID do vídeo (YouTube) ou "tipo/id" do Spotify, ex.: "track/4uLU6hMCjMI75M1A2tKUQC".</summary>
    public required string ExternalId { get; init; }
    public required string Url { get; init; }
    public string Title { get; set; } = "";
    public string? Author { get; set; }
    public string? Thumbnail { get; set; }
    public required string AddedById { get; init; }
    public required string AddedByName { get; init; }
    public DateTimeOffset AddedAt { get; init; } = DateTimeOffset.UtcNow;
}

public sealed class HostVote(string candidateId, string candidatePerson, string? redCardTarget = null)
{
    public string? RedCardTarget { get; } = redCardTarget;
    public Guid Id { get; } = Guid.NewGuid();
    public string CandidateId { get; } = candidateId;
    internal string CandidatePerson { get; } = candidatePerson;
    /// <summary>PersonId de quem apoia, para abas repetidas não somarem votos.</summary>
    internal HashSet<string> Supporters { get; } = [candidatePerson];
    public DateTimeOffset Deadline { get; } = DateTimeOffset.UtcNow.AddMinutes(2);
    public string TargetId(string hostId) => RedCardTarget ?? hostId;
}

public record HostVoteState(Guid Id, string CandidateId, string[] Supporters, int Needed, int Eligible, int RemainingMs, string? RedCardTarget,
    int Votes);

public class Room
{
    internal const int ApprovalPercent = 60;
    public bool SoundsEnabled { get; set; } = true;
    public DateTimeOffset LastSoundAt { get; set; }
    public DanceFloor Dance { get; } = new();
    public bool BandVisible { get; set; } = true;
    public MusicRatings Ratings { get; } = new();
    public bool AutoSkipDislikes { get; set; } = true;
    public bool Resenha { get; set; }
    public bool ResenhaWeekly { get; set; }
    internal HashSet<string> ResenhaDrawnSongs { get; } = [];
    internal HashSet<string> ResenhaWeeklyDrawnSongs { get; } = [];
    internal int? ResenhaWeek { get; set; }
    public bool DiscoveryEnabled { get; set; }
    internal MusicSuggestion[]? DiscoverySuggestions { get; set; }
    internal bool DiscoveryFallbackPaused { get; set; }
    internal int DiscoveryVersion { get; set; }
    internal DateTimeOffset DiscoveryRefreshAfter { get; set; }
    internal bool DiscoveryFallback => DiscoveryEnabled && DiscoverySuggestions is { Length: 0 } && !DiscoveryFallbackPaused;
    internal bool UsesRankingDraw => Resenha || DiscoveryFallback;
    public string? RouletteWinner { get; set; }
    public Dictionary<long, Dictionary<string, string>> MessageVotes { get; } = new();
    public Dictionary<long, Dictionary<string, int>> PollVotes { get; } = new();
    public Dictionary<Guid, FileStream> ChatImages { get; } = new();
    // Prazos por PersonId: valem para todas as abas e continuam após sair e entrar de novo.
    internal Dictionary<string, DateTimeOffset> RedCards { get; } = new();
    internal Dictionary<string, DateTimeOffset> NextSounds { get; } = new();
    internal Dictionary<string, DateTimeOffset> NextProposals { get; } = new();

    internal static void SetDeadline(Dictionary<string, DateTimeOffset> deadlines, string personId, DateTimeOffset until)
    {
        foreach (var entry in deadlines.Where(x => x.Value <= DateTimeOffset.UtcNow).ToArray()) deadlines.Remove(entry.Key);
        deadlines[personId] = until;
    }

    internal int People => Participants.DistinctBy(p => p.PersonId).Count();
    internal string? PersonOf(string? participantId) => Participants.Find(p => p.Id == participantId)?.PersonId;
    public List<ChatMessage> Messages { get; } = [];
    public int DislikesNeeded => (int)Math.Ceiling(People * ApprovalPercent / 100m);
    public long LastMessageId { get; set; }
    public required string Code { get; init; }
    public string HostId { get; set; } = "";
    public HostVote? Proposal { get; set; }
    internal int EligibleHostVoters(HostVote vote)
    {
        var target = PersonOf(vote.TargetId(HostId));
        return Participants.Where(p => p.PersonId != target).DistinctBy(p => p.PersonId).Count();
    }
    internal int HostVotesNeeded(HostVote vote) => (int)Math.Ceiling(EligibleHostVoters(vote) * ApprovalPercent / 100m);
    public HostVote? ActiveProposal => Proposal is { } vote && vote.Deadline > DateTimeOffset.UtcNow ? vote : null;
    public List<Participant> Participants { get; } = [];
    public List<Track> Queue { get; } = [];
    public List<Track> History { get; } = [];
    public Track? Current { get; set; }
    public bool IsPlaying { get; set; }
    public double Position { get; set; }
    /// <summary>Muda só quando alguém escolhe outro ponto da faixa; distingue isso da posição estimada.</summary>
    public int SeekRevision { get; set; }
    public DateTimeOffset PositionUpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Permissions DefaultPermissions { get; set; } = new();
    public DateTimeOffset CreatedAt { get; } = DateTimeOffset.UtcNow;
    public object Sync { get; } = new();

    public double CurrentPosition()
    {
        if (!IsPlaying) return Position;
        return Position + (DateTimeOffset.UtcNow - PositionUpdatedAt).TotalSeconds;
    }

    public void SetPosition(double seconds, bool playing)
    {
        Position = Math.Max(0, seconds);
        IsPlaying = playing;
        PositionUpdatedAt = DateTimeOffset.UtcNow;
    }

    public RoomState Snapshot() => new(
        Code,
        HostId,
        ActiveProposal is { } vote ? new HostVoteState(vote.Id, vote.CandidateId,
            Participants.Where(p => vote.Supporters.Contains(p.PersonId)).Select(p => p.Id).ToArray(),
            HostVotesNeeded(vote), EligibleHostVoters(vote), (int)(vote.Deadline - DateTimeOffset.UtcNow).TotalMilliseconds, vote.RedCardTarget, vote.Supporters.Count) : null,
        Participants.Select(p => new ParticipantDto(p.Id, p.Name, p.IsHost, p.Permissions.Clone(), p.JoinedAt, p.Photo?.Id,
            p.Suspended ? (int)(p.RedCardUntil - DateTimeOffset.UtcNow).TotalMilliseconds : 0)).ToList(),
        Queue.ToList(),
        History.TakeLast(10).ToList(),
        Current,
        IsPlaying,
        CurrentPosition(),
        DefaultPermissions.Clone(), DislikesNeeded,
        AutoSkipDislikes, Ratings.Totals(Current), Resenha, ResenhaWeekly, RouletteWinner, Dance.Snapshot(), BandVisible, SoundsEnabled, SeekRevision,
        new(DiscoveryEnabled, DiscoverySuggestions, DiscoveryFallback));
}

// Dados públicos da entrada. Nunca incluir o código, links da sala ou identificadores dos participantes.
public record RoomPreview(int Count, TrackPreview? Track);
internal record AdminRoom(string Code, string? Host, AdminRoomParticipant[] Participants);
internal record AdminRoomParticipant(string Name, string? IpAddress, bool IsHost, string? MachineName);
public record TrackPreview(string Title, string? Author, string? Thumbnail, bool Playing);

public record ParticipantPhoto(Guid Id, byte[] Bytes);
public record ParticipantDto(string Id, string Name, bool IsHost, Permissions Permissions, DateTimeOffset JoinedAt, Guid? PhotoId, int RedCardMs);

public record RoomState(
    string Code,
    string HostId,
    HostVoteState? HostVote,
    IReadOnlyList<ParticipantDto> Participants,
    IReadOnlyList<Track> Queue,
    IReadOnlyList<Track> History,
    Track? Current,
    bool IsPlaying,
    double Position,
    Permissions DefaultPermissions, int DislikesNeeded,
    bool AutoSkipDislikes, ReactionTotals Reactions, bool Resenha, bool ResenhaWeekly, string? RouletteWinner, DancePulse[] Dance,
    bool BandVisible, bool SoundsEnabled, int SeekRevision,
    DiscoveryState Discovery)
{
    // Abas anteriores à 1.3.3 leem skipVotes.length mesmo com a votação oculta.
    public string[] SkipVotes => [];
}

public record DiscoveryState(bool Enabled, MusicSuggestion[]? Suggestions, bool UsesRanking);
public record MusicSuggestion(string VideoId, string Title, string Channel, string? Thumbnail);

public record ChatPoll(string[] Options, int[] Counts, bool Closed = false);
public record ChatMessage(long Id, string AuthorId, string Author, string Text, string? Gif, DateTimeOffset SentAt,
    bool IsNotice = false, bool Deleted = false, Dictionary<string, int>? Reactions = null, int Revision = 0,
    long? ReplyTo = null, string[]? Mentions = null, Guid? ImageId = null, ChatPoll? Poll = null);
public record JoinResult(string ParticipantId, RoomState State, ChatMessage[] Messages, Guid MediaToken);

/// <summary>Resultado da importação de playlist: quantas entraram, quantas a playlist tinha e por que parou.</summary>
public record ImportResult(int Added, int Total, string? StoppedBecause);
