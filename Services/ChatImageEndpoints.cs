using ImageMagick;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;
using MiusicMaster.Hubs;

namespace MiusicMaster.Services;

public static class ChatImageEndpoints
{
    private const int MaxBytes = 500 * 1024;
    private static readonly SemaphoreSlim Encoders = new(2);

    public static void MapChatImages(this WebApplication app)
    {
        app.MapPost("/api/chat/images", Upload);
        app.MapGet("/api/chat/images/{id:guid}", (Guid id, HttpRequest request, HttpResponse response, RoomManager rooms) =>
        {
            response.Headers.CacheControl = "private, no-store";
            var room = rooms.MediaRoom(request);
            if (room == null) return Results.NotFound();
            lock (room.Sync)
            {
                if (!room.ChatImages.TryGetValue(id, out var file) || rooms.MediaRoom(request) != room)
                    return Results.NotFound();
                var bytes = new byte[file.Length];
                file.Position = 0;
                file.ReadExactly(bytes);
                return Results.File(bytes, "image/webp");
            }
        });
    }

    private static byte[] Normalize(byte[] bytes)
    {
        if (bytes.Length < 16 || !bytes.AsSpan().StartsWith("RIFF"u8) || !bytes.AsSpan(8).StartsWith("WEBP"u8))
            throw new InvalidDataException();
        using var frames = new MagickImageCollection();
        var settings = new MagickReadSettings { Format = MagickFormat.WebP, FrameCount = 2 };
        frames.Ping(bytes, settings);
        if (frames.Count != 1 || frames[0].Width > 1600 || frames[0].Height > 1600)
            throw new InvalidDataException();
        using var image = new MagickImage(bytes, MagickFormat.WebP);
        image.Strip();
        foreach (var quality in new uint[] { 88, 72, 52, 32 })
        {
            image.Quality = quality;
            var clean = image.ToByteArray(MagickFormat.WebP);
            if (clean.Length <= MaxBytes) return clean;
        }
        throw new InvalidDataException();
    }

    private static async Task<IResult> Upload(HttpRequest request, RoomManager rooms,
        IHubContext<JamHub> hub, CancellationToken ct)
    {
        const int maxBody = MaxBytes + 8192;
        if (request.ContentLength is not (> 0 and <= maxBody) || !request.HasFormContentType)
            return Results.BadRequest("Envie uma imagem de até 500 KB.");
        var limit = request.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (limit is { IsReadOnly: false }) limit.MaxRequestBodySize = maxBody;
        FileStream? file = null;
        try
        {
            var (_, sender) = rooms.BeginImage(request);
            var form = await request.ReadFormAsync(ct);
            if (form.Files.Count != 1 || form.Files[0].Length > MaxBytes) throw new InvalidDataException();
            long? reply = long.TryParse(form["replyTo"], out var value) ? value : null;
            await using var input = form.Files[0].OpenReadStream();
            var bytes = new byte[form.Files[0].Length];
            await input.ReadExactlyAsync(bytes, ct);
            if (!await Encoders.WaitAsync(1000, ct)) return Results.StatusCode(429);
            try { bytes = Normalize(bytes); }
            finally { Encoders.Release(); }

            // A sala mantém o arquivo aberto até a exclusão ou a saída do histórico.
            file = new FileStream(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()),
                FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.DeleteOnClose);
            await file.WriteAsync(bytes, ct);
            await file.FlushAsync(ct);
            var (code, message) = rooms.SendMessage(sender.ConnectionId, form["text"], null, reply,
                image: file, uploader: sender);
            file = null;
            await hub.Clients.Group(code).SendAsync("ChatMessage", code, message);
            return Results.NoContent();
        }
        catch (HubException ex) { return Results.BadRequest(ex.Message); }
        catch (Exception ex) when (ex is InvalidDataException or MagickException or ArgumentException)
        {
            return Results.BadRequest("Imagem inválida. Tente outra imagem de até 1600 px e 500 KB.");
        }
        finally { file?.Dispose(); }
    }
}
