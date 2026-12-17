using MiusicMaster.Models;

namespace MiusicMaster.Services;

public sealed class RankingStore
{
    private readonly JamDatabase _database;

    public RankingStore(JamDatabase database)
    {
        _database = database;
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
            """;
        cmd.ExecuteNonQuery();
    }

    // Segunda-feira, 00:00 de Brasília, inclusive no contêiner em UTC.
    public static int WeekOf(DateTimeOffset instant)
    {
        var day = DateOnly.FromDateTime(instant.ToOffset(TimeSpan.FromHours(-3)).DateTime);
        return day.DayNumber - ((int)day.DayOfWeek + 6) % 7;
    }

    public void Record(Track track, ScoreChange change)
    {
        var (likes, dislikes, week, weekLikes, weekDislikes) = change;
        using var db = _database.Open();
        db.DefaultTimeout = 2;
        using var transaction = db.BeginTransaction();
        using var cmd = db.CreateCommand();
        cmd.Transaction = transaction;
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
        var key = (track.Provider == Provider.Spotify ? "sp:" : "yt:") + track.ExternalId;
        cmd.Parameters.AddWithValue("$key", key);
        cmd.Parameters.AddWithValue("$url", track.Url);
        cmd.Parameters.AddWithValue("$title", track.Title);
        cmd.Parameters.AddWithValue("$artist", (object?)track.Author ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$thumb", (object?)track.Thumbnail ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$likes", likes);
        cmd.Parameters.AddWithValue("$dislikes", dislikes);
        cmd.Parameters.AddWithValue("$week", week);
        cmd.Parameters.AddWithValue("$wl", weekLikes);
        cmd.Parameters.AddWithValue("$wd", weekDislikes);
        cmd.ExecuteNonQuery();
        transaction.Commit();
    }

    public RankedTrack[] Top(bool liked, bool weekly = false)
    {
        using var db = _database.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = weekly ? """
            SELECT s.SongKey, s.Url, s.Title, s.Artist, s.Thumbnail, w.Likes, w.Dislikes
            FROM WeeklyScores w JOIN MusicScores s ON s.SongKey = w.SongKey
            WHERE w.WeekStart = $week AND w.Likes > 0 ORDER BY w.Likes DESC, s.Id LIMIT 15
            """ : """
            SELECT SongKey, Url, Title, Artist, Thumbnail, Likes, Dislikes FROM MusicScores
            """ + (liked ? " WHERE Likes > 0 ORDER BY Likes DESC, Id LIMIT 15"
                         : " WHERE Dislikes > 0 ORDER BY Dislikes DESC, Id LIMIT 15");
        if (weekly) cmd.Parameters.AddWithValue("$week", WeekOf(DateTimeOffset.UtcNow));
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
