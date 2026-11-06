using System.Text.Json;
using GodSaveTheScreen.Core.Settings;
using GodSaveTheScreen.Core.Updates;

namespace GodSaveTheScreen.Core.Tests;

public sealed class AppVersionNumberTests
{
    [Theory]
    [InlineData("v1.10.2.0", 1, 10, 2, 0)]
    [InlineData("V1.10.2.0", 1, 10, 2, 0)]
    [InlineData("1.10.2.0", 1, 10, 2, 0)]
    [InlineData("1.10.2", 1, 10, 2, 0)]
    [InlineData("v2.0.0", 2, 0, 0, 0)]
    [InlineData("  v1.14.0.2  ", 1, 14, 0, 2)]
    [InlineData("0.0.0.1", 0, 0, 0, 1)]
    [InlineData("1000000.0.0.0", 1000000, 0, 0, 0)]
    public void Gueltige_Versionen_WerdenGelesen(string text, int major, int minor, int patch, int fix)
    {
        AppVersionNumber.TryParse(text).ShouldBe(new AppVersionNumber(major, minor, patch, fix));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("v")]
    [InlineData("1")]
    [InlineData("1.2")]
    [InlineData("v1.2")]
    [InlineData("1.2.3.4.5")]
    [InlineData("1.2.3-beta")]
    [InlineData("v1.2.3.4-rc1")]
    [InlineData("1.2.3+abc")]
    [InlineData("a.b.c")]
    [InlineData("1..3")]
    [InlineData("1.2.3.")]
    [InlineData(".1.2.3")]
    [InlineData("-1.2.3")]
    [InlineData("1.-2.3")]
    [InlineData("+1.2.3")]
    [InlineData("1.2.3 4")]
    [InlineData("1.2.99999999")]
    [InlineData("1000001.0.0")]
    [InlineData("latest")]
    [InlineData("vv1.2.3")]
    public void Muell_Suffixe_UndZuvielesIstUngueltig(string? text)
    {
        AppVersionNumber.TryParse(text).ShouldBeNull();
    }

    [Fact]
    public void Vergleich_AnJederStelle()
    {
        var baseVersion = new AppVersionNumber(1, 10, 2, 0);

        (baseVersion < new AppVersionNumber(2, 0, 0, 0)).ShouldBeTrue();
        (baseVersion < new AppVersionNumber(1, 11, 0, 0)).ShouldBeTrue();
        (baseVersion < new AppVersionNumber(1, 10, 3, 0)).ShouldBeTrue();
        (baseVersion < new AppVersionNumber(1, 10, 2, 1)).ShouldBeTrue();
        (baseVersion > new AppVersionNumber(1, 10, 1, 9)).ShouldBeTrue();
        (baseVersion > new AppVersionNumber(1, 9, 99, 99)).ShouldBeTrue();
        (baseVersion > new AppVersionNumber(0, 99, 99, 99)).ShouldBeTrue();
        (baseVersion >= new AppVersionNumber(1, 10, 2, 0)).ShouldBeTrue();
        (baseVersion <= new AppVersionNumber(1, 10, 2, 0)).ShouldBeTrue();
        baseVersion.CompareTo(new AppVersionNumber(1, 10, 2, 0)).ShouldBe(0);
        // Zahlen, keine Texte: 1.9 liegt vor 1.10.
        (AppVersionNumber.TryParse("1.9.0")! < AppVersionNumber.TryParse("1.10.0")!).ShouldBeTrue();
    }

    [Fact]
    public void DerEntwicklungsstandIstNeuerAlsDasLetzteRelease()
    {
        (AppVersionNumber.TryParse("1.14.0.2")! > AppVersionNumber.TryParse("v1.10.2.0")!).ShouldBeTrue();
    }

    [Fact]
    public void ToString_IstImmerVierstellig_FromVersionErgaenztFehlendes()
    {
        new AppVersionNumber(1, 10, 2, 0).ToString().ShouldBe("1.10.2.0");
        AppVersionNumber.TryParse("v2.1.5")!.Value.ToString().ShouldBe("2.1.5.0");
        AppVersionNumber.FromVersion(new Version(1, 18, 0, 0)).ShouldBe(new AppVersionNumber(1, 18, 0, 0));
        AppVersionNumber.FromVersion(new Version(3, 4)).ShouldBe(new AppVersionNumber(3, 4, 0, 0));
    }
}

public sealed class UpdatePolicyTests
{
    private static readonly AppVersionNumber Own = new(1, 10, 2, 0);
    private static readonly DateTimeOffset Now = new(2026, 11, 6, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(UpdateCheckSetting.NotAsked, false, true)]
    [InlineData(UpdateCheckSetting.NotAsked, true, false)]
    [InlineData(UpdateCheckSetting.Enabled, false, false)]
    [InlineData(UpdateCheckSetting.Disabled, false, false)]
    [InlineData(UpdateCheckSetting.Enabled, true, false)]
    [InlineData(UpdateCheckSetting.Disabled, true, false)]
    public void Frage_NurEinmalUndNieBeiSperre(UpdateCheckSetting setting, bool locked, bool expected)
    {
        UpdatePolicy.ShouldAsk(setting, locked).ShouldBe(expected);
    }

    [Theory]
    [InlineData(UpdateCheckSetting.NotAsked, false, 100, false)]
    [InlineData(UpdateCheckSetting.Disabled, false, 100, false)]
    [InlineData(UpdateCheckSetting.Enabled, true, 100, false)]
    [InlineData(UpdateCheckSetting.Enabled, false, 100, true)]
    [InlineData(UpdateCheckSetting.Enabled, false, 24, true)]
    [InlineData(UpdateCheckSetting.Enabled, false, 23, false)]
    [InlineData(UpdateCheckSetting.Enabled, false, 1, false)]
    [InlineData(UpdateCheckSetting.Enabled, false, 0, false)]
    public void Pruefung_JedeKombinationAusEinstellungSperreUndZeit(UpdateCheckSetting setting, bool locked, int hoursAgo, bool expected)
    {
        UpdatePolicy.ShouldCheck(Now, Now.AddHours(-hoursAgo), setting, locked).ShouldBe(expected);
    }

    [Fact]
    public void Pruefung_NochNieGeprueft_UndUhrZurueckgestellt_IstFaellig()
    {
        UpdatePolicy.ShouldCheck(Now, null, UpdateCheckSetting.Enabled, false).ShouldBeTrue();
        UpdatePolicy.ShouldCheck(Now, Now.AddDays(3), UpdateCheckSetting.Enabled, false).ShouldBeTrue();
        UpdatePolicy.ShouldCheck(Now, null, UpdateCheckSetting.Enabled, true).ShouldBeFalse();
    }

    [Fact]
    public void Hinweis_NurBeiHoeherenGueltigenVersionen()
    {
        UpdatePolicy.IsNewer("v1.10.3.0", Own).ShouldBeTrue();
        UpdatePolicy.IsNewer("1.11.0", Own).ShouldBeTrue();
        UpdatePolicy.IsNewer("v2.0.0.0", Own).ShouldBeTrue();
        UpdatePolicy.IsNewer("v1.10.2.0", Own).ShouldBeFalse("gleiche Version");
        UpdatePolicy.IsNewer("v1.10.1.9", Own).ShouldBeFalse("ältere Version");
        UpdatePolicy.IsNewer("v1.10.3.0-beta", Own).ShouldBeFalse("Vorabversion/Suffix ist ungültig");
        UpdatePolicy.IsNewer("nightly", Own).ShouldBeFalse();
        UpdatePolicy.IsNewer(null, Own).ShouldBeFalse();
        UpdatePolicy.IsNewer("v1.10.2.0", new AppVersionNumber(1, 14, 0, 2)).ShouldBeFalse("Entwicklungsstände lösen keinen Hinweis aus");
    }

    [Fact]
    public void Ueberspringen_GiltNurFuerDieseVersion()
    {
        UpdatePolicy.IsAvailable("v1.11.0.0", Own, "1.11.0.0").ShouldBeFalse();
        UpdatePolicy.IsAvailable("v1.11.0.0", Own, "v1.11.0").ShouldBeFalse("gleiche Version in anderer Schreibweise");
        UpdatePolicy.IsAvailable("v1.12.0.0", Own, "1.11.0.0").ShouldBeTrue("eine neuere Version meldet sich wieder");
        UpdatePolicy.IsAvailable("v1.11.0.0", Own, null).ShouldBeTrue();
        UpdatePolicy.IsAvailable("v1.11.0.0", Own, "Unsinn").ShouldBeTrue();
        UpdatePolicy.IsAvailable("v1.10.2.0", Own, null).ShouldBeFalse();
    }

    [Fact]
    public void Meldung_EinmalJeVersion()
    {
        UpdatePolicy.ShouldNotify("v1.11.0.0", Own, null, null).ShouldBeTrue();
        UpdatePolicy.ShouldNotify("v1.11.0.0", Own, null, "1.11.0.0").ShouldBeFalse("schon gemeldet");
        UpdatePolicy.ShouldNotify("v1.12.0.0", Own, null, "1.11.0.0").ShouldBeTrue("neuere Version");
        UpdatePolicy.ShouldNotify("v1.11.0.0", Own, "1.11.0.0", null).ShouldBeFalse("übersprungen");
        UpdatePolicy.ShouldNotify("v1.10.2.0", Own, null, null).ShouldBeFalse("keine neuere Version");
        UpdatePolicy.ShouldNotify(null, Own, null, null).ShouldBeFalse();
    }
}

public sealed class UpdateSettingsTests
{
    [Fact]
    public void Standard_IstNichtGefragtOhneErgebnisse()
    {
        var settings = new AppSettings();

        settings.UpdateCheck.ShouldBe(UpdateCheckSetting.NotAsked);
        settings.LastUpdateCheckUtc.ShouldBeNull();
        settings.UpdateEtag.ShouldBeNull();
        settings.LatestKnownVersion.ShouldBeNull();
        settings.LatestReleaseUrl.ShouldBeNull();
        settings.SkippedUpdateVersion.ShouldBeNull();
        settings.NotifiedUpdateVersion.ShouldBeNull();
    }

    [Fact]
    public void AlteDatei_OhneFelder_BleibtNichtGefragt()
    {
        var settings = JsonSerializer.Deserialize<AppSettings>("{\"Language\":\"de\"}")!.Normalized();

        settings.UpdateCheck.ShouldBe(UpdateCheckSetting.NotAsked);
    }

    [Fact]
    public void UnbekannterWert_WirdZuNichtGefragt()
    {
        var settings = (new AppSettings() with { UpdateCheck = (UpdateCheckSetting)99 }).Normalized();

        settings.UpdateCheck.ShouldBe(UpdateCheckSetting.NotAsked);
    }

    [Fact]
    public void Roundtrip_BehaeltAlleFelder()
    {
        var options = new JsonSerializerOptions { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };
        var settings = new AppSettings
        {
            UpdateCheck = UpdateCheckSetting.Enabled,
            LastUpdateCheckUtc = new DateTimeOffset(2026, 11, 6, 8, 30, 0, TimeSpan.Zero),
            UpdateEtag = "W/\"abc123\"",
            LatestKnownVersion = "1.19.0.0",
            LatestReleaseUrl = "https://github.com/PatrickSemmler/GodSaveTheScreen/releases/tag/v1.19.0.0",
            SkippedUpdateVersion = "1.18.5.0",
            NotifiedUpdateVersion = "1.19.0.0",
        };

        var back = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings, options), options)!.Normalized();

        back.ShouldBe(settings);
    }
}
