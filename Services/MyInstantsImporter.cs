using System.Net;
using System.Text.RegularExpressions;
using System.Threading.RateLimiting;

namespace MiusicMaster.Services;

/// <summary>
/// Baixa o áudio de uma página do Myinstants para o painel Sons. O navegador não consegue fazer isso
/// sozinho porque o site não libera o acesso a partir de outras origens.
/// </summary>
public sealed partial class MyInstantsImporter(IHttpClientFactory clients, ILogger<MyInstantsImporter> logger)
{
    public const string ClientName = "myinstants";
    public const int MaxBytes = 8 * 1024 * 1024;
    private const string Origin = "https://www.myinstants.com";

    private readonly SemaphoreSlim _slots = new(2);
    private readonly PartitionedRateLimiter<Guid> _limiter = PartitionedRateLimiter.Create<Guid, Guid>(session =>
        RateLimitPartition.GetFixedWindowLimiter(session, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0
        }));

    [GeneratedRegex(@"\A/(?:[a-z]{2}(?:-[a-z]{2})?/)?instant/(?<slug>[^/\\]{1,200})/?\z", RegexOptions.IgnoreCase)]
    private static partial Regex PagePath();

    [GeneratedRegex(@"\A/media/sounds/[^/\\]{1,200}\z")]
    private static partial Regex AudioPath();

    [GeneratedRegex("""<meta\s+property="og:audio"\s+content="(?<url>[^"]{1,500})""", RegexOptions.IgnoreCase)]
    private static partial Regex AudioTag();

    [GeneratedRegex("""<h1\s+id="instant-page-title"[^>]*>(?<title>[^<]{1,200})</h1>""", RegexOptions.IgnoreCase)]
    private static partial Regex TitleTag();

    /// <summary>
    /// Só o caminho vem de quem colou o link. O endereço é remontado com o domínio fixo, para que
    /// ninguém use o servidor para acessar outros sites ou a rede interna.
    /// </summary>
    public static string? PageUrl(string? link)
    {
        if (link is not { Length: > 0 and <= 500 }) return null;
        link = link.Trim();
        if (!link.Contains("://")) link = "https://" + link;
        if (!Uri.TryCreate(link, UriKind.Absolute, out var uri) || !IsMyInstants(uri)) return null;
        var path = PagePath().Match(uri.AbsolutePath);
        return path.Success ? $"{Origin}/pt/instant/{path.Groups["slug"].Value}/" : null;
    }

    private static string? AudioUrl(string value) =>
        Uri.TryCreate(new Uri(Origin), WebUtility.HtmlDecode(value), out var uri)
            && IsMyInstants(uri) && AudioPath().IsMatch(uri.AbsolutePath)
            ? Origin + uri.AbsolutePath : null;

    private static bool IsMyInstants(Uri uri) =>
        (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
        && uri.IsDefaultPort && uri.UserInfo.Length == 0
        && uri.Host is "www.myinstants.com" or "myinstants.com";

    public async Task<IResult> Import(Guid session, string? link, HttpResponse response, CancellationToken ct)
    {
        if (PageUrl(link) is not { } page)
            return Results.BadRequest("Cole o link da página de um som do Myinstants.");
        using var lease = _limiter.AttemptAcquire(session);
        if (!lease.IsAcquired)
            return Results.Text("Muitas importações seguidas. Espere um minuto.", statusCode: 429);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        var acquired = false;
        try
        {
            await _slots.WaitAsync(timeout.Token);
            acquired = true;
            var http = clients.CreateClient(ClientName);
            using var pageResponse = await http.GetAsync(page, timeout.Token);
            if (pageResponse.StatusCode == HttpStatusCode.NotFound)
                return Results.NotFound("Esse som não existe no Myinstants. Confira o link.");
            pageResponse.EnsureSuccessStatusCode();
            var html = await pageResponse.Content.ReadAsStringAsync(timeout.Token);
            if (AudioUrl(AudioTag().Match(html).Groups["url"].Value) is not { } audio)
            {
                logger.LogWarning("Página do Myinstants sem áudio reconhecido: {Page}", page);
                return Unavailable();
            }

            using var audioResponse = await http.GetAsync(audio, timeout.Token);
            audioResponse.EnsureSuccessStatusCode();
            if (audioResponse.Content.Headers.ContentType?.MediaType?.StartsWith("audio/", StringComparison.OrdinalIgnoreCase) != true)
                return Unavailable();
            var bytes = await audioResponse.Content.ReadAsByteArrayAsync(timeout.Token);

            var title = WebUtility.HtmlDecode(TitleTag().Match(html).Groups["title"].Value).Trim();
            response.Headers["X-Sound-Title"] = Uri.EscapeDataString(title);
            response.Headers.CacheControl = "no-store";
            return Results.Bytes(bytes, "audio/mpeg");
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or OperationCanceledException)
        {
            logger.LogWarning(ex, "Falha ao importar {Page}", page);
            return Unavailable();
        }
        finally
        {
            if (acquired) _slots.Release();
        }
    }

    private static IResult Unavailable() => Results.Text(
        "Não foi possível buscar o som no Myinstants. Baixe o arquivo e envie pelo campo Arquivo de áudio.", statusCode: 502);
}
