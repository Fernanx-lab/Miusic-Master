using System.Text.RegularExpressions;
using Microsoft.AspNetCore.SignalR;
using MiusicMaster.Hubs;
using ImageMagick;

namespace MiusicMaster.Services;

public static class StickerEndpoints
{
    public static void MapStickers(this WebApplication app)
    {
        var group = app.MapGroup("/api/stickers");
        group.MapGet("/", (StickerStore store) => store.List());
        group.MapGet("/gallery/page", (StickerStore store, string? q, long? before) =>
            store.Page(q?.Trim().ToLowerInvariant() ?? "", before));
        group.MapGet("/thumb/{name}", (StickerStore store, string name, HttpResponse response, CancellationToken ct) =>
            store.Thumbnail(name, response, ct));
        group.MapMethods("/{name}", ["HEAD"], (StickerStore store, string name) =>
            store.ContainsUrl("/api/stickers/" + name) ? Results.Ok() : Results.NotFound());
        group.MapGet("/{name}", (string name, StickerStore store, HttpResponse response) =>
            store.Read(name, response));
        group.MapPost("/{name}", Create);
    }

    private static async Task<IResult> Create(string name, bool square, HttpRequest request,
        StickerStore store, RoomManager rooms, IHubContext<JamHub> hub, CancellationToken ct)
    {
        if (rooms.MediaRoom(request) is null)
            return Results.BadRequest("Entre em uma sala para criar figurinhas.");
        if (!Regex.IsMatch(name, @"\A[a-z0-9_-]{1,32}\z"))
            return Results.BadRequest("Use até 32 letras minúsculas sem acento, números, hífen ou _.");
        if (request.ContentLength is not (> 0 and <= StickerStore.MaxBytes))
            return Results.BadRequest("Escolha um arquivo de até 5 MB.");

        var limit = request.HttpContext.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
        if (limit is { IsReadOnly: false }) limit.MaxRequestBodySize = StickerStore.MaxBytes;
        var bytes = new byte[request.ContentLength.Value];
        await request.Body.ReadExactlyAsync(bytes, ct);
        try
        {
            var creator = rooms.MediaCreator(request);
            if (creator == null) return Results.StatusCode(403);
            if (!store.Add(name, bytes, square, creator.Name, creator.Id))
                return Results.Conflict("Já existe uma figurinha com esse nome.");
        }
        catch (Exception ex) when (ex is MagickException or InvalidDataException
                                    or NotSupportedException or ArgumentException)
        {
            return Results.BadRequest("Use PNG, JPG, WebP ou GIF válido com até 4096 px por lado, 100 quadros e 20 megapixels no total.");
        }

        var sticker = new Sticker(name);
        await hub.Clients.All.SendAsync("StickerAdded", sticker);
        return Results.Created(sticker.Url, sticker);
    }
}
