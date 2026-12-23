using ImageMagick;

namespace MiusicMaster.Services;

public record Sticker(string Name)
{
    public string Url => "/api/stickers/" + Name;
}

public class StickerStore
{
    private readonly SemaphoreSlim _thumbnailSlots = new(2);
    public const int MaxBytes = 5 * 1024 * 1024;
    private readonly JamDatabase _database;

    public StickerStore(JamDatabase database)
    {
        _database = database;
        using var db = _database.Open();
        MediaCatalog.EnsureTable(db);
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS Stickers (
                Id INTEGER PRIMARY KEY,
                Name TEXT NOT NULL UNIQUE,
                Mime TEXT NOT NULL,
                Content BLOB NOT NULL
            );
            CREATE INDEX IF NOT EXISTS StickerNamesById ON Stickers(Id DESC, Name);
            CREATE TABLE IF NOT EXISTS StickerThumbnails (
                StickerId INTEGER PRIMARY KEY,
                Content BLOB NOT NULL
            );
            """;
        cmd.ExecuteNonQuery();
    }

    public List<Sticker> List()
    {
        using var db = _database.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT Name FROM Stickers ORDER BY Id DESC";
        using var rows = cmd.ExecuteReader();
        var items = new List<Sticker>();
        while (rows.Read()) items.Add(new(rows.GetString(0)));
        return items;
    }

    public bool ContainsUrl(string url)
    {
        const string prefix = "/api/stickers/";
        if (!url.StartsWith(prefix, StringComparison.Ordinal) || url.Length > prefix.Length + 32) return false;
        using var db = _database.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT 1 FROM Stickers WHERE Name = $name";
        cmd.Parameters.AddWithValue("$name", url[prefix.Length..]);
        return cmd.ExecuteScalar() != null;
    }

    // Busca só os nomes e a próxima posição. Uma inserção não desloca as outras páginas.
    public object Page(string term, long? before)
    {
        const int size = 18;
        using var db = _database.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            SELECT s.Id,s.Name,a.Label FROM Stickers s INDEXED BY StickerNamesById
            LEFT JOIN MediaAttribution a ON a.Kind='sticker' AND a.Name=s.Name
            WHERE s.Id < $before AND (instr(s.Name,$term)>0 OR instr(lower(coalesce(a.Label,'')),$term)>0)
            ORDER BY s.Id DESC LIMIT $limit
            """;
        cmd.Parameters.AddWithValue("$before", before ?? long.MaxValue);
        cmd.Parameters.AddWithValue("$term", term.Length <= 32 ? term : "!");
        cmd.Parameters.AddWithValue("$limit", size + 1);
        using var rows = cmd.ExecuteReader();
        var names = new List<string>(size);
        var labels = new Dictionary<string, string>();
        long? last = null;
        while (names.Count < size && rows.Read())
        {
            names.Add(rows.GetString(1));
            if (!rows.IsDBNull(2)) labels.Add(rows.GetString(1), rows.GetString(2));
            last = rows.GetInt64(0);
        }
        return new { names, labels, next = names.Count == size && rows.Read() ? last : null };
    }

    public async Task<IResult> Thumbnail(string name, HttpResponse response, CancellationToken ct)
    {
        await _thumbnailSlots.WaitAsync(ct);
        try
        {
            using var db = _database.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = """
                SELECT s.Id, t.Content FROM Stickers s
                LEFT JOIN StickerThumbnails t ON s.Id = t.StickerId WHERE s.Name = $name
                """;
            cmd.Parameters.AddWithValue("$name", name);
            long id;
            byte[]? thumb;
            using (var row = cmd.ExecuteReader())
            {
                if (!row.Read()) return Results.NotFound();
                id = row.GetInt64(0);
                thumb = row.IsDBNull(1) ? null : (byte[])row[1];
            }
            if (thumb == null)
            {
                // Uma prévia estática também para GIFs. O original só é aberto ao selecionar.
                cmd.Parameters.Clear();
                cmd.Parameters.AddWithValue("$id", id);
                cmd.CommandText = "SELECT Content FROM Stickers WHERE Id = $id";
                if (cmd.ExecuteScalar() is not byte[] original) return Results.NotFound();
                using var image = new MagickImage(original, new MagickReadSettings { FrameCount = 1 });
                if (image.Width > 128 || image.Height > 128) image.Thumbnail(128, 128);
                image.Strip();
                image.Quality = 76;
                thumb = image.ToByteArray(MagickFormat.WebP);
                cmd.CommandText = """
                    INSERT OR IGNORE INTO StickerThumbnails(StickerId,Content)
                    SELECT Id,$thumb FROM Stickers WHERE Id=$id AND Name=$name AND Content=$original
                    """;
                cmd.Parameters.AddWithValue("$thumb", thumb);
                cmd.Parameters.AddWithValue("$name", name);
                cmd.Parameters.AddWithValue("$original", original);
                cmd.ExecuteNonQuery();
            }
            response.Headers.CacheControl = "no-cache";
            return Results.Bytes(thumb, "image/webp");
        }
        finally { _thumbnailSlots.Release(); }
    }

    public IResult Read(string name, HttpResponse response)
    {
        using var db = _database.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT Mime, Content FROM Stickers WHERE Name = $name";
        cmd.Parameters.AddWithValue("$name", name);
        using var row = cmd.ExecuteReader();
        if (!row.Read()) return Results.NotFound();
        response.Headers.CacheControl = "no-cache";
        response.Headers.XContentTypeOptions = "nosniff";
        return Results.Bytes((byte[])row[1], row.GetString(0));
    }

    public bool Add(string name, byte[] bytes, bool square, string? creator = null, string? owner = null)
    {
        var format = bytes switch
        {
            [0xff, 0xd8, 0xff, ..] => MagickFormat.Jpeg,
            [137, 80, 78, 71, 13, 10, 26, 10, ..] => MagickFormat.Png,
            _ when bytes.AsSpan().StartsWith("GIF89a"u8) || bytes.AsSpan().StartsWith("GIF87a"u8) => MagickFormat.Gif,
            _ when bytes.Length >= 12 && bytes.AsSpan().StartsWith("RIFF"u8)
                && bytes.AsSpan(8).StartsWith("WEBP"u8) => MagickFormat.WebP,
            _ => throw new InvalidDataException()
        };
        var settings = new MagickReadSettings { Format = format, FrameCount = 101 };
        using var images = new MagickImageCollection();
        images.Ping(bytes, settings);
        if (images.Count is < 1 or > 100) throw new InvalidDataException();
        var width = images.Max(frame => Math.Max(frame.Page.Width, frame.Width));
        var height = images.Max(frame => Math.Max(frame.Page.Height, frame.Height));
        if (width > 4096 || height > 4096 || (long)width * height * images.Count > 20_000_000)
            throw new InvalidDataException();

        images.Read(bytes, settings);
        if (images.Count > 1) images.Coalesce();
        foreach (var frame in images)
        {
            frame.AutoOrient();
            frame.Strip();
            if (square)
            {
                var side = Math.Min(frame.Width, frame.Height);
                frame.Crop(side, side, Gravity.Center);
                frame.ResetPage();
            }
            if (frame.Width > 384 || frame.Height > 384) frame.Resize(384, 384);
        }
        var animated = images.Count > 1;
        var output = images.ToByteArray(animated ? MagickFormat.Gif : MagickFormat.Png);
        if (output.Length > MaxBytes) throw new InvalidDataException();

        using var db = _database.Open();
        using var tx = db.BeginTransaction();
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO Stickers (Name, Mime, Content) VALUES ($name, $mime, $content)
            ON CONFLICT(Name) DO NOTHING
            """;
        cmd.Parameters.AddWithValue("$name", name);
        cmd.Parameters.AddWithValue("$mime", animated ? "image/gif" : "image/png");
        cmd.Parameters.AddWithValue("$content", output);
        if (cmd.ExecuteNonQuery() != 1) return false;
        MediaCatalog.Attribute(db, tx, "sticker", name, creator, owner);
        tx.Commit();
        return true;
    }
}
