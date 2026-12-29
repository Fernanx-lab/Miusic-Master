using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Caching.Memory;
using MiusicMaster.Models;
using System.Security.Cryptography;

namespace MiusicMaster.Services;

public sealed class RoomEntryGuard(IMemoryCache cache, TimeProvider clock)
{
    private const string Cookie = "jam.entry";
    private const string VoterCookie = "jam.voter";
    private readonly IDataProtector _tokens = new EphemeralDataProtectionProvider().CreateProtector(Cookie);
    private readonly object _sync = new();
    private sealed record Failures(int Count, DateTimeOffset Last, DateTimeOffset Until);

    private Guid? Read(HttpRequest request)
    {
        if (request.Cookies[Cookie] is not { } value) return null;
        try { return Guid.TryParse(_tokens.Unprotect(value), out var id) ? id : null; }
        catch (CryptographicException) { return null; }
    }

    public void EnsureCookies(HttpContext context)
    {
        if (Read(context.Request) is null)
            SetCookie(context, Cookie, _tokens.Protect(Guid.NewGuid().ToString()), TimeSpan.FromDays(1));
        if (ReadVoter(context.Request) is null)
            SetCookie(context, VoterCookie, Guid.NewGuid().ToString("N"), TimeSpan.FromDays(365));
    }

    private static void SetCookie(HttpContext context, string name, string value, TimeSpan lifetime) =>
        context.Response.Cookies.Append(name, value, new CookieOptions {
            HttpOnly = true, SameSite = SameSiteMode.Lax, Secure = context.Request.IsHttps, Path = "/", MaxAge = lifetime
        });

    // Identificador anônimo usado apenas para reunir os votos do mesmo navegador.
    private static Guid? ReadVoter(HttpRequest request) =>
        Guid.TryParseExact(request.Cookies[VoterCookie], "N", out var id) && id != Guid.Empty ? id : null;

    public Guid? TryVoter(HubCallerContext caller) =>
        caller.GetHttpContext() is { } http ? ReadVoter(http.Request) : null;

    public Guid? TryBrowser(HubCallerContext caller) =>
        caller.GetHttpContext() is { } http ? Read(http.Request) : null;

    public Guid Browser(HubCallerContext caller) =>
        TryBrowser(caller) ?? throw new HubException("Permita os cookies deste site e recarregue a página para entrar.");

    private static void Check(DateTimeOffset until, DateTimeOffset now)
    {
        var seconds = (int)Math.Ceiling((until - now).TotalSeconds);
        if (seconds <= 0) return;
        var wait = seconds < 60 ? $"{seconds} s" : seconds % 60 == 0
            ? $"{seconds / 60} min" : $"{seconds / 60} min e {seconds % 60} s";
        throw new HubException($"Muitos códigos incorretos. Tente entrar novamente em {wait}.");
    }

    public void CheckWait(Guid id)
    {
        if (cache.Get<Failures>(id) is { } failures) Check(failures.Until, clock.GetUtcNow());
    }

    public Room Resolve(Guid id, Func<Room?> lookup)
    {
        // A consulta em memória e a contagem são atômicas mesmo com várias abas.
        lock (_sync)
        {
            var now = clock.GetUtcNow();
            var previous = cache.Get<Failures>(id);
            if (previous != null) Check(previous.Until, now);
            if (lookup() is { } room) return room;

            var count = previous != null && now - previous.Last < TimeSpan.FromHours(1)
                ? previous.Count + 1 : 1;
            var seconds = count switch { 5 => 30, 10 => 120, 15 => 600, >= 20 => 1800, _ => 0 };
            var until = now.AddSeconds(seconds);
            cache.Set(id, new Failures(count, now, until), TimeSpan.FromHours(1));
            Check(until, now);
            throw new HubException("Sala não encontrada. Confira o código.");
        }
    }
}
