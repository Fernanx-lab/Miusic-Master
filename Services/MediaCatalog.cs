using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.AspNetCore.SignalR;
using MiusicMaster.Hubs;

namespace MiusicMaster.Services;

public sealed class MediaCatalog(JamDatabase database, IConfiguration config, IMemoryCache cache)
{
    private static readonly TimeSpan AdminSessionLifetime = TimeSpan.FromMinutes(15);
    private readonly TokenBucketRateLimiter _attempts = new(new()
    {
        TokenLimit = 8, TokensPerPeriod = 4, ReplenishmentPeriod = TimeSpan.FromMinutes(1),
        AutoReplenishment = true, QueueLimit = 0
    });

    public static void EnsureTable(SqliteConnection db)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS MediaAttribution (
              Kind TEXT NOT NULL, Name TEXT NOT NULL, Owner TEXT, Creator TEXT,
              Label TEXT, PRIMARY KEY (Kind, Name)
            )
            """;
        cmd.ExecuteNonQuery();
    }

    public static void Attribute(SqliteConnection db, SqliteTransaction tx, string kind, string name,
        string? creator, string? owner)
    {
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "INSERT INTO MediaAttribution(Kind,Name,Creator,Owner) VALUES($kind,$name,$creator,$owner)";
        cmd.Parameters.AddWithValue("$kind", kind);
        cmd.Parameters.AddWithValue("$name", name);
        cmd.Parameters.AddWithValue("$creator", (object?)creator ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$owner", (object?)owner ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    private static bool IsProtectedTransport(HttpContext ctx)
    {
        var host = ctx.Request.Host.Host;
        var localHost = host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || (IPAddress.TryParse(host, out var hostIp) && IPAddress.IsLoopback(hostIp));
        return ctx.Request.IsHttps || (localHost && ctx.Connection.RemoteIpAddress is { } ip && IPAddress.IsLoopback(ip));
    }

    private IResult Login(HttpContext ctx, string? supplied)
    {
        if (!IsProtectedTransport(ctx)) return Results.StatusCode(403);
        var password = config["MediaAdmin:Password"];
        var secretPath = Path.Combine(database.DataDirectory, "media-admin.sha256");
        if (string.IsNullOrWhiteSpace(password) && !File.Exists(secretPath)) return Results.StatusCode(403);
        using var lease = _attempts.AttemptAcquire();
        if (!lease.IsAcquired) return Results.StatusCode(429);
        if (supplied is not { Length: > 0 and <= 256 }) return Results.Unauthorized();
        var expected = string.IsNullOrWhiteSpace(password) ? File.ReadAllText(secretPath).Trim()
            : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(password)));
        var actual = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(supplied)));
        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(actual), Encoding.ASCII.GetBytes(expected)))
            return Results.Unauthorized();
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        cache.Set("media-admin:" + token, true, AdminSessionLifetime);
        ctx.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new { token, expiresInSeconds = (int)AdminSessionLifetime.TotalSeconds });
    }

    private int Authorize(HttpContext ctx)
    {
        if (!IsProtectedTransport(ctx)) return 403;
        if (!ctx.Request.Headers.TryGetValue("X-Media-Admin", out var token)) return 401;
        return token.ToString().Length == 64 && cache.Get<bool>("media-admin:" + token) ? 200 : 401;
    }

    public static void Map(WebApplication app)
    {
        var group = app.MapGroup("/api/media-library");
        group.AddEndpointFilter(async (call, next) =>
        {
            call.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(call);
        });
        group.MapPost("/logout", (HttpContext ctx, MediaCatalog catalog) => catalog.Logout(ctx));
        group.MapPost("/login", (HttpContext ctx, MediaCatalog catalog, AdminLogin login) =>
            catalog.Login(ctx, login.Password));
        group.MapGet("/rooms", (HttpContext ctx, MediaCatalog catalog, RoomManager rooms, MachineNameStore machines) =>
            catalog.ListRooms(ctx, rooms, machines));
        group.MapGet("/machines", (HttpContext ctx, MediaCatalog catalog, MachineNameStore machines) =>
            catalog.ListMachines(ctx, machines));
        group.MapPost("/machines", (HttpContext ctx, MediaCatalog catalog, MachineNameStore machines, MachineName label) =>
            catalog.SaveMachineName(ctx, machines, label, createOnly: true));
        group.MapPut("/machines", (HttpContext ctx, MediaCatalog catalog, MachineNameStore machines, MachineName label) =>
            catalog.SaveMachineName(ctx, machines, label, createOnly: false));
        group.MapGet("/", (HttpContext ctx, MediaCatalog catalog, StickerStore stickers, Soundboard sounds,
            string? kind, int? offset) => catalog.List(ctx, kind, offset));
        group.MapDelete("/{kind}/{name}", (HttpContext ctx, MediaCatalog catalog, StickerStore stickers, Soundboard sounds,
            string kind, string name) => catalog.Change(ctx, kind, name, null));
        group.MapPut("/{kind}/{name}", (HttpContext ctx, MediaCatalog catalog, StickerStore stickers, Soundboard sounds,
            string kind, string name, MediaLabel label) => label.Label?.Trim() is { Length: > 0 and <= 48 } text
                ? catalog.Change(ctx, kind, name, text) : Results.BadRequest("Use de 1 a 48 caracteres."));
        app.MapDelete("/api/media-session/{kind}/{name}", async (HttpContext ctx, MediaCatalog catalog,
            RoomManager rooms, IHubContext<JamHub> hub, string kind, string name) =>
        {
            var creator = rooms.MediaCreator(ctx.Request);
            if (creator == null) return Results.StatusCode(403);
            var result = catalog.Change(ctx, kind, name, null, creator.Id);
            if (result is IStatusCodeHttpResult { StatusCode: 204 })
                await hub.Clients.All.SendAsync("MediaRemoved", kind, name);
            return result;
        });
    }

    private IResult Logout(HttpContext ctx)
    {
        var auth = Authorize(ctx);
        if (auth != 200) return Results.StatusCode(auth);
        cache.Remove("media-admin:" + ctx.Request.Headers["X-Media-Admin"]);
        return Results.NoContent();
    }

    private IResult ListRooms(HttpContext ctx, RoomManager rooms, MachineNameStore machines)
    {
        var auth = Authorize(ctx);
        return auth == 200 ? Results.Ok(rooms.AdminRooms(machines.List())) : Results.StatusCode(auth);
    }

    private IResult ListMachines(HttpContext ctx, MachineNameStore machines)
    {
        var auth = Authorize(ctx);
        if (auth != 200) return Results.StatusCode(auth);
        var entries = machines.List().OrderBy(entry => entry.Value, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(entry => entry.Key, StringComparer.Ordinal)
            .Select(entry => new { ipAddress = entry.Key, name = entry.Value }).ToArray();
        return Results.Ok(entries);
    }

    private IResult SaveMachineName(HttpContext ctx, MachineNameStore machines, MachineName label, bool createOnly)
    {
        var auth = Authorize(ctx);
        if (auth != 200) return Results.StatusCode(auth);
        if (label.IpAddress?.Trim() is not { Length: > 0 and <= 64 } ip || !IPAddress.TryParse(ip, out var address) ||
            (address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && ip != address.ToString()))
            return Results.BadRequest("Informe um endereço IP válido.");
        if (label.Name?.Trim() is not { Length: <= 64 } name || name.Any(char.IsControl))
            return Results.BadRequest("Use até 64 caracteres no nome da máquina.");
        if (createOnly && name.Length == 0) return Results.BadRequest("Informe o nome da máquina.");
        var ipAddress = (address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address).ToString();
        var saved = machines.Save(ipAddress, name, createOnly);
        if (!createOnly) return Results.NoContent();
        return saved ? Results.Json(new { ipAddress }, statusCode: StatusCodes.Status201Created)
            : Results.Conflict("Já existe uma máquina cadastrada para esse IP. Edite o cadastro na lista.");
    }

    public sealed record MachineName(string? IpAddress, string? Name);
    public sealed record MediaLabel(string? Label);
    public sealed record AdminLogin(string? Password);

    private static string? Table(string? kind) => kind switch
    {
        "sound" => "ChatSounds",
        "sticker" => "Stickers",
        _ => null
    };

    private IResult List(HttpContext ctx, string? kind, int? offset)
    {
        ctx.Response.Headers.CacheControl = "no-store";
        var table = Table(kind);
        if (table == null) return Results.BadRequest();
        var auth = Authorize(ctx);
        if (auth != 200) return Results.StatusCode(auth);
        using var db = database.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = $"""
            SELECT m.Name, a.Creator, a.Label FROM {table} m
            LEFT JOIN MediaAttribution a ON a.Kind = $kind AND a.Name = m.Name
            ORDER BY m.Name LIMIT 41 OFFSET $offset
            """;
        cmd.Parameters.AddWithValue("$kind", kind!);
        var start = Math.Max(0, offset ?? 0);
        cmd.Parameters.AddWithValue("$offset", start);
        using var rows = cmd.ExecuteReader();
        var items = new List<object>();
        while (items.Count < 40 && rows.Read())
            items.Add(new { name = rows.GetString(0), creator = rows.IsDBNull(1) ? null : rows.GetString(1),
                label = rows.IsDBNull(2) ? null : rows.GetString(2) });
        bool more = items.Count == 40 && rows.Read();
        return Results.Ok(new { items, more });
    }

    private IResult Change(HttpContext ctx, string kind, string name, string? label, string? owner = null)
    {
        var table = Table(kind);
        if (table == null || !Soundboard.ValidName().IsMatch(name)) return Results.NotFound();
        if (owner == null)
        {
            var auth = Authorize(ctx);
            if (auth != 200) return Results.StatusCode(auth);
        }
        using var db = database.Open();
        using var tx = db.BeginTransaction();
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.Parameters.AddWithValue("$kind", kind);
        cmd.Parameters.AddWithValue("$name", name);
        if (owner != null)
        {
            cmd.CommandText = "SELECT 1 FROM MediaAttribution WHERE Kind=$kind AND Name=$name AND Owner=$owner";
            cmd.Parameters.AddWithValue("$owner", owner);
            if (cmd.ExecuteScalar() == null) return Results.StatusCode(403);
        }
        if (label != null)
        {
            cmd.CommandText = $"""
                INSERT INTO MediaAttribution(Kind,Name,Label)
                SELECT $kind,Name,$label FROM {table} WHERE Name=$name
                ON CONFLICT(Kind,Name) DO UPDATE SET Label=excluded.Label
                """;
            cmd.Parameters.AddWithValue("$label", label);
            if (cmd.ExecuteNonQuery() == 0) return Results.NotFound();
        }
        else
        {
            if (kind == "sticker")
            {
                cmd.CommandText = "DELETE FROM StickerThumbnails WHERE StickerId IN (SELECT Id FROM Stickers WHERE Name=$name)";
                cmd.ExecuteNonQuery();
            }
            cmd.CommandText = $"DELETE FROM {table} WHERE Name=$name";
            if (cmd.ExecuteNonQuery() == 0) return Results.NotFound();
            cmd.CommandText = "DELETE FROM MediaAttribution WHERE Kind=$kind AND Name=$name";
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
        return Results.NoContent();
    }
}
