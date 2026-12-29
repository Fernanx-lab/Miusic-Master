namespace MiusicMaster.Models;

public record RankedSong(string Id, Provider Provider, string ExternalId, string Url, string Title,
    string? Author, string? Thumbnail);
public record RankedTrack(RankedSong Track, int Likes, int Dislikes);
public record AwardWinner(string Name, int Points);
public record RoomAwards(AwardWinner? Dj, AwardWinner? MostDisliked, AwardWinner? MostRejected);
public record ReactionTotals(string? TrackId, long Revision, int Likes, int Dislikes, RoomAwards Awards);

// Acessado sob room.Sync. As escolhas individuais duram uma reprodução.
// A pontuação dos DJs dura até o encerramento da sala.
public sealed class MusicRatings
{
    // Por PersonId: abas do mesmo navegador dividem uma única reação.
    private readonly Dictionary<string, int> _choices = new();
    private readonly HashSet<string> _away = [];
    private readonly Dictionary<string, Scores> _scores = new();
    private sealed class Scores(string name)
    {
        public string Name = name;
        public int Likes, Dislikes, Rejected;
    }
    private long _revision;
    private RoomAwards? _awards;

    private AwardWinner? Leader(Func<Scores, int> points)
    {
        var top = _scores.Values.MaxBy(points);
        return top != null && points(top) > 0 ? new(top.Name, points(top)) : null;
    }

    private Scores Update(string id, string name)
    {
        _awards = null;
        _revision++;
        if (!_scores.TryGetValue(id, out var player)) _scores[id] = player = new(name);
        return player;
    }

    public void Rejected(Track track)
    {
        if (track.AddedById.Length > 0) Update(track.AddedById, track.AddedByName).Rejected++;
    }

    public ReactionTotals Totals(Track? track) => new(track?.Id, _revision,
        Active(1), ActiveDislikes,
        _awards ??= new(Leader(s => s.Likes), Leader(s => s.Dislikes), Leader(s => s.Rejected)));

    public void EndTrack()
    {
        _choices.Clear();
        _away.Clear();
        _revision++;
    }

    private int Active(int choice) => _choices.Count(c => c.Value == choice && !_away.Contains(c.Key));

    public int ActiveDislikes => Active(-1);

    // A reação sai do placar ao vivo, mas é lembrada: voltar à sala não permite pontuar o DJ de novo.
    public void Leave(string personId)
    {
        if (_choices.ContainsKey(personId) && _away.Add(personId)) _revision++;
    }

    public bool React(Track track, Participant voter, int choice, string djName, Action? saveVote)
    {
        var previous = _choices.GetValueOrDefault(voter.PersonId);
        if (previous == choice && !_away.Contains(voter.PersonId)) return false;
        var likes = (choice == 1 ? 1 : 0) - (previous == 1 ? 1 : 0);
        var dislikes = (choice == -1 ? 1 : 0) - (previous == -1 ? 1 : 0);
        saveVote?.Invoke();
        _away.Remove(voter.PersonId);
        if (choice == 0) _choices.Remove(voter.PersonId);
        else _choices[voter.PersonId] = choice;
        if (track.AddedById.Length > 0)
        {
            var score = Update(track.AddedById, djName);
            score.Likes += likes;
            score.Dislikes += dislikes;
        }
        else _revision++;
        return true;
    }

    public void RenameDj(string id, string name)
    {
        if (_scores.ContainsKey(id)) Update(id, name).Name = name;
    }
}
