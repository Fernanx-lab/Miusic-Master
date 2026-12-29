using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.SignalR;
using MiusicMaster.Hubs;
using MiusicMaster.Models;
using MiusicMaster.Services;

var builder = WebApplication.CreateBuilder(args);

// ---------- Limites do servidor ----------
// Somente imagens do chat e figurinhas aceitam arquivos acima do limite padrão.
builder.WebHost.ConfigureKestrel(k =>
{
    k.Limits.MaxConcurrentConnections = 1000;
    k.Limits.MaxConcurrentUpgradedConnections = 1000;
    k.Limits.MaxRequestBodySize = 64 * 1024;
    k.Limits.MaxRequestHeadersTotalSize = 16 * 1024;
});

// Limite de requisições HTTP por IP (páginas, arquivos e a API de salas).
// O SignalR abre uma conexão só e é limitado por chamada, no HubRateLimitFilter.
// Os valores ficam em "Seguranca" no appsettings.json (no Docker, veja o docker-compose.yml).
var seguranca = builder.Configuration.GetSection("Seguranca");
var reqPorMinuto = seguranca.GetValue("RequisicoesPorMinutoPorIp", 600);

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.OnRejected = async (ctx, ct) =>
    {
        if (ctx.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retry))
            ctx.HttpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(retry.TotalSeconds)).ToString();
        await ctx.HttpContext.Response.WriteAsJsonAsync(
            new { error = "Muitas requisições. Espere um pouco e tente de novo." }, ct);
    };

    o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
        RateLimitPartition.GetSlidingWindowLimiter(ClientIp(ctx), _ => new SlidingWindowRateLimiterOptions
        {
            PermitLimit = reqPorMinuto,
            Window = TimeSpan.FromMinutes(1),
            SegmentsPerWindow = 6,
            QueueLimit = 0
        }));
});

builder.Services
    .AddSignalR(o =>
    {
        // As mensagens do cliente são pequenas (links, nomes, comandos).
        o.MaximumReceiveMessageSize = 8 * 1024;
        o.MaximumParallelInvocationsPerClient = 1;
        o.AddFilter<HubRateLimitFilter>();
    })
    .AddJsonProtocol(o =>
    {
        o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
    });

builder.Services.AddSingleton<RoomManager>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<RoomEntryGuard>();
builder.Services.AddSingleton<HubRateLimitFilter>();
builder.Services.AddSingleton<StickerStore>();
builder.Services.AddSingleton<JamDatabase>();
builder.Services.AddSingleton<Soundboard>();
builder.Services.AddSingleton<MyInstantsImporter>();
builder.Services.AddSingleton<MediaCatalog>();
builder.Services.AddSingleton<MachineNameStore>();
builder.Services.AddSingleton<RankingStore>();
builder.Services.AddMemoryCache();
// Sem redirecionamentos: o importador só pode falar com o próprio Myinstants.
builder.Services.AddHttpClient(MyInstantsImporter.ClientName, c =>
{
    c.DefaultRequestHeaders.UserAgent.ParseAdd("MiusicMaster/1.0");
    c.Timeout = TimeSpan.FromSeconds(10);
    c.MaxResponseContentBufferSize = MyInstantsImporter.MaxBytes;
}).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
builder.Services.AddHttpClient<YouTubeDataService>(c =>
{
    c.Timeout = TimeSpan.FromSeconds(10);
    c.MaxResponseContentBufferSize = 1024 * 1024;
});
builder.Services.AddHttpClient<MetadataService>(c =>
{
    c.DefaultRequestHeaders.UserAgent.ParseAdd("MiusicMaster/1.0");
    c.Timeout = TimeSpan.FromSeconds(10);
    c.MaxResponseContentBufferSize = 256 * 1024;
});

var app = builder.Build();

// Cabeçalhos básicos: impedem que o navegador "adivinhe" tipos e que outro site embuta a jam.
app.Use(async (ctx, next) =>
{
    var h = ctx.Response.Headers;
    h.XContentTypeOptions = "nosniff";
    h.XFrameOptions = "DENY";
    if ((ctx.Request.Path == "/" || ctx.Request.Path == "/index.html") && ctx.Request.Query.ContainsKey("room"))
    {
        h["Referrer-Policy"] = "no-referrer";
        ctx.Response.Redirect("/");
        return;
    }
    h["Referrer-Policy"] = "strict-origin-when-cross-origin";
    await next();
});

app.UseRateLimiter();
var entryGuard = app.Services.GetRequiredService<RoomEntryGuard>();
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path == "/" || ctx.Request.Path == "/index.html" || ctx.Request.Path == "/hub/negotiate")
        entryGuard.EnsureCookies(ctx);
    await next();
});

// Navegador sempre confere com o servidor se há versão nova (responde 304 rápido se não mudou).
// Sem isso, depois de uma atualização, cada um continua com o app.js antigo do cache.
var staticFiles = new StaticFileOptions
{
    OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = "no-cache"
};

app.UseDefaultFiles();
app.UseStaticFiles(staticFiles);

app.MapHub<JamHub>("/hub");
app.MapPost("/api/discovery/refresh", async (HttpRequest request, RoomManager rooms, YouTubeDataService youtube,
    IHubContext<JamHub> hub, CancellationToken ct) =>
{
    var room = rooms.MediaRoom(request);
    var host = rooms.MediaCreator(request);
    if (room is null || host is not { IsHost: true }) return Results.StatusCode(403);
    if (await rooms.RefreshDiscovery(room, host, youtube, ct))
    {
        RoomState snapshot;
        lock (room.Sync) snapshot = room.Snapshot();
        await hub.Clients.Group(room.Code).SendAsync("StateUpdated", snapshot);
    }
    return Results.NoContent();
});
app.MapStickers();
MediaCatalog.Map(app);
app.MapChatImages();
app.MapGet("/api/sounds", (Soundboard board, string? q, int? offset) =>
    board.List(q is { Length: <= 32 } ? q.Trim().ToLowerInvariant() : q == null ? "" : "!", offset ?? 0));
app.MapGet("/api/sound-import", async (MyInstantsImporter importer, RoomManager rooms, string? url,
    HttpRequest request, HttpResponse response, CancellationToken ct) =>
    rooms.MediaCreator(request) is { } person
        ? await importer.Import(person.MediaToken, url, response, ct)
        : Results.StatusCode(403));
app.MapGet("/api/sounds/{name}", (Soundboard board, string name, HttpResponse response) =>
{
    if (!Soundboard.ValidName().IsMatch(name) || board.Read(name) is not { } bytes) return Results.NotFound();
    response.Headers.CacheControl = "no-cache";
    return Results.Bytes(bytes, "audio/wav");
});
app.MapPost("/api/sounds/{name}", async (Soundboard board, RoomManager rooms, string name, string emoji, HttpRequest request, CancellationToken ct) =>
{
    if (rooms.MediaRoom(request) == null) return Results.StatusCode(403);
    if (!Soundboard.ValidName().IsMatch(name) || !Soundboard.Emojis.Contains(emoji) ||
        request.ContentLength is not (>= 284 and <= Soundboard.MaxBytes))
        return Results.BadRequest("Confira o nome, emoji e duração do som.");
    var limit = request.HttpContext.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
    if (limit is { IsReadOnly: false }) limit.MaxRequestBodySize = Soundboard.MaxBytes;
    var bytes = new byte[request.ContentLength.Value];
    await request.Body.ReadExactlyAsync(bytes, ct);
    if (!Soundboard.ValidWav(bytes)) return Results.BadRequest($"Envie um trecho de áudio de até {Soundboard.MaxSeconds} segundos.");
    var creator = rooms.MediaCreator(request);
    if (creator == null) return Results.StatusCode(403);
    return board.Add(name, emoji, bytes, creator.Name, creator.Id) ? Results.NoContent() :
        Results.Conflict("Já existe um som com esse nome ou a galeria está cheia.");
});
app.MapGet("/api/photos/{id:guid}", (Guid id, RoomManager rooms, HttpRequest request, HttpResponse response) =>
{
    var room = rooms.MediaRoom(request);
    if (room is null) return Results.NotFound();
    ParticipantPhoto? photo;
    lock (room.Sync)
        photo = room.Participants.FirstOrDefault(p => p.Photo?.Id == id)?.Photo;
    response.Headers.CacheControl = "private, no-store";
    return photo is null ? Results.NotFound() : Results.Bytes(photo.Bytes, "image/jpeg");
});
app.MapGet("/api/chat/config", () => new { giphyKey = builder.Configuration["Giphy:PublicKey"] });

// Endereço preferido da jam (ex.: http://nome-do-pc:8080). O YouTube bloqueia músicas
// de gravadora (erro 150) quando a página é aberta por um IP numérico; com o nome, toca.
app.MapGet("/api/config", (IConfiguration config, YouTubeDataService youtube) =>
    Results.Ok(new { urlPreferida = config["UrlPreferida"] ?? "", buscaYouTube = youtube.Enabled, silentRename = true,
        soundMaxSeconds = Soundboard.MaxSeconds }));

app.MapGet("/api/rooms", (RoomManager rooms, HttpResponse response) =>
{
    response.Headers.CacheControl = "no-store";
    return Results.Ok(rooms.ActiveRooms());
});

app.MapGet("/api/rooms/{**obsolete}", () => Results.NotFound());

app.MapFallbackToFile("index.html", staticFiles);

app.Run();

static string ClientIp(HttpContext ctx) => ctx.Connection.RemoteIpAddress?.ToString() ?? "desconhecido";
