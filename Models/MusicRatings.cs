namespace MiusicMaster.Models;

public record RankedSong(string Id, Provider Provider, string ExternalId, string Url, string Title,
    string? Author, string? Thumbnail);
public record RankedTrack(RankedSong Track, int Likes, int Dislikes);
public record AwardWinner(string Name, int Points);
public record RoomAwards(AwardWinner? Dj, AwardWinner? MostDisliked, AwardWinner? MostRejected, AwardWinner? MostSkipVotes);
public record ReactionTotals(string? TrackId, long Revision, int Likes, int Dislikes, RoomAwards Awards);
public record ScoreChange(int Likes, int Dislikes, int Week, int WeekLikes, int WeekDislikes);

// Acessado sob room.Sync. As escolhas individuais duram uma reprodução.
// A pontuação dos DJs dura até o encerramento da sala.
public sealed class MusicRatings
{
    private readonly Dictionary<string, (int Value, int Week)> _choices = new();
    private readonly Dictionary<string, Scores> _scores = new();
    private sealed class Scores(string name)
    {
        public string Name = name;
        public int Likes, Dislikes, Rejected, Votes;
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

    public void Voted(Participant voter) => Update(voter.Id, voter.Name).Votes++;
    public void Rejected(Track track)
    {
        if (track.AddedById.Length > 0) Update(track.AddedById, track.AddedByName).Rejected++;
    }

    public ReactionTotals Totals(Track? track) => new(track?.Id, _revision,
        _choices.Values.Count(v => v.Value == 1), ActiveDislikes,
        _awards ??= new(Leader(s => s.Likes), Leader(s => s.Dislikes), Leader(s => s.Rejected), Leader(s => s.Votes)));

    public void EndTrack()
    {
        _choices.Clear();
        _revision++;
    }

    public int ActiveDislikes => _choices.Values.Count(v => v.Value == -1);

    // A reação já registrada continua no ranking, mas sai do placar ao vivo.
    public void Leave(string id)
    {
        if (_choices.Remove(id)) _revision++;
    }

    public bool React(Track track, Participant voter, int choice, string djName, int week,
        Action<Track, ScoreChange> saveTotals)
    {
        var (previous, previousWeek) = _choices.GetValueOrDefault(voter.Id);
        if (previous == choice) return false;
        var likes = (choice == 1 ? 1 : 0) - (previous == 1 ? 1 : 0);
        var dislikes = (choice == -1 ? 1 : 0) - (previous == -1 ? 1 : 0);
        // Só altera o placar da sala após confirmar a gravação da diferença.
        saveTotals(track, new(likes, dislikes, week,
            previousWeek == week ? likes : choice == 1 ? 1 : 0,
            previousWeek == week ? dislikes : choice == -1 ? 1 : 0));
        if (choice == 0) _choices.Remove(voter.Id);
        else _choices[voter.Id] = (choice, week);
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
