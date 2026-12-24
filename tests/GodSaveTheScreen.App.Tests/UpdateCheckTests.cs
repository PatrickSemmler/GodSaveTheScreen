#pragma warning disable xUnit1051 // Die Tests brauchen keine Abbruchbarkeit
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using GodSaveTheScreen.App.Capture;
using GodSaveTheScreen.App.Resources;
using GodSaveTheScreen.App.Services;
using GodSaveTheScreen.App.ViewModels;
using GodSaveTheScreen.Core.Capture;
using GodSaveTheScreen.Core.Services;
using GodSaveTheScreen.Core.Settings;
using GodSaveTheScreen.Core.Updates;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Win32;
using NSubstitute;

namespace GodSaveTheScreen.App.Tests;

/// <summary>Ersetzt das Netz: liefert vorbereitete Antworten und zählt die Aufrufe. Es geht nie eine echte Anfrage hinaus.</summary>
internal sealed class StubHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _respond;

    public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond)
        : this((request, _) => Task.FromResult(respond(request)))
    {
    }

    public StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) => _respond = respond;

    public int Calls { get; private set; }

    public List<HttpRequestMessage> Requests { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Calls++;
        Requests.Add(request);
        return await _respond(request, cancellationToken);
    }

    public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK, string? etag = null)
    {
        var response = new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        if (etag is not null)
        {
            response.Headers.TryAddWithoutValidation("ETag", etag);
        }

        return response;
    }

    public static string Release(string tag = "v1.10.2.0", string? url = null) =>
        $"{{\"tag_name\":\"{tag}\",\"html_url\":\"{url ?? "https://github.com/PatrickSemmler/GodSaveTheScreen/releases/tag/" + tag}\",\"draft\":false,\"prerelease\":false,\"name\":\"x\"}}";
}

public sealed class GitHubReleaseClientTests
{
    private const string Repo = "https://github.com/PatrickSemmler/GodSaveTheScreen";

    private static GitHubReleaseClient Create(StubHandler handler, TimeSpan? timeout = null) => new(Repo, "1.18.0.0", handler, timeout);

    [Fact]
    public async Task Erfolg_LiestTagUndSeiteUndETag_UndSendetNurDieVorgesehenenKopfzeilen()
    {
        var handler = new StubHandler(_ => StubHandler.Json(StubHandler.Release("v1.19.0.0"), etag: "\"abc\""));
        using var client = Create(handler);

        var result = await client.GetLatestAsync("\"alt\"");

        result.Status.ShouldBe(ReleaseFetchStatus.Success);
        result.Release.ShouldBe(new ReleaseInfo("v1.19.0.0", "https://github.com/PatrickSemmler/GodSaveTheScreen/releases/tag/v1.19.0.0"));
        result.ETag.ShouldBe("\"abc\"");
        var request = handler.Requests.Single();
        request.Method.ShouldBe(HttpMethod.Get);
        request.RequestUri!.AbsoluteUri.ShouldBe("https://api.github.com/repos/PatrickSemmler/GodSaveTheScreen/releases/latest");
        request.Headers.UserAgent.ToString().ShouldBe("GodSaveTheScreen/1.18.0.0");
        request.Headers.Accept.ToString().ShouldBe("application/vnd.github+json");
        request.Headers.GetValues("If-None-Match").ShouldBe(["\"alt\""]);
        request.Headers.Authorization.ShouldBeNull();
        request.Headers.Select(h => h.Key).Order().ToList().ShouldBe(["Accept", "If-None-Match", "User-Agent"]); // keine weiteren Daten, keine Kennung
    }

    [Fact]
    public async Task OhneETag_WirdKeinIfNoneMatchGesendet()
    {
        var handler = new StubHandler(_ => StubHandler.Json(StubHandler.Release()));
        using var client = Create(handler);

        await client.GetLatestAsync(null);

        handler.Requests.Single().Headers.Contains("If-None-Match").ShouldBeFalse();
    }

    [Fact]
    public async Task NichtGeaendert_304()
    {
        using var client = Create(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.NotModified)));

        var result = await client.GetLatestAsync("\"abc\"");

        result.Status.ShouldBe(ReleaseFetchStatus.NotModified);
        result.ETag.ShouldBe("\"abc\"");
        result.Release.ShouldBeNull();
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.Redirect)]
    public async Task GrenzwertNichtGefundenUndAndereStatus_SindEinStillerFehler(HttpStatusCode status)
    {
        using var client = Create(new StubHandler(_ => StubHandler.Json("{\"message\":\"rate limit\"}", status)));

        var result = await client.GetLatestAsync(null);

        result.Status.ShouldBe(ReleaseFetchStatus.Failed);
        result.Release.ShouldBeNull();
    }

    [Fact]
    public async Task Zeitueberschreitung_IstEinFehlerKeinHaengen()
    {
        var handler = new StubHandler(async (_, token) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30), token);
            return StubHandler.Json("{}");
        });
        using var client = Create(handler, TimeSpan.FromMilliseconds(150));

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var result = await client.GetLatestAsync(null);

        result.Status.ShouldBe(ReleaseFetchStatus.Failed);
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Abbruch_DurchDenAufrufer_WirdWeitergegeben()
    {
        var handler = new StubHandler(async (_, token) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30), token);
            return StubHandler.Json("{}");
        });
        using var client = Create(handler);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Should.ThrowAsync<OperationCanceledException>(() => client.GetLatestAsync(null, cancellation.Token));
    }

    [Theory]
    [InlineData("kein json")]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("{\"tag_name\":1,\"html_url\":\"x\"}")]
    [InlineData("{\"tag_name\":\"v1.0.0\"}")]
    [InlineData("{\"html_url\":\"https://github.com/x\"}")]
    [InlineData("{\"tag_name\":\"\",\"html_url\":\"https://github.com/x\"}")]
    [InlineData("{\"tag_name\":null,\"html_url\":null}")]
    public async Task KaputteOderUnvollstaendigeAntwort_IstEinFehler(string body)
    {
        using var client = Create(new StubHandler(_ => StubHandler.Json(body)));

        var result = await client.GetLatestAsync(null);

        result.Status.ShouldBe(ReleaseFetchStatus.Failed);
    }

    [Fact]
    public async Task ZuGrosseAntwort_WirdAbgewiesen_AuchOhneContentLength()
    {
        var padding = new string('x', GitHubReleaseClient.MaxResponseBytes + 10);
        var json = "{\"tag_name\":\"v9.9.9.9\",\"html_url\":\"https://github.com/PatrickSemmler/GodSaveTheScreen/releases/tag/v9.9.9.9\",\"body\":\"" + padding + "\"}";
        using var chunked = Create(new StubHandler(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(json))) };
            return response;
        }));
        using var declared = Create(new StubHandler(_ => StubHandler.Json(json)));

        (await chunked.GetLatestAsync(null)).Status.ShouldBe(ReleaseFetchStatus.Failed);
        (await declared.GetLatestAsync(null)).Status.ShouldBe(ReleaseFetchStatus.Failed);
    }

    [Fact]
    public async Task GrosseAberErlaubteAntwort_WirdGelesen()
    {
        var padding = new string('x', GitHubReleaseClient.MaxResponseBytes - 1000);
        var json = "{\"tag_name\":\"v1.19.0.0\",\"html_url\":\"https://github.com/PatrickSemmler/GodSaveTheScreen/releases/tag/v1.19.0.0\",\"body\":\"" + padding + "\"}";
        using var client = Create(new StubHandler(_ => StubHandler.Json(json)));

        (await client.GetLatestAsync(null)).Status.ShouldBe(ReleaseFetchStatus.Success);
    }

    [Fact]
    public async Task NetzwerkFehler_IstEinFehler()
    {
        var handler = new StubHandler((_, _) => throw new HttpRequestException("Kein Netz"));
        using var client = Create(handler);

        var result = await client.GetLatestAsync(null);

        result.Status.ShouldBe(ReleaseFetchStatus.Failed);
        result.Error.ShouldNotBeNull();
    }

    [Theory]
    [InlineData("https://github.com/PatrickSemmler/GodSaveTheScreen", true)]
    [InlineData("https://github.com/PatrickSemmler/GodSaveTheScreen/", true)]
    [InlineData("https://github.com/PatrickSemmler/GodSaveTheScreen.git", true)]
    [InlineData("HTTPS://GITHUB.COM/owner/repo", true)]
    [InlineData("http://github.com/owner/repo", false)]
    [InlineData("https://gitlab.com/owner/repo", false)]
    [InlineData("https://github.com.evil.example/owner/repo", false)]
    [InlineData("https://user:pw@github.com/owner/repo", false)]
    [InlineData("https://github.com:8443/owner/repo", false)]
    [InlineData("https://github.com/owner", false)]
    [InlineData("https://github.com/owner/repo/extra", false)]
    [InlineData("https://github.com/owner/repo?x=1", false)]
    [InlineData("https://github.com/owner/re po", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("kein link", false)]
    public void Repository_NurGitHubHttps(string? url, bool valid)
    {
        GitHubReleaseClient.TryParseRepository(url, out var baseUrl, out var api).ShouldBe(valid);
        if (valid)
        {
            baseUrl.ShouldStartWith("https://github.com/");
            baseUrl.ShouldNotEndWith("/");
            api.Host.ShouldBe("api.github.com");
        }
    }

    [Fact]
    public async Task NichtKonfiguriert_MachtNieEineAnfrage()
    {
        var handler = new StubHandler(_ => StubHandler.Json(StubHandler.Release()));
        using var client = new GitHubReleaseClient("https://example.com/owner/repo", "1.0.0.0", handler);

        client.IsConfigured.ShouldBeFalse();
        client.RepositoryUrl.ShouldBeEmpty();
        (await client.GetLatestAsync(null)).Status.ShouldBe(ReleaseFetchStatus.Failed);
        handler.Calls.ShouldBe(0);
    }
}

public sealed class UpdateLinksTests
{
    private const string Repo = "https://github.com/PatrickSemmler/GodSaveTheScreen";

    [Theory]
    [InlineData("https://github.com/PatrickSemmler/GodSaveTheScreen/releases/tag/v1.19.0.0")]
    [InlineData("https://github.com/PatrickSemmler/GodSaveTheScreen/releases/latest")]
    [InlineData("https://GitHub.com/PatrickSemmler/GodSaveTheScreen/releases/tag/v2.0")]
    public void EigeneReleaseSeite_BleibtErhalten(string url)
    {
        UpdateLinks.SafeReleaseUrl(url, Repo).ShouldBe(new Uri(url).AbsoluteUri);
    }

    [Theory]
    [InlineData("https://evil.example/PatrickSemmler/GodSaveTheScreen/releases/tag/v1")]
    [InlineData("http://github.com/PatrickSemmler/GodSaveTheScreen/releases/tag/v1")]
    [InlineData("https://github.com/Other/Repo/releases/tag/v1")]
    [InlineData("https://github.com/PatrickSemmler/GodSaveTheScreen/releases/../../Other/Repo")]
    [InlineData("https://github.com/PatrickSemmler/GodSaveTheScreen/issues/1")]
    [InlineData("https://github.com/PatrickSemmler/GodSaveTheScreen/releases/")]
    [InlineData("https://user@github.com/PatrickSemmler/GodSaveTheScreen/releases/tag/v1")]
    [InlineData("https://github.com:444/PatrickSemmler/GodSaveTheScreen/releases/tag/v1")]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("javascript:alert(1)")]
    [InlineData("calc.exe")]
    [InlineData("")]
    [InlineData(null)]
    public void FremdeOderManipulierteAdresse_WirdDurchDieFesteSeiteErsetzt(string? url)
    {
        UpdateLinks.SafeReleaseUrl(url, Repo).ShouldBe(Repo + "/releases/latest");
    }

    [Fact]
    public void OhneRepository_GibtEsKeinenLink()
    {
        UpdateLinks.SafeReleaseUrl("https://github.com/a/b/releases/tag/v1", string.Empty).ShouldBeEmpty();
    }
}

public sealed class UpdateCheckLockTests
{
    private sealed class FakeReader : IPolicyValueReader
    {
        public Dictionary<(RegistryHive Hive, string SubKey), object> Values { get; } = [];

        public object? Read(RegistryHive hive, string subKey, string name) =>
            name == UpdateCheckLock.ValueName && Values.TryGetValue((hive, subKey), out var value) ? value : null;
    }

    [Fact]
    public void OhneWerte_IstNichtGesperrt()
    {
        new UpdateCheckLock(new FakeReader()).IsLocked.ShouldBeFalse();
    }

    [Theory]
    [InlineData(RegistryHive.LocalMachine, @"Software\Policies\GodSaveTheScreen")]
    [InlineData(RegistryHive.LocalMachine, @"Software\GodSaveTheScreen\Installer")]
    [InlineData(RegistryHive.CurrentUser, @"Software\Policies\GodSaveTheScreen")]
    [InlineData(RegistryHive.CurrentUser, @"Software\GodSaveTheScreen\Installer")]
    public void JederDerVierOrte_Sperrt(RegistryHive hive, string subKey)
    {
        var reader = new FakeReader();
        reader.Values[(hive, subKey)] = 1;

        new UpdateCheckLock(reader).IsLocked.ShouldBeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData("0")]
    [InlineData("ja")]
    [InlineData(null)]
    public void NurDerWertEinsSperrt(object? value)
    {
        var reader = new FakeReader();
        if (value is not null)
        {
            reader.Values[(RegistryHive.LocalMachine, @"Software\Policies\GodSaveTheScreen")] = value;
        }

        new UpdateCheckLock(reader).IsLocked.ShouldBeFalse();
    }

    [Fact]
    public void ZeichenfolgeEins_GiltAuch_UndAndereSchluesselNicht()
    {
        var reader = new FakeReader();
        reader.Values[(RegistryHive.CurrentUser, @"Software\GodSaveTheScreen\Installer")] = "1";
        new UpdateCheckLock(reader).IsLocked.ShouldBeTrue();

        var other = new FakeReader();
        other.Values[(RegistryHive.ClassesRoot, @"Software\Policies\GodSaveTheScreen")] = 1;
        other.Values[(RegistryHive.LocalMachine, @"Software\Policies\Fremd")] = 1;
        new UpdateCheckLock(other).IsLocked.ShouldBeFalse();
    }

    [Fact]
    public void DieSperreWirdBeiJederAbfrageNeuGelesen()
    {
        var reader = new FakeReader();
        var updateLock = new UpdateCheckLock(reader);
        updateLock.IsLocked.ShouldBeFalse();

        reader.Values[(RegistryHive.LocalMachine, @"Software\Policies\GodSaveTheScreen")] = 1;

        updateLock.IsLocked.ShouldBeTrue();
    }

    [Fact]
    public void EchteRegistry_LiestOhneAusnahmeEinenFehlendenSchluessel()
    {
        new RegistryPolicyValueReader().Read(RegistryHive.CurrentUser, @"Software\GodSaveTheScreen-Test-" + Guid.NewGuid().ToString("N"), UpdateCheckLock.ValueName).ShouldBeNull();
    }
}

public sealed class TrayNoticeRouterTests
{
    [Fact]
    public void KlickNachUpdateMeldung_OeffnetDieReleaseSeite_NachGespeichertDenOrdner()
    {
        var folders = new List<string>();
        var pages = new List<string>();
        var router = new TrayNoticeRouter(folders.Add, pages.Add);

        router.Remember(TrayNoticeKind.Saved, @"C:\Bilder\a.png");
        router.Click();
        folders.ShouldBe([@"C:\Bilder\a.png"]);
        pages.ShouldBeEmpty();

        router.Remember(TrayNoticeKind.Update, "https://github.com/PatrickSemmler/GodSaveTheScreen/releases/tag/v1.19.0.0");
        router.Click();
        pages.ShouldBe(["https://github.com/PatrickSemmler/GodSaveTheScreen/releases/tag/v1.19.0.0"]);
        folders.Count.ShouldBe(1, "eine Update-Meldung öffnet nie den Speicherordner");

        router.Remember(TrayNoticeKind.Saved, @"C:\Bilder\b.png");
        router.Click();
        folders.ShouldBe([@"C:\Bilder\a.png", @"C:\Bilder\b.png"]);
    }

    [Fact]
    public void OhneMeldung_TutEinKlickNichts()
    {
        var calls = 0;
        var router = new TrayNoticeRouter(_ => calls++, _ => calls++);

        router.Click();

        calls.ShouldBe(0);
    }
}

public sealed class UpdateCheckServiceTests
{
    private const string Repo = "https://github.com/PatrickSemmler/GodSaveTheScreen";
    private static readonly AppVersionNumber Own = new(1, 10, 2, 0);

    private sealed class ManualTime : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 11, 6, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeLock : IUpdateCheckLock
    {
        public bool IsLocked { get; set; }
    }

    /// <summary>Zählt die Aufrufe, statt das Netz zu benutzen.</summary>
    private sealed class FakeClient : IGitHubReleaseClient
    {
        public Queue<ReleaseFetchResult> Results { get; } = new();

        public List<string?> ETags { get; } = [];

        public bool IsConfigured { get; set; } = true;

        public string RepositoryUrl => Repo;

        public int Calls => ETags.Count;

        public Task<ReleaseFetchResult> GetLatestAsync(string? etag, CancellationToken cancellationToken = default)
        {
            ETags.Add(etag);
            return Task.FromResult(Results.Count > 0 ? Results.Dequeue() : new ReleaseFetchResult(ReleaseFetchStatus.Failed, Error: "nichts vorbereitet"));
        }
    }

    private sealed class Fixture
    {
        public FakeSettings Settings { get; } = new();

        public FakeLock Lock { get; } = new();

        public FakeClient Client { get; } = new();

        public IDialogService Dialogs { get; } = Substitute.For<IDialogService>();

        public INotificationService Notifications { get; } = Substitute.For<INotificationService>();

        public ICaptureLauncher Capture { get; } = Substitute.For<ICaptureLauncher>();

        public ISessionState Session { get; } = Substitute.For<ISessionState>();

        public ManualTime Time { get; } = new();

        public List<string> Opened { get; } = [];

        public AppVersionNumber Version { get; set; } = Own;

        public UpdateCheckService Create() =>
            new(Settings, Lock, Client, Dialogs, Notifications, NullLogger<UpdateCheckService>.Instance, Capture, Session, Time, Version, Opened.Add);

        public static ReleaseFetchResult Release(string tag, string? etag = "\"e1\"", string? url = null) =>
            new(ReleaseFetchStatus.Success, new ReleaseInfo(tag, url ?? Repo + "/releases/tag/" + tag), etag);
    }

    private static Fixture WithConsent(UpdateCheckSetting setting = UpdateCheckSetting.Enabled)
    {
        var f = new Fixture();
        f.Settings.Current = f.Settings.Current with { UpdateCheck = setting };
        return f;
    }

    [Fact]
    public async Task OhneZustimmung_GehtKeineAnfrageHinaus_DieFrageKommtGenauEinmal()
    {
        var f = new Fixture(); // NotAsked
        f.Dialogs.Confirm(Arg.Any<string>(), Arg.Any<string>()).Returns(false);
        var service = f.Create();

        await service.TickAsync();
        await service.TickAsync();
        await service.TickAsync();

        f.Client.Calls.ShouldBe(0);
        f.Dialogs.Received(1).Confirm(Strings.Update_AskTitle, Strings.Update_AskMessage);
        f.Settings.Current.UpdateCheck.ShouldBe(UpdateCheckSetting.Disabled, "Schließen oder Nein zählt als Nein, danach wird nie wieder gefragt");
    }

    [Fact]
    public async Task OffeneFrage_WeitereDurchlaeufeStellenKeineZweite()
    {
        var f = new Fixture();
        var service = f.Create();
        var asked = 0;
        f.Dialogs.Confirm(Arg.Any<string>(), Arg.Any<string>()).Returns(_ =>
        {
            asked++;
            // Die Nachrichtenschleife des Dialogs führt weitere Ticks und „Jetzt prüfen“ aus.
            if (asked == 1)
            {
                service.TickAsync().IsCompleted.ShouldBeTrue();
                service.CheckNowAsync().Result.ShouldBe(UpdateCheckOutcome.NotAllowed);
            }

            return false;
        });

        await service.TickAsync();

        asked.ShouldBe(1);
        f.Client.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task Zustimmung_PruftSofortUndMerktDieAntwort()
    {
        var f = new Fixture();
        f.Dialogs.Confirm(Arg.Any<string>(), Arg.Any<string>()).Returns(true);
        f.Client.Results.Enqueue(Fixture.Release("v1.11.0.0"));
        var service = f.Create();

        await service.TickAsync();

        f.Settings.Current.UpdateCheck.ShouldBe(UpdateCheckSetting.Enabled);
        f.Client.Calls.ShouldBe(1);
        f.Settings.Current.LatestKnownVersion.ShouldBe("1.11.0.0");
        f.Settings.Current.UpdateEtag.ShouldBe("\"e1\"");
        f.Settings.Current.LastUpdateCheckUtc.ShouldBe(f.Time.Now);
        service.Available.ShouldBe(new UpdateInfo("1.11.0.0", Repo + "/releases/tag/v1.11.0.0"));
    }

    [Fact]
    public async Task Abgelehnt_UndDeaktiviert_ErzeugenKeinenAufruf()
    {
        foreach (var setting in new[] { UpdateCheckSetting.Disabled, UpdateCheckSetting.NotAsked })
        {
            var f = WithConsent(setting);
            f.Dialogs.Confirm(Arg.Any<string>(), Arg.Any<string>()).Returns(false);
            var service = f.Create();

            await service.TickAsync();

            f.Client.Calls.ShouldBe(0, setting.ToString());
        }
    }

    [Fact]
    public async Task Sperre_ErzeugtWederFrageNochAnfrage_AuchNichtBeiJetztPruefen()
    {
        var f = new Fixture();
        f.Lock.IsLocked = true;
        f.Client.Results.Enqueue(Fixture.Release("v9.9.9.9"));
        var service = f.Create();

        await service.TickAsync();
        (await service.CheckNowAsync()).ShouldBe(UpdateCheckOutcome.Locked);
        service.SetEnabled(true);

        service.IsLocked.ShouldBeTrue();
        f.Client.Calls.ShouldBe(0);
        f.Dialogs.DidNotReceive().Confirm(Arg.Any<string>(), Arg.Any<string>());
        f.Settings.Current.UpdateCheck.ShouldBe(UpdateCheckSetting.NotAsked, "die Einstellung ist bei Sperre nicht änderbar");
    }

    [Fact]
    public async Task SperreMitZustimmung_GehtVor()
    {
        var f = WithConsent();
        f.Lock.IsLocked = true;
        var service = f.Create();

        await service.TickAsync();

        f.Client.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task NichtKonfiguriert_MachtNichts()
    {
        var f = new Fixture();
        f.Client.IsConfigured = false;
        var service = f.Create();

        await service.TickAsync();
        (await service.CheckNowAsync()).ShouldBe(UpdateCheckOutcome.Locked);

        f.Client.Calls.ShouldBe(0);
        f.Dialogs.DidNotReceive().Confirm(Arg.Any<string>(), Arg.Any<string>());
        service.IsSupported.ShouldBeFalse();
    }

    [Fact]
    public async Task HoechstensEinmalInVierundzwanzigStunden()
    {
        var f = WithConsent();
        f.Client.Results.Enqueue(Fixture.Release("v1.10.2.0"));
        f.Client.Results.Enqueue(new ReleaseFetchResult(ReleaseFetchStatus.NotModified, ETag: "\"e1\""));
        var service = f.Create();

        await service.TickAsync();
        f.Client.Calls.ShouldBe(1);

        f.Time.Now = f.Time.Now.AddHours(1);
        await service.TickAsync();
        f.Time.Now = f.Time.Now.AddHours(22);
        await service.TickAsync();
        f.Client.Calls.ShouldBe(1, "stündliche Durchläufe fragen nicht ab, solange nicht 24 h vergangen sind");

        f.Time.Now = f.Time.Now.AddHours(2);
        await service.TickAsync();
        f.Client.Calls.ShouldBe(2);
        f.Client.ETags.ShouldBe([null, "\"e1\""], "der gespeicherte ETag wird mitgeschickt");
        f.Settings.Current.LastUpdateCheckUtc.ShouldBe(f.Time.Now, "auch 304 gilt als Prüfung");
    }

    [Fact]
    public async Task NichtWaehrendEinerAufnahmeUndNichtBeiGesperrterSitzung()
    {
        var f = new Fixture();
        f.Dialogs.Confirm(Arg.Any<string>(), Arg.Any<string>()).Returns(true);
        f.Client.Results.Enqueue(Fixture.Release("v1.11.0.0"));
        var service = f.Create();

        f.Capture.IsCapturing.Returns(true);
        await service.TickAsync();
        f.Capture.IsCapturing.Returns(false);
        f.Session.IsLocked.Returns(true);
        await service.TickAsync();

        f.Client.Calls.ShouldBe(0);
        f.Dialogs.DidNotReceive().Confirm(Arg.Any<string>(), Arg.Any<string>());
        f.Settings.Current.UpdateCheck.ShouldBe(UpdateCheckSetting.NotAsked);

        f.Session.IsLocked.Returns(false);
        await service.TickAsync();
        f.Client.Calls.ShouldBe(1);
    }

    [Fact]
    public async Task JetztPruefen_OhneZustimmung_FragtErst_NeinHeisstKeineAnfrage()
    {
        var f = new Fixture();
        f.Dialogs.Confirm(Arg.Any<string>(), Arg.Any<string>()).Returns(false);
        var service = f.Create();

        (await service.CheckNowAsync()).ShouldBe(UpdateCheckOutcome.NotAllowed);

        f.Client.Calls.ShouldBe(0);
        f.Dialogs.Received(1).Confirm(Arg.Any<string>(), Arg.Any<string>());
        f.Settings.Current.UpdateCheck.ShouldBe(UpdateCheckSetting.Disabled);
    }

    [Fact]
    public async Task JetztPruefen_MitJa_SchaltetEinUndPrueft()
    {
        var f = new Fixture();
        f.Dialogs.Confirm(Arg.Any<string>(), Arg.Any<string>()).Returns(true);
        f.Client.Results.Enqueue(Fixture.Release("v1.11.0.0"));
        var service = f.Create();

        (await service.CheckNowAsync()).ShouldBe(UpdateCheckOutcome.Available);

        f.Client.Calls.ShouldBe(1);
        f.Settings.Current.UpdateCheck.ShouldBe(UpdateCheckSetting.Enabled);
    }

    [Fact]
    public async Task JetztPruefen_MitZustimmung_FragtNichtErneutUndIgnoriertDieTagesgrenze()
    {
        var f = WithConsent();
        f.Client.Results.Enqueue(Fixture.Release("v1.10.2.0"));
        f.Client.Results.Enqueue(Fixture.Release("v1.10.2.0"));
        var service = f.Create();

        (await service.CheckNowAsync()).ShouldBe(UpdateCheckOutcome.UpToDate);
        (await service.CheckNowAsync()).ShouldBe(UpdateCheckOutcome.UpToDate);

        f.Client.Calls.ShouldBe(2);
        f.Dialogs.DidNotReceive().Confirm(Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public async Task HoehereVersion_ZeigtHinweis_UndMeldetSieGenauEinmalImTray()
    {
        var f = WithConsent();
        f.Client.Results.Enqueue(Fixture.Release("v1.11.0.0"));
        f.Client.Results.Enqueue(Fixture.Release("v1.11.0.0"));
        var service = f.Create();

        (await service.CheckNowAsync()).ShouldBe(UpdateCheckOutcome.Available);
        (await service.CheckNowAsync()).ShouldBe(UpdateCheckOutcome.Available);

        f.Notifications.Received(1).ShowUpdateAvailable("1.11.0.0", Repo + "/releases/tag/v1.11.0.0");
        f.Settings.Current.NotifiedUpdateVersion.ShouldBe("1.11.0.0");
        service.Available!.Version.ShouldBe("1.11.0.0");
    }

    [Fact]
    public async Task GleicheOderAeltereVersion_KeinHinweisKeineMeldung()
    {
        foreach (var tag in new[] { "v1.10.2.0", "v1.9.0.0", "v1.10.2" })
        {
            var f = WithConsent();
            f.Client.Results.Enqueue(Fixture.Release(tag));
            var service = f.Create();

            (await service.CheckNowAsync()).ShouldBe(UpdateCheckOutcome.UpToDate, tag);

            service.Available.ShouldBeNull(tag);
            f.Notifications.DidNotReceive().ShowUpdateAvailable(Arg.Any<string>(), Arg.Any<string>());
        }
    }

    [Fact]
    public async Task EntwicklungsstandNeuerAlsRelease_KeinHinweis()
    {
        var f = WithConsent();
        f.Version = new AppVersionNumber(1, 14, 0, 2);
        f.Client.Results.Enqueue(Fixture.Release("v1.10.2.0"));
        var service = f.Create();

        (await service.CheckNowAsync()).ShouldBe(UpdateCheckOutcome.UpToDate);
        service.Available.ShouldBeNull();
    }

    [Fact]
    public async Task Ueberspringen_UnterdrueckenGenauDieseVersion_EineNeuereMeldetSichWieder()
    {
        var f = WithConsent();
        f.Client.Results.Enqueue(Fixture.Release("v1.11.0.0"));
        f.Client.Results.Enqueue(Fixture.Release("v1.11.0.0"));
        f.Client.Results.Enqueue(Fixture.Release("v1.12.0.0"));
        var service = f.Create();
        await service.CheckNowAsync();

        service.SkipAvailable();

        service.Available.ShouldBeNull();
        f.Settings.Current.SkippedUpdateVersion.ShouldBe("1.11.0.0");
        await service.CheckNowAsync();
        service.Available.ShouldBeNull("dieselbe Version bleibt übersprungen");
        f.Notifications.ReceivedWithAnyArgs(1).ShowUpdateAvailable(default!, default!);

        await service.CheckNowAsync();
        service.Available!.Version.ShouldBe("1.12.0.0");
        f.Notifications.Received(1).ShowUpdateAvailable("1.12.0.0", Repo + "/releases/tag/v1.12.0.0");
    }

    [Fact]
    public async Task KeinNetzOderFehler_ErzeugtKeineMeldungKeinenDialogKeinHaengen()
    {
        var f = WithConsent();
        f.Client.Results.Enqueue(new ReleaseFetchResult(ReleaseFetchStatus.Failed, Error: "HTTP 403"));
        var service = f.Create();

        (await service.CheckNowAsync()).ShouldBe(UpdateCheckOutcome.Failed);
        await service.TickAsync();

        f.Dialogs.ReceivedCalls().ShouldBeEmpty();
        f.Notifications.ReceivedCalls().ShouldBeEmpty();
        f.Settings.Current.LastUpdateCheckUtc.ShouldBeNull("ein Fehler gilt nicht als Prüfung");
        service.IsChecking.ShouldBeFalse();
    }

    [Fact]
    public async Task UngueltigerTag_IstEinFehler()
    {
        var f = WithConsent();
        f.Client.Results.Enqueue(Fixture.Release("nightly"));
        var service = f.Create();

        (await service.CheckNowAsync()).ShouldBe(UpdateCheckOutcome.Failed);
        service.Available.ShouldBeNull();
        f.Settings.Current.LatestKnownVersion.ShouldBeNull();
    }

    [Fact]
    public async Task FremdeSeiteInDerAntwort_WirdDurchDieFesteSeiteErsetzt()
    {
        var f = WithConsent();
        f.Client.Results.Enqueue(Fixture.Release("v1.11.0.0", url: "https://evil.example/download.exe"));
        var service = f.Create();

        await service.CheckNowAsync();
        service.OpenReleasePage();

        service.Available!.Url.ShouldBe(Repo + "/releases/latest");
        f.Opened.ShouldBe([Repo + "/releases/latest"]);
        f.Notifications.Received(1).ShowUpdateAvailable("1.11.0.0", Repo + "/releases/latest");
    }

    [Fact]
    public void BekannteVersion_WirdBeimStartOhneAbfrageAngezeigt()
    {
        var f = WithConsent();
        f.Settings.Current = f.Settings.Current with { LatestKnownVersion = "1.12.0.0", LatestReleaseUrl = Repo + "/releases/tag/v1.12.0.0" };

        var service = f.Create();

        service.Available.ShouldBe(new UpdateInfo("1.12.0.0", Repo + "/releases/tag/v1.12.0.0"));
        f.Client.Calls.ShouldBe(0);
    }

    [Fact]
    public void NachEigenemUpdateVerschwindetDerHinweisVonSelbst()
    {
        var f = WithConsent();
        f.Settings.Current = f.Settings.Current with { LatestKnownVersion = "1.12.0.0", LatestReleaseUrl = Repo + "/releases/tag/v1.12.0.0" };
        f.Create().Available.ShouldNotBeNull();

        f.Version = new AppVersionNumber(1, 12, 0, 0);
        f.Create().Available.ShouldBeNull();
        f.Version = new AppVersionNumber(1, 13, 0, 0);
        f.Create().Available.ShouldBeNull();
    }

    [Fact]
    public async Task Schalter_AendertDieEinstellung_Aenderungen_WerdenGemeldet()
    {
        var f = new Fixture();
        var service = f.Create();
        var changes = 0;
        service.Changed += (_, _) => changes++;

        service.SetEnabled(true);
        service.Setting.ShouldBe(UpdateCheckSetting.Enabled);
        service.SetEnabled(false);
        service.Setting.ShouldBe(UpdateCheckSetting.Disabled);

        changes.ShouldBe(2);
        f.Settings.SaveCount.ShouldBe(2);
        await service.TickAsync();
        f.Client.Calls.ShouldBe(0);
    }

    [Fact]
    public void OeffnenOhneHinweis_TutNichts()
    {
        var f = WithConsent();
        var service = f.Create();

        service.OpenReleasePage();
        service.SkipAvailable();

        f.Opened.ShouldBeEmpty();
        f.Settings.Current.SkippedUpdateVersion.ShouldBeNull();
    }
}

public sealed class UpdateViewModelTests
{
    private const string Repo = "https://github.com/PatrickSemmler/GodSaveTheScreen";

    private static SettingsViewModel Create(IUpdateCheckService? updates, FakeSettings? settings = null)
    {
        var hotkeys = Substitute.For<IHotkeyService>();
        hotkeys.Statuses.Returns(new Dictionary<CaptureMode, HotkeyStatus>());
        return new SettingsViewModel(
            settings ?? new FakeSettings(),
            Substitute.For<IAutostartService>(),
            hotkeys,
            Substitute.For<IThemeService>(),
            Substitute.For<IAppPaths>(),
            Substitute.For<IDialogService>(),
            Substitute.For<IHelpService>(),
            null,
            updates);
    }

    private static IUpdateCheckService Service(bool locked = false, bool supported = true, UpdateCheckSetting setting = UpdateCheckSetting.Enabled, UpdateInfo? available = null)
    {
        var service = Substitute.For<IUpdateCheckService>();
        service.IsLocked.Returns(locked);
        service.IsSupported.Returns(supported);
        service.Setting.Returns(setting);
        service.Available.Returns(available);
        return service;
    }

    [Fact]
    public void OhneDienst_GibtEsKeinenAbschnitt()
    {
        var vm = Create(null);

        vm.ShowUpdates.ShouldBeFalse();
        vm.CanChangeUpdates.ShouldBeFalse();
        vm.HasUpdateAvailable.ShouldBeFalse();
        vm.UpdateStatusText.ShouldBeEmpty();
    }

    [Fact]
    public void Gesperrt_SindSchalterUndJetztPruefenAus_MitHinweis()
    {
        var service = Service(locked: true);
        var vm = Create(service);

        vm.IsUpdateLocked.ShouldBeTrue();
        vm.CanChangeUpdates.ShouldBeFalse();
        vm.UpdateStatusText.ShouldBe(Strings.Update_StatusLocked);
        vm.CheckUpdateNowCommand.CanExecute(null).ShouldBeFalse();

        vm.UpdateAutoEnabled = true;
        service.DidNotReceive().SetEnabled(Arg.Any<bool>());
    }

    [Fact]
    public void Schalter_GibtDieEntscheidungAnDenDienstWeiter()
    {
        var service = Service(setting: UpdateCheckSetting.Disabled);
        var vm = Create(service);

        vm.UpdateAutoEnabled.ShouldBeFalse();
        vm.UpdateAutoEnabled = true;

        service.Received(1).SetEnabled(true);
    }

    [Fact]
    public void Hinweis_ZeigtVersionUndErlaubtDownloadUndUeberspringen()
    {
        var service = Service(available: new UpdateInfo("1.19.0.0", Repo + "/releases/tag/v1.19.0.0"));
        var vm = Create(service);

        vm.HasUpdateAvailable.ShouldBeTrue();
        vm.UpdateStatusText.ShouldBe(string.Format(System.Globalization.CultureInfo.CurrentUICulture, Strings.Update_StatusAvailable, "1.19.0.0"));

        vm.OpenUpdateCommand.Execute(null);
        vm.SkipUpdateCommand.Execute(null);
        service.Received(1).OpenReleasePage();
        service.Received(1).SkipAvailable();
    }

    [Fact]
    public async Task JetztPruefen_ZeigtFehlschlagUndAktualisiertDenText()
    {
        var service = Service();
        service.CheckNowAsync(Arg.Any<CancellationToken>()).Returns(UpdateCheckOutcome.Failed);
        var vm = Create(service);

        vm.UpdateStatusText.ShouldBe(Strings.Update_StatusNotChecked);
        await vm.CheckUpdateNowCommand.ExecuteAsync(null);

        vm.UpdateStatusText.ShouldBe(Strings.Update_StatusFailed);
    }

    [Fact]
    public void NichtUnterstuetzt_WirdAngezeigt()
    {
        var vm = Create(Service(supported: false));

        vm.CanChangeUpdates.ShouldBeFalse();
        vm.UpdateStatusText.ShouldBe(Strings.Update_StatusUnavailable);
    }

    [Fact]
    public void AenderungenDesDienstes_WerdenInDerOberflaecheSichtbar()
    {
        var service = Service();
        var vm = Create(service);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        service.Changed += Raise.Event<EventHandler>(service, EventArgs.Empty);

        changed.ShouldContain(nameof(SettingsViewModel.UpdateStatusText));
        changed.ShouldContain(nameof(SettingsViewModel.HasUpdateAvailable));
    }

    [Fact]
    public void Texte_Sind_Uebersetzt()
    {
        foreach (var text in new[]
        {
            Strings.Update_AskTitle, Strings.Update_AskMessage, Strings.Update_TrayTitle, Strings.Update_TrayMessage, Strings.Update_BannerFormat,
            Strings.Update_Download, Strings.Update_Skip, Strings.Update_Section, Strings.Update_Auto, Strings.Update_CheckNow, Strings.Update_Checking,
            Strings.Update_StatusUpToDate, Strings.Update_StatusAvailable, Strings.Update_StatusNotChecked, Strings.Update_StatusFailed,
            Strings.Update_StatusLocked, Strings.Update_StatusUnavailable, Strings.Update_StatusSkipped, Strings.Update_LastChecked,
        })
        {
            text.ShouldNotBeNullOrWhiteSpace();
            text.ShouldNotStartWith("Update_");
        }

        Strings.Update_AskMessage.ShouldContain("IP");
        Strings.Update_AskMessage.ShouldContain("api.github.com");
    }
}
