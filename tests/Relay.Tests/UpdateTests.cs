using System.Net;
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
