using System.Buffers.Binary;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.SignalR;

namespace MiusicMaster.Services;

public sealed record SoundClip(string Name, string Emoji, string? Label = null)
{
    public string Url => $"/api/sounds/{Name}";
}

public sealed partial class Soundboard
{
    public const int MaxSeconds = 5;
    public const int MaxBytes = 44 + 12000 * 2 * MaxSeconds;
    private readonly JamDatabase _database;

    [GeneratedRegex(@"\A[a-z0-9_-]{1,32}\z")]
    public static partial Regex ValidName();

    public static readonly string[] Emojis = ["🦗", "👏", "😂", "🥁", "🔊", "🎺", "💀", "🐴"];

    public Soundboard(JamDatabase database)
    {
        _database = database;
        using var db = _database.Open();
        MediaCatalog.EnsureTable(db);
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS ChatSounds (
                Name TEXT PRIMARY KEY, Emoji TEXT NOT NULL, Content BLOB NOT NULL
            )
            """;
        cmd.ExecuteNonQuery();
    }

    public static bool ValidWav(ReadOnlySpan<byte> wav)
    {
        if (wav.Length is < 284 or > MaxBytes || wav.Length % 2 != 0) return false;
        return wav[..4].SequenceEqual("RIFF"u8)
            && BinaryPrimitives.ReadUInt32LittleEndian(wav[4..]) == wav.Length - 8
            && wav[8..16].SequenceEqual("WAVEfmt "u8)
            && wav[16..36].SequenceEqual(new byte[] { 16,0,0,0, 1,0,1,0, 224,46,0,0, 192,93,0,0, 2,0,16,0 })
            && wav[36..40].SequenceEqual("data"u8)
            && BinaryPrimitives.ReadUInt32LittleEndian(wav[40..]) == wav.Length - 44;
    }

    public SoundClip[] List(string query, int offset)
    {
        using var db = _database.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            SELECT s.Name, s.Emoji, a.Label FROM ChatSounds s
            LEFT JOIN MediaAttribution a ON a.Kind='sound' AND a.Name=s.Name
            WHERE instr(s.Name, $q) > 0 OR instr(lower(coalesce(a.Label,'')), $q) > 0
            ORDER BY s.Name LIMIT 24 OFFSET $offset
            """;
        cmd.Parameters.AddWithValue("$q", query);
        cmd.Parameters.AddWithValue("$offset", Math.Clamp(offset, 0, 1000));
        using var reader = cmd.ExecuteReader();
        var list = new List<SoundClip>();
        while (reader.Read()) list.Add(new(reader.GetString(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2)));
        return list.ToArray();
    }

    public SoundClip? Find(string name)
    {
        if (!ValidName().IsMatch(name)) return null;
        using var db = _database.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            SELECT s.Emoji,a.Label FROM ChatSounds s LEFT JOIN MediaAttribution a
            ON a.Kind='sound' AND a.Name=s.Name WHERE s.Name=$name
            """;
        cmd.Parameters.AddWithValue("$name", name);
        using var row = cmd.ExecuteReader();
        return row.Read() ? new(name, row.GetString(0), row.IsDBNull(1) ? null : row.GetString(1)) : null;
    }

    public byte[]? Read(string name)
    {
        using var db = _database.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT Content FROM ChatSounds WHERE Name = $name";
        cmd.Parameters.AddWithValue("$name", name);
        return cmd.ExecuteScalar() as byte[];
    }

    public bool Add(string name, string emoji, byte[] data, string? creator, string? owner = null)
    {
        using var db = _database.Open();
        using var tx = db.BeginTransaction();
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT OR IGNORE INTO ChatSounds SELECT $name, $emoji, $content
            WHERE (SELECT count(*) FROM ChatSounds) < 1000
            """;
        cmd.Parameters.AddWithValue("$name", name);
        cmd.Parameters.AddWithValue("$emoji", emoji);
        cmd.Parameters.AddWithValue("$content", data);
        if (cmd.ExecuteNonQuery() != 1) return false;
        MediaCatalog.Attribute(db, tx, "sound", name, creator, owner);
        tx.Commit();
        return true;
    }
}
