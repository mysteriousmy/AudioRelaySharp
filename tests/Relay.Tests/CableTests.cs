using System.ComponentModel;
using System.IO.Compression;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Relay;

namespace RelayTests;

[TestClass]
public sealed class CableTests
{
    static readonly Device input = new("out:stereo", "CABLE Input (VB-Audio Virtual Cable)", false);
    static readonly Device output = new("in:rec", "CABLE Output (VB-Audio Virtual Cable)", true);
    static readonly Device cable = new("out:16", "CABLE In 16 Ch (VB-Audio Virtual Cable)", false);
    DirectoryInfo root = null!;
    Profile profile = null!;

    [TestInitialize]
    public void Setup()
    {
        root = Directory.CreateTempSubdirectory();
        profile = new Profile(root.FullName);
        profile.Update(c => c with { HostSink = "out:previous", ClientSink = "out:speakers", HostSource = "mic",
            Routes = new() { [new string('a', 64)] = new("mic", "out:custom", EncodingMode.Opus96, 30) } });
    }

    [TestCleanup]
    public void Cleanup()
    {
        profile.Certificate.Dispose();
        root.Delete(true);
    }

    [TestMethod]
    [DataRow("CABLE In 16 Ch (VB-Audio Virtual Cable)")]
    [DataRow("CABLE In 16ch")]
    [DataRow("2- CABLE IN 16CH")]
    [DataRow("cable in 16 ch (2- VB-Audio Virtual Cable)")]
    public void FindsOnlyTheSixteenChannelRenderEndpoint(string name)
    {
        Device[] others = [input, output, cable with { Id = "loop:16", Capture = true },
            cable with { Id = "in:16" }, cable with { Name = "CABLE-A In 16 Ch" },
            cable with { Name = "CABLE In 16 Ch (Another adapter)" },
            cable with { Name = "CABLE In 16 Ch Monitor" }];
        Assert.IsNull(CableRoute.Find16(others));
        var endpoint = cable with { Name = name };
        Assert.AreSame(endpoint, CableRoute.Find16([..others, endpoint]));
    }

    [TestMethod]
    public async Task RefreshesPastTransientDevicesAndPersistsOnlyTheHostSink()
    {
        var before = profile.Read;
        var steps = new List<CableStep>();
        int scans = 0, runs = 0;
        IReadOnlyList<Device> Devices() => ++scans switch
        {
            1 => [],
            2 => throw new IOException("Device list changed"),
            3 => [input, output],
            _ => [input, output, cable]
        };
        var setup = new CableInstaller(profile, Devices, progress =>
        {
            runs++;
            progress(CableStep.Installing);
            return Task.FromResult(0);
        }, () => false, true, true);

        var result = await setup.InstallAsync(steps.Add);

        Assert.AreEqual(CableStatus.Ready, result.Status);
        Assert.AreEqual(1, runs);
        Assert.AreEqual(4, scans);
        CollectionAssert.AreEqual(new[] { CableStep.Checking, CableStep.Installing, CableStep.Waiting }, steps);
        Assert.AreEqual(before with { HostSink = cable.Id }, profile.Read);
        var reloaded = new Profile(root.FullName);
        using var certificate = reloaded.Certificate;
        Assert.AreEqual(cable.Id, reloaded.Read.Defaults(true).Sink);
        Assert.AreEqual("out:speakers", reloaded.Read.Defaults(false).Sink);
        Assert.AreEqual("out:custom", reloaded.Read.Preferred(new string('a', 64), true).Sink);
        Assert.IsFalse(reloaded.Read.PendingCable16);
    }

    [TestMethod]
    public async Task PreinstalledDriverIsNeverRunAgainOrReplacedByOrdinaryInput()
    {
        Device[] devices = [input, output];
        var setup = new CableInstaller(profile, () => devices, _ => throw new AssertFailedException("Unexpected UAC"),
            () => true, true, true);
        Assert.AreEqual(CableStatus.No16Channels, (await setup.InstallAsync(_ => { })).Status);
        devices = [];
        Assert.AreEqual(CableStatus.No16Channels, (await setup.InstallAsync(_ => { })).Status);
        Assert.AreEqual("out:previous", profile.Read.HostSink);
        devices = [input, cable];
        Assert.AreEqual(CableStatus.Ready, (await setup.InstallAsync(_ => { })).Status);
        Assert.AreEqual(cable.Id, profile.Read.HostSink);
    }

    [TestMethod]
    public async Task LegacyPackWithOnlyOrdinaryInputLeavesRouteUntouched()
    {
        bool installed = false;
        var setup = new CableInstaller(profile, () => installed ? [input, output] : [], _ =>
        {
            installed = true;
            return Task.FromResult(0);
        }, () => false, true, false);
        Assert.AreEqual(CableStatus.No16Channels, (await setup.InstallAsync(_ => { })).Status);
        Assert.AreEqual("out:previous", profile.Read.HostSink);
        Assert.IsFalse(profile.Read.PendingCable16);
    }

    [TestMethod]
    public async Task RebootRequestIsAppliedOnlyOnceAndOnlyToTheRightEndpoint()
    {
        var setup = new CableInstaller(profile, () => [], _ => Task.FromResult(3010), () => false, true, true);
        Assert.AreEqual(CableStatus.Pending, (await setup.InstallAsync(_ => { })).Status);
        var reloaded = new Profile(root.FullName);
        using var certificate = reloaded.Certificate;
        CableRoute.ApplyPending(reloaded, [input, output]);
        Assert.AreEqual("out:previous", reloaded.Read.HostSink);
        Assert.IsTrue(reloaded.Read.PendingCable16);
        CableRoute.ApplyPending(reloaded, [input, cable, output]);
        Assert.AreEqual(cable.Id, reloaded.Read.HostSink);
        Assert.IsFalse(reloaded.Read.PendingCable16);
        reloaded.Update(c => c with { HostSink = "off" });
        CableRoute.ApplyPending(reloaded, [cable]);
        Assert.AreEqual("off", reloaded.Read.HostSink);
    }

    [TestMethod]
    public async Task NoSecondInstallerOrOverrideWhileWaitingForPermission()
    {
        var exit = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var setup = new CableInstaller(profile, () => exit.Task.IsCompleted ? [cable] : [],
            _ => exit.Task, () => false, true, true);
        var first = setup.InstallAsync(_ => { });
        Assert.AreEqual(CableStatus.Busy, (await setup.InstallAsync(_ => { })).Status);
        profile.Update(c => c with { HostSink = "off" });
        exit.SetResult(0);
        Assert.AreEqual(CableStatus.RouteChanged, (await first).Status);
        Assert.AreEqual("off", profile.Read.HostSink);
    }

    [TestMethod]
    public async Task CancellationAndFailuresDoNotArmADeferredSwitch()
    {
        var initial = profile.Read;
        foreach (var (action, expected) in new (Func<Task<int>>, CableStatus)[]
        {
            (() => throw new Win32Exception(1223), CableStatus.Cancelled),
            (() => Task.FromResult(1223), CableStatus.Cancelled),
            (() => Task.FromResult(-106), CableStatus.Failed),
            (() => throw new InvalidDataException(), CableStatus.InvalidPackage),
            (() => throw new HttpRequestException(), CableStatus.DownloadFailed)
        })
        {
            var setup = new CableInstaller(profile, () => [], _ => action(), () => false, false, true);
            Assert.AreEqual(expected, (await setup.InstallAsync(_ => { })).Status);
            Assert.AreSame(initial, profile.Read);
        }
    }

    [TestMethod]
    public void UntrustedZipIsRejectedBeforeWritingAnyFiles()
    {
        using var bytes = new MemoryStream();
        using (var archive = new ZipArchive(bytes, ZipArchiveMode.Create, leaveOpen: true))
            archive.CreateEntry("VBCABLE_Setup_x64.exe");
        string destination = Path.Combine(root.FullName, "unpacked");
        Assert.ThrowsExactly<InvalidDataException>(() => CablePackage.Extract(bytes.ToArray(), destination));
        Assert.IsFalse(Directory.Exists(destination));
    }

    [TestMethod]
    public void BusyEndpointRetriesOnlyDuringOpenAndStopsPromptlyOnDisconnect()
    {
        var waits = new List<int>();
        var busy = new WasapiError(WasapiError.InUse, "Initialize");
        int attempts = 0;
        WasapiError.RetryOpen(() => { if (++attempts < 3) throw busy; }, delay => { waits.Add(delay); return false; });
        CollectionAssert.AreEqual(new[] { 80, 160 }, waits);
        attempts = 0;
        WasapiError.RetryOpen(() => { attempts++; throw busy; }, _ => true);
        Assert.AreEqual(1, attempts);
        foreach (var failure in new[] { busy, new WasapiError(WasapiError.InUse, "GetBuffer"),
                     new WasapiError(unchecked((int)0x88890008), "Initialize") })
        {
            attempts = 0;
            Assert.AreSame(failure, Assert.ThrowsExactly<WasapiError>(() =>
                WasapiError.RetryOpen(() => { attempts++; throw failure; }, _ => false)));
            Assert.AreEqual(failure == busy ? 4 : 1, attempts);
        }
        StringAssert.Contains(busy.Describe(input.Name, false), "CABLE Input");
        StringAssert.Contains(busy.Describe(input.Name, false), "占用");
        StringAssert.Contains(busy.Describe(input.Name, true), "Initialize 0x8889000A");
    }
}
