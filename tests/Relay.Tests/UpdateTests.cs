using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Relay;

namespace RelayTests;

[TestClass]
public sealed class UpdateTests
{
    const long Now = 1798160000;
    static readonly Version installed = new(0, 3, 9);

    [TestMethod]
    public void ExactPackageNamesFollowTheReleaseMatrixAndCpuEdition()
    {
        static void Check(PackageKind kind, Architecture cpu, bool compat, string expected) =>
            Assert.AreEqual(expected, new PackageTarget(kind, cpu, compat).Name(new(1, 2, 3)));
        Check(PackageKind.Setup, Architecture.Arm64, true, "AudioRelaySharp-1.2.3-win-arm64-compatible-setup.exe");
        Check(PackageKind.Portable, Architecture.X64, false, "AudioRelaySharp-1.2.3-win-x64.zip");
        Check(PackageKind.AppImage, Architecture.Arm64, true, "AudioRelaySharp-1.2.3-linux-arm64-compatible.AppImage");
        Check(PackageKind.Deb, Architecture.X64, false, "AudioRelaySharp-1.2.3-linux-x64.deb");
        Check(PackageKind.Archive, Architecture.Arm64, false, "AudioRelaySharp-1.2.3-linux-arm64.tar.gz");
        Check(PackageKind.Arch, Architecture.Arm64, true, "audiorelaysharp-compatible-bin-1.2.3-1-aarch64.pkg.tar.zst");
        Check(PackageKind.Mac, Architecture.Arm64, false, "AudioRelaySharp-1.2.3-osx-universal.dmg");
        Check(PackageKind.Android, Architecture.Arm, false, "AudioRelaySharp-1.2.3-android-arm32.apk");
        Check(PackageKind.Android, Architecture.Arm64, false, "AudioRelaySharp-1.2.3-android.apk");
        Check(PackageKind.Android, Architecture.X64, false, "AudioRelaySharp-1.2.3-android-x86_64.apk");
        Assert.IsNull(new PackageTarget(PackageKind.Android, Architecture.X86, false).Name(installed));
        Check(PackageKind.Web, Architecture.Wasm, false, "AudioRelaySharp-1.2.3-web.zip");
        Assert.IsNull(new PackageTarget(PackageKind.Deb, Architecture.Arm, false).Name(installed));
        Assert.IsNull(new PackageTarget(PackageKind.Unknown, Architecture.X64, false).Name(installed));
    }

    [TestMethod]
    public void AndroidUpdatesOnlyOfferTheMatchingAbi()
    {
        var arm = new PackageTarget(PackageKind.Android, Architecture.Arm, false);
        var arm64 = arm with { Cpu = Architecture.Arm64 };
        var x64 = arm with { Cpu = Architecture.X64 };
        var all = """
            {"tag_name":"v0.6.2","draft":false,"prerelease":false,"assets":[
              {"name":"AudioRelaySharp-0.6.2-android.apk","state":"uploaded"},
              {"name":"AudioRelaySharp-0.6.2-android-x86_64.apk","state":"uploaded"},
              {"name":"AudioRelaySharp-0.6.2-android-arm32.apk","state":"uploaded"}]}
            """u8.ToArray();
        Assert.AreEqual("AudioRelaySharp-0.6.2-android-arm32.apk", ReleaseUpdates.Parse(all, arm).Asset);
        Assert.AreEqual("AudioRelaySharp-0.6.2-android.apk", ReleaseUpdates.Parse(all, arm64).Asset);
        Assert.AreEqual("AudioRelaySharp-0.6.2-android-x86_64.apk", ReleaseUpdates.Parse(all, x64).Asset);

        var mainOnly = """
            {"tag_name":"v0.6.2","draft":false,"prerelease":false,"assets":[
              {"name":"AudioRelaySharp-0.6.2-android.apk","state":"uploaded"}]}
            """u8.ToArray();
        Assert.IsNull(ReleaseUpdates.Parse(mainOnly, arm).Asset);
        Assert.IsNull(ReleaseUpdates.Parse(mainOnly, x64).Asset);
    }

    [TestMethod]
    public void DisplaysLocalizedHighlightsAndMatchesOnlyUploadedAssets()
    {
        var package = new PackageTarget(PackageKind.Setup, Architecture.Arm64, true);
        var result = ReleaseUpdates.Parse("""
            {"draft":false,"prerelease":false,"tag_name":"v0.6.0",
            "body":"## Changes\n- **Voice** with [tutorial](https://example.invalid/evil)\n- `CLI`\n- **降噪**与[指南](https://example.invalid/)\n### Downloads\n- Table",
            "assets":[null,{"name":"AudioRelaySharp-0.6.0-win-arm64-setup.exe","state":"uploaded"},
            {"name":"AudioRelaySharp-0.6.0-win-arm64-compatible-setup.exe","state":"uploaded","browser_download_url":"https://example.invalid/"}]}
            """u8.ToArray(), package);
        Assert.AreEqual("Voice with tutorial\nCLI", result.NotesEnglish);
        Assert.AreEqual("降噪与指南", result.Notes);
        Assert.AreEqual("AudioRelaySharp-0.6.0-win-arm64-compatible-setup.exe", result.Asset);
        var settings = new UpdateSettings().Record(result, Now);
        Assert.AreEqual(result.NotesEnglish, settings.NotesEnglish);
        Assert.AreEqual(result.Notes, settings.Notes);
        Assert.AreEqual(result.Asset, settings.Asset);
        var missing = ReleaseUpdates.Parse("""
            {"draft":false,"prerelease":false,"tag_name":"v0.6.0",
            "assets":[{"name":"AudioRelaySharp-0.6.0-win-arm64-compatible-setup.exe","state":"new"}]}
            """u8.ToArray(), package);
        Assert.IsNull(missing.Asset);
        Assert.IsNull(ReleaseUpdates.Package("0.6.0", "https://example.invalid/evil"));
        Assert.IsNull(ReleaseUpdates.Package("0.6.0", "../evil"));
        var local = PackageTarget.Current().Name(new(0, 6, 0));
        Assert.IsNotNull(local);
        Assert.AreEqual("https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.6.0/" + local,
            ReleaseUpdates.Package("0.6.0", local)?.AbsoluteUri);
        Assert.IsNull(ReleaseUpdates.Package("0.6.1", local));
    }

    [TestMethod]
    public void LongReleaseTextNeverOverflowsTheSavedSummary()
    {
        var (zh, en) = ReleaseUpdates.Highlights(string.Concat(Enumerable.Repeat("- \u202E" + new string('z', 300) + "\n", 18)));
        Assert.IsNull(zh);
        Assert.AreEqual(6 * 240 + 5, en?.Length);
        Assert.IsFalse(en!.Contains('\u202e'));
    }

    [TestMethod]
    public void OnlyANewerStableVersionIsAnnounced()
    {
        var current = new UpdateSettings();
        var latest = current.Record(new(new(0, 3, 10)), Now);
        Assert.IsTrue(latest.ShouldNotify(installed));
        Assert.IsFalse(latest.HasUpdate(new(0, 3, 10)));
        Assert.IsFalse(latest.HasUpdate(new(0, 4, 0)));
        var skipped = latest with { Dismissed = latest.Latest };
        Assert.IsFalse(skipped.ShouldNotify(installed));
        Assert.IsTrue(skipped.HasUpdate(installed), "Settings must still offer the release");
        Assert.IsTrue(skipped.Record(new(new(1, 0, 0)), Now + 1).ShouldNotify(installed));
    }

    [TestMethod]
    public void DailyChecksRespectOptOutAndRecoverFromClockChanges()
    {
        var defaults = new Config().Updates;
        Assert.IsTrue(defaults.Due(Now));
        var checkedOnce = defaults.Record(new(installed), Now);
        Assert.IsFalse(checkedOnce.Due(Now + 86399));
        Assert.IsTrue(checkedOnce.Due(Now + 86400));
        Assert.IsTrue(checkedOnce.Due(Now - 60));
        Assert.IsFalse((checkedOnce with { Disabled = true }).Due(Now + 86401));
    }

    [TestMethod]
    public void FailureDoesNotDiscardAnAvailableReleaseOrCauseAStartUpRetryLoop()
    {
        var last = new UpdateSettings().Record(new(new(0, 4, 0)), Now);
        var failed = last.Record(new(null, UpdateError.Offline), Now + 86400);
        Assert.IsTrue(failed.HasUpdate(installed));
        Assert.AreEqual(Now, failed.LastSuccess);
        Assert.IsFalse(failed.Due(Now + 86400 + 3599));
        Assert.IsTrue(failed.Due(Now + 86400 + 3600));
    }

    [TestMethod]
    [DataRow("0.3")]
    [DataRow("0.03.2")]
    [DataRow("0.3.2.0")]
    [DataRow("0.3.2-beta")]
    [DataRow("0.3.2+nightly")]
    [DataRow(" 0.3.2")]
    [DataRow("99999999999.0.1")]
    [DataRow("3.0.0/path")]
    public void MalformedSavedVersionsCannotTriggerNotifications(string input)
    {
        Assert.IsFalse(new UpdateSettings(Latest: input).HasUpdate(new(0, 1, 0)));
    }

    [TestMethod]
    [DataRow("null")]
    [DataRow("{")]
    [DataRow("{\"tag_name\":\"v1.0.0\"}")]
    [DataRow("{\"tag_name\":\"v1.0.0\",\"draft\":true,\"prerelease\":false}")]
    [DataRow("{\"tag_name\":\"v1.0.0\",\"draft\":false,\"prerelease\":true}")]
    [DataRow("{\"tag_name\":\"v1.0.0-rc\",\"draft\":false,\"prerelease\":false}")]
    [DataRow("{\"tag_name\":10,\"draft\":false,\"prerelease\":false}")]
    public void RejectsDraftsPreviewsAndMalformedResponses(string json)
    {
        var result = ReleaseUpdates.Parse(Encoding.UTF8.GetBytes(json));
        Assert.AreEqual(UpdateError.InvalidRelease, result.Error);
        Assert.IsNull(result.Version);
    }

    [TestMethod]
    public async Task FetchesOnlyThePublicFeedAndIgnoresRemoteLinks()
    {
        var handler = new Response(request =>
        {
            Assert.AreEqual(HttpMethod.Get, request.Method);
            Assert.AreEqual("https://api.github.com/repos/mysteriousmy/AudioRelaySharp/releases/latest",
                request.RequestUri!.AbsoluteUri);
            Assert.AreEqual("AudioRelaySharp", request.Headers.UserAgent.ToString());
            Assert.IsNull(request.Headers.Authorization);
            Assert.IsNull(request.Content);
            return new(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                    {"tag_name":"v1.10.3","draft":false,"prerelease":false,"html_url":"https://example.invalid/"}
                    """)
            };
        });
        var result = await ReleaseUpdates.CheckAsync(handler, CancellationToken.None);
        Assert.AreEqual(new Version(1, 10, 3), result.Version);
        Assert.AreEqual(UpdateError.None, result.Error);
        Assert.AreEqual("https://github.com/mysteriousmy/AudioRelaySharp/releases/latest",
            ReleaseUpdates.Downloads.AbsoluteUri);
        Assert.AreEqual(3, ReleaseUpdates.Installed.ToString().Split('.').Length);
    }

    [TestMethod]
    public async Task NetworkErrorsAndRateLimitsAreNotReportedAsUpToDate()
    {
        static async Task Expect(UpdateError error, Func<HttpRequestMessage, HttpResponseMessage> respond)
        {
            var result = await ReleaseUpdates.CheckAsync(new Response(respond), CancellationToken.None);
            Assert.IsNull(result.Version);
            Assert.AreEqual(error, result.Error);
        }
        await Expect(UpdateError.RateLimit, _ => new(HttpStatusCode.TooManyRequests));
        await Expect(UpdateError.RateLimit, _ => new(HttpStatusCode.Forbidden));
        await Expect(UpdateError.Offline, _ => new(HttpStatusCode.Redirect));
        await Expect(UpdateError.Offline, _ => new(HttpStatusCode.ServiceUnavailable));
        await Expect(UpdateError.Offline, _ => throw new HttpRequestException());
        await Expect(UpdateError.Offline, _ => new(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[524289]) });
        await Expect(UpdateError.Timeout, _ => throw new TaskCanceledException());

        // Opting out or closing the window must not be recorded as a timeout.
        var canceled = new CancellationToken(canceled: true);
        await Assert.ThrowsAsync<OperationCanceledException>(() => ReleaseUpdates.CheckAsync(
            new Response(_ => throw new AssertFailedException("Unexpected request")), canceled));
    }

    [TestMethod]
    public void PreferencesSurviveAnUpgradeAndManualCheckWithAutomaticChecksOff()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            File.WriteAllText(Path.Combine(root.FullName, "settings.json"), """{"Name":"Living room","Theme":"rose"}""");
            var profile = new Profile(root.FullName);
            using var oldCertificate = profile.Certificate;
            Assert.IsTrue(profile.Read.Updates.Due(Now));
            var manual = new UpdateSettings(Disabled: true).Record(new(new(0, 3, 10)), Now);
            profile.Update(c => c with { Updates = manual });
            var reopened = new Profile(root.FullName);
            using var certificate = reopened.Certificate;
            Assert.AreEqual(profile.Id, reopened.Id);
            Assert.AreEqual("Living room", reopened.Read.Name);
            Assert.AreEqual("rose", reopened.Read.Theme);
            Assert.AreEqual(manual, reopened.Read.Updates);
            Assert.IsFalse(reopened.Read.Updates.Due(Now + 86401));
        }
        finally { root.Delete(true); }
    }

    sealed class Response(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return Task.FromResult(respond(request));
        }
    }
}
