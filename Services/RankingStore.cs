using MiusicMaster.Models;

namespace MiusicMaster.Services;

public sealed class RankingStore
{
    private const string GeneralScores = "SELECT SongKey, Url, Title, Artist, Thumbnail, Likes, Dislikes FROM MusicScores";
    private const string WeeklyScores = """
        SELECT s.SongKey, s.Url, s.Title, s.Artist, s.Thumbnail, w.Likes, w.Dislikes
        FROM WeeklyScores w JOIN MusicScores s ON s.SongKey = w.SongKey
        WHERE w.WeekStart = $week
        """;
    private readonly JamDatabase _database;
    private readonly TimeProvider _clock;

    public RankingStore(JamDatabase database, TimeProvider clock)
    {
        _database = database;
        _clock = clock;
        using var db = database.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS MusicScores (
                Id INTEGER PRIMARY KEY,
                SongKey TEXT NOT NULL UNIQUE,
                Url TEXT NOT NULL,
                Title TEXT NOT NULL,
                Artist TEXT,
                Thumbnail TEXT,
                Likes INTEGER NOT NULL CHECK (Likes >= 0),
                Dislikes INTEGER NOT NULL CHECK (Dislikes >= 0)
            );
            CREATE INDEX IF NOT EXISTS TopLikes ON MusicScores(Likes DESC, Id);
            CREATE INDEX IF NOT EXISTS TopDislikes ON MusicScores(Dislikes DESC, Id);
            CREATE TABLE IF NOT EXISTS WeeklyScores (
                SongKey TEXT PRIMARY KEY,
                WeekStart INTEGER NOT NULL,
                Likes INTEGER NOT NULL,
                Dislikes INTEGER NOT NULL
            );
            CREATE INDEX IF NOT EXISTS WeeklyLikes ON WeeklyScores(WeekStart, Likes DESC);
            CREATE TABLE IF NOT EXISTS MusicVotes (
                SongKey TEXT NOT NULL,
                VoterId TEXT NOT NULL,
                Choice INTEGER NOT NULL CHECK (Choice IN (-1, 1)),
                WeekStart INTEGER NOT NULL,
                PRIMARY KEY (SongKey, VoterId)
            );
            """;
        cmd.ExecuteNonQuery();
    }

    // Segunda-feira, 00:00 de Brasília, inclusive no contêiner em UTC.
    public static int WeekOf(DateTimeOffset instant)
    {
        var day = DateOnly.FromDateTime(instant.ToOffset(TimeSpan.FromHours(-3)).DateTime);
        return day.DayNumber - ((int)day.DayOfWeek + 6) % 7;
    }

    public void RecordVote(Track track, Guid voterId, int choice)
    {
        using var db = _database.Open();
        db.DefaultTimeout = 2;
        using var transaction = db.BeginTransaction();
        var week = WeekOf(_clock.GetUtcNow());
        using var cmd = db.CreateCommand();
        cmd.Transaction = transaction;
        var key = (track.Provider == Provider.Spotify ? "sp:" : "yt:") + track.ExternalId;
        cmd.Parameters.AddWithValue("$key", key);
        cmd.Parameters.AddWithValue("$voter", voterId.ToString("N"));
        cmd.CommandText = "SELECT Choice, WeekStart FROM MusicVotes WHERE SongKey = $key AND VoterId = $voter";
        var previous = 0;
        var previousWeek = 0;
        using (var rows = cmd.ExecuteReader())
        {
            if (rows.Read())
            {
                previous = rows.GetInt32(0);
                previousWeek = rows.GetInt32(1);
            }
        }
        if (previous == choice && (choice == 0 || previousWeek == week)) return;
        var previousWeeklyChoice = previousWeek == week ? previous : 0;

        cmd.CommandText = """
            INSERT INTO MusicScores (SongKey, Url, Title, Artist, Thumbnail, Likes, Dislikes)
            VALUES ($key, $url, $title, $artist, $thumb, max(0, $likes), max(0, $dislikes))
            ON CONFLICT(SongKey) DO UPDATE SET
                Likes = Likes + $likes, Dislikes = Dislikes + $dislikes,
                Title = CASE WHEN excluded.Artist IS NOT NULL THEN excluded.Title ELSE Title END,
                Artist = coalesce(excluded.Artist, Artist),
                Thumbnail = coalesce(excluded.Thumbnail, Thumbnail);
            INSERT INTO WeeklyScores (SongKey, WeekStart, Likes, Dislikes)
            VALUES ($key, $week, max(0, $wl), max(0, $wd))
            ON CONFLICT(SongKey) DO UPDATE SET
                Likes = max(0, (CASE WHEN WeekStart = $week THEN Likes ELSE 0 END) + $wl),
                Dislikes = max(0, (CASE WHEN WeekStart = $week THEN Dislikes ELSE 0 END) + $wd),
                WeekStart = $week
            WHERE WeekStart <= $week;
            """;
        cmd.Parameters.AddWithValue("$url", track.Url);
        cmd.Parameters.AddWithValue("$title", track.Title);
        cmd.Parameters.AddWithValue("$artist", (object?)track.Author ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$thumb", (object?)track.Thumbnail ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$likes", Convert.ToInt32(choice == 1) - Convert.ToInt32(previous == 1));
        cmd.Parameters.AddWithValue("$dislikes", Convert.ToInt32(choice == -1) - Convert.ToInt32(previous == -1));
        cmd.Parameters.AddWithValue("$week", week);
        cmd.Parameters.AddWithValue("$wl", Convert.ToInt32(choice == 1) - Convert.ToInt32(previousWeeklyChoice == 1));
        cmd.Parameters.AddWithValue("$wd", Convert.ToInt32(choice == -1) - Convert.ToInt32(previousWeeklyChoice == -1));
        cmd.ExecuteNonQuery();

        cmd.CommandText = choice == 0 ? "DELETE FROM MusicVotes WHERE SongKey = $key AND VoterId = $voter" : """
            INSERT INTO MusicVotes (SongKey, VoterId, Choice, WeekStart) VALUES ($key, $voter, $choice, $week)
            ON CONFLICT(SongKey, VoterId) DO UPDATE SET Choice = excluded.Choice, WeekStart = excluded.WeekStart
            """;
        cmd.Parameters.AddWithValue("$choice", choice);
        cmd.ExecuteNonQuery();
        transaction.Commit();
    }

    public RankedTrack[] Top(bool liked, bool weekly = false)
    {
        if (weekly)
            return ReadRanking(WeeklyScores + " AND w.Likes > 0 ORDER BY w.Likes DESC, s.Id LIMIT 15", WeekOf(_clock.GetUtcNow()));

        var order = liked ? " WHERE Likes > 0 ORDER BY Likes DESC, Id LIMIT 15"
                          : " WHERE Dislikes > 0 ORDER BY Dislikes DESC, Id LIMIT 15";
        return ReadRanking(GeneralScores + order);
    }

    public RankedSong[] SongsWithPositiveBalance(int? week) =>
        ReadRanking(week.HasValue ? WeeklyScores + " AND w.Likes > w.Dislikes" : GeneralScores + " WHERE Likes > Dislikes", week)
            .Select(score => score.Track).ToArray();

    internal RankedSong[] DiscoverySeeds(bool weekly) =>
        ReadRanking(weekly ? WeeklyScores + " AND w.Likes > w.Dislikes ORDER BY w.Likes - w.Dislikes DESC, s.Id LIMIT 5"
                           : GeneralScores + " WHERE Likes > Dislikes ORDER BY Likes - Dislikes DESC, Id LIMIT 5",
            weekly ? WeekOf(_clock.GetUtcNow()) : null).Select(score => score.Track).ToArray();

    internal MusicSuggestion[] ExcludeRankedSongs(MusicSuggestion[] suggestions)
    {
        if (suggestions.Length == 0) return [];
        using var db = _database.Open();
        using var cmd = db.CreateCommand();
        var parameters = suggestions.Select((song, index) =>
        {
            var parameter = "$song" + index;
            cmd.Parameters.AddWithValue(parameter, "yt:" + song.VideoId);
            return parameter;
        });
        cmd.CommandText = "SELECT SongKey FROM MusicScores WHERE Likes + Dislikes > 0 AND SongKey IN (" +
            string.Join(',', parameters) + ")";
        using var rows = cmd.ExecuteReader();
        var ranked = new HashSet<string>(StringComparer.Ordinal);
        while (rows.Read()) ranked.Add(rows.GetString(0));
        return suggestions.Where(song => !ranked.Contains("yt:" + song.VideoId)).ToArray();
    }

    private RankedTrack[] ReadRanking(string query, int? week = null)
    {
        using var db = _database.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = query;
        if (week.HasValue) cmd.Parameters.AddWithValue("$week", week.Value);
        using var rows = cmd.ExecuteReader();
        var result = new List<RankedTrack>();
        while (rows.Read())
        {
            if (!MusicLinkParser.TryParse(rows.GetString(1), out var link) || link is null) continue;
            var track = new RankedSong(rows.GetString(0), link.Provider, link.ExternalId,
                link.NormalizedUrl, rows.GetString(2), rows.IsDBNull(3) ? null : rows.GetString(3),
                rows.IsDBNull(4) ? null : rows.GetString(4));
            result.Add(new(track, rows.GetInt32(5), rows.GetInt32(6)));
        }
        return result.ToArray();
    }
}
