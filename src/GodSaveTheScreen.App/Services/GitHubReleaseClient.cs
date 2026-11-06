using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GodSaveTheScreen.App.Services;

/// <summary>Das neueste Release laut GitHub: Tag und Seite (beides Fremddaten, vom Dienst zu prüfen).</summary>
public sealed record ReleaseInfo(string Tag, string Url);

public enum ReleaseFetchStatus
{
    /// <summary>Antwort gelesen.</summary>
    Success,

    /// <summary>304: unverändert gegenüber dem gesendeten ETag.</summary>
    NotModified,

    /// <summary>Kein Netz, Zeitüberschreitung, Grenzwert, 404, zu große oder kaputte Antwort.</summary>
    Failed,
}

public sealed record ReleaseFetchResult(ReleaseFetchStatus Status, ReleaseInfo? Release = null, string? ETag = null, string? Error = null);

/// <summary>Fragt die GitHub-Releases ab (der einzige Netzwerkzugriff der Anwendung).</summary>
public interface IGitHubReleaseClient
{
    /// <summary>Die Prüfung ist möglich: die Repository-Adresse ist eine <c>https://github.com/…</c>-Adresse.</summary>
    bool IsConfigured { get; }

    /// <summary>Adresse des Repositorys ohne Schrägstrich am Ende (leer, wenn nicht konfiguriert).</summary>
    string RepositoryUrl { get; }

    /// <summary>Holt das neueste Release (<c>releases/latest</c>: ohne Entwürfe und Vorabversionen). Wirft nie außer bei Abbruch.</summary>
    Task<ReleaseFetchResult> GetLatestAsync(string? etag, CancellationToken cancellationToken = default);
}

/// <summary>
/// <c>GET https://api.github.com/repos/{owner}/{repo}/releases/latest</c> ohne Anmeldung. Gesendet werden nur <c>User-Agent</c>
/// (<c>GodSaveTheScreen/&lt;Version&gt;</c>, GitHub verlangt ihn), <c>Accept</c> und <c>If-None-Match</c> mit dem gespeicherten ETag –
/// sonst nichts. Zeitlimit 10 s, Antwort höchstens 256 KB, gelesen werden nur <c>tag_name</c> und <c>html_url</c>.
/// </summary>
public sealed partial class GitHubReleaseClient : IGitHubReleaseClient, IDisposable
{
    public const int MaxResponseBytes = 256 * 1024;

    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

    private readonly HttpClient? _http;
    private readonly Uri? _api;
    private readonly TimeSpan _timeout;

    /// <param name="repositoryUrl">Aus <c>AssemblyMetadata</c> <c>RepositoryUrl</c>; nur <c>https://github.com/owner/repo</c> ist zulässig, sonst ist die Prüfung aus.</param>
    /// <param name="appVersion">Für den <c>User-Agent</c>.</param>
    /// <param name="handler">Für Tests; standardmäßig der Systemproxy.</param>
    public GitHubReleaseClient(string? repositoryUrl, string appVersion, HttpMessageHandler? handler = null, TimeSpan? timeout = null)
    {
        _timeout = timeout ?? RequestTimeout;
        if (!TryParseRepository(repositoryUrl, out var baseUrl, out var api))
        {
            RepositoryUrl = string.Empty;
            return;
        }

        RepositoryUrl = baseUrl;
        _api = api;
        handler ??= new SocketsHttpHandler { DefaultProxyCredentials = CredentialCache.DefaultCredentials, AllowAutoRedirect = false };
        _http = new HttpClient(handler, disposeHandler: true) { Timeout = _timeout + TimeSpan.FromSeconds(5) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd($"GodSaveTheScreen/{CleanToken(appVersion)}");
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    public bool IsConfigured => _http is not null;

    public string RepositoryUrl { get; }

    public void Dispose() => _http?.Dispose();

    /// <summary>Zerlegt <c>https://github.com/owner/repo</c> (auch mit <c>.git</c> oder Schrägstrich); alles andere ist ungültig.</summary>
    public static bool TryParseRepository(string? url, out string baseUrl, out Uri api)
    {
        baseUrl = string.Empty;
        api = null!;
        if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase)
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !uri.IsDefaultPort
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment))
        {
            return false;
        }

        var segments = uri.AbsolutePath.Trim('/').Split('/');
        if (segments.Length != 2)
        {
            return false;
        }

        var owner = segments[0];
        var repo = segments[1].EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? segments[1][..^4] : segments[1];
        if (!NamePattern().IsMatch(owner) || !NamePattern().IsMatch(repo))
        {
            return false;
        }

        baseUrl = $"https://github.com/{owner}/{repo}";
        api = new Uri($"https://api.github.com/repos/{owner}/{repo}/releases/latest");
        return true;
    }

    public async Task<ReleaseFetchResult> GetLatestAsync(string? etag, CancellationToken cancellationToken = default)
    {
        if (_http is null || _api is null)
        {
            return new ReleaseFetchResult(ReleaseFetchStatus.Failed, Error: "nicht konfiguriert");
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_timeout);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, _api);
            if (!string.IsNullOrWhiteSpace(etag))
            {
                request.Headers.TryAddWithoutValidation("If-None-Match", etag);
            }

            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotModified)
            {
                return new ReleaseFetchResult(ReleaseFetchStatus.NotModified, ETag: etag);
            }

            if (response.StatusCode != HttpStatusCode.OK)
            {
                // 403/429 = Grenzwert, 404 = noch kein Release; beides ist kein Fehler für den Benutzer.
                return new ReleaseFetchResult(ReleaseFetchStatus.Failed, Error: $"HTTP {(int)response.StatusCode}");
            }

            if (response.Content.Headers.ContentLength is > MaxResponseBytes)
            {
                return new ReleaseFetchResult(ReleaseFetchStatus.Failed, Error: "Antwort zu groß");
            }

            var body = await ReadLimitedAsync(response, timeout.Token).ConfigureAwait(false);
            if (body is null)
            {
                return new ReleaseFetchResult(ReleaseFetchStatus.Failed, Error: "Antwort zu groß");
            }

            return Parse(body, response.Headers.ETag?.ToString());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return new ReleaseFetchResult(ReleaseFetchStatus.Failed, Error: "Zeitüberschreitung");
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException or NotSupportedException)
        {
            return new ReleaseFetchResult(ReleaseFetchStatus.Failed, Error: ex.Message);
        }
    }

    private static async Task<byte[]?> ReadLimitedAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > MaxResponseBytes)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    private static ReleaseFetchResult Parse(byte[] body, string? etag)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("tag_name", out var tag) || tag.ValueKind != JsonValueKind.String
                || !document.RootElement.TryGetProperty("html_url", out var url) || url.ValueKind != JsonValueKind.String)
            {
                return new ReleaseFetchResult(ReleaseFetchStatus.Failed, Error: "unerwartete Antwort");
            }

            var tagName = tag.GetString();
            var htmlUrl = url.GetString();
            if (string.IsNullOrWhiteSpace(tagName) || string.IsNullOrWhiteSpace(htmlUrl) || tagName.Length > 64 || htmlUrl.Length > 512)
            {
                return new ReleaseFetchResult(ReleaseFetchStatus.Failed, Error: "unerwartete Antwort");
            }

            return new ReleaseFetchResult(ReleaseFetchStatus.Success, new ReleaseInfo(tagName, htmlUrl), etag);
        }
        catch (JsonException ex)
        {
            return new ReleaseFetchResult(ReleaseFetchStatus.Failed, Error: ex.Message);
        }
    }

    /// <summary>Nur Zeichen, die im <c>User-Agent</c> unbedenklich sind (die Version stammt aus der eigenen Assembly).</summary>
    private static string CleanToken(string value) => new(value.Where(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '+').ToArray());

    [GeneratedRegex("^[A-Za-z0-9._-]{1,100}$")]
    private static partial Regex NamePattern();
}
