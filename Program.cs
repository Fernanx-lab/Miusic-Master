using System.Text.Json;
using System.Text.Json.Serialization;
using MiusicMaster.Hubs;
using MiusicMaster.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddSignalR()
    .AddJsonProtocol(o =>
    {
        o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
    });

builder.Services.AddSingleton<RoomManager>();
builder.Services.AddHttpClient<MetadataService>(c =>
{
    c.DefaultRequestHeaders.UserAgent.ParseAdd("MiusicMaster/1.0");
});

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapHub<JamHub>("/hub");

// Usado pela tela inicial para validar o código antes de entrar.
app.MapGet("/api/rooms/{code}", (string code, RoomManager rooms) =>
{
    var room = rooms.Get(code);
    return room is null
        ? Results.NotFound(new { exists = false })
        : Results.Ok(new { exists = true, code = room.Code, participants = room.Participants.Count });
});

app.MapFallbackToFile("index.html");

app.Run();
