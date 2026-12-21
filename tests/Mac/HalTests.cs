using System.Runtime.InteropServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Relay;

namespace RelayTests;

// Run on 64-bit Linux with -p:TestMacInterop=true. Exercises our real P/Invokes against a tiny C device.
[TestClass, DoNotParallelize]
public sealed partial class HalTests
{
    [LibraryImport("arsprobe")] private static partial void probe_reset(int fail);
    [LibraryImport("arsprobe")] private static partial nint probe_events();
    [LibraryImport("arsprobe")] private static partial int probe_render();
    [LibraryImport("arsprobe")] private static partial void probe_silence();

    static string Events => Marshal.PtrToStringUTF8(probe_events())!;
    static readonly CoreAudioBackend Mac = new();

    [ClassInitialize]
    public static void Setup(TestContext _)
    {
        var lib = NativeLibrary.Load(Path.Combine(AppContext.BaseDirectory, "libarsprobe.so"));
        NativeLibrary.SetDllImportResolver(typeof(DevicePcm).Assembly, (name, _, _) =>
            name is "arsprobe" or "/usr/lib/libobjc.A.dylib" || name.StartsWith("/System/Library/Frameworks/") ? lib : 0);
    }

    [TestMethod]
    public void EnumeratesBothDirectionsExcludesOwnAggregateAndNeverReroutesMissingDevice()
    {
        probe_reset(0);
        var devices = Mac.Devices();
        Assert.AreEqual(5, devices.Count);
        CollectionAssert.Contains(devices.ToArray(), new Device("in:Headset UID", "耳机", true));
        CollectionAssert.Contains(devices.ToArray(), new Device("out:Headset UID", "耳机", false));
        Assert.ThrowsExactly<IOException>(() => Mac.Open(false, "out:gone", "", new(), message => Assert.Fail(message)));
        Assert.AreEqual("", Events);
    }

    [TestMethod]
    public void AnOutputOnlyDriverCanRejectInputEnumeration()
    {
        probe_reset('o');
        var devices = Mac.Devices();
        Assert.AreEqual(4, devices.Count);
        Assert.AreEqual("out:Headset UID", devices[^1].Id);
    }

    [TestMethod]
    public void SilenceFlagDiscardsStaleAudioEvenWhenTheDeviceDoesNotReplaceItsBuffer()
    {
        probe_reset(0);
        var input = new AudioRing();
        using var device = Mac.Open(true, "monitor", "", input, message => Assert.Fail(message));
        Assert.AreEqual(0, probe_render());
        probe_silence();
        Assert.AreEqual(0, probe_render());
        var samples = new short[960];
        Assert.AreEqual(960, input.Read(samples));
        Assert.AreEqual((short)16384, samples[0]);
        Assert.IsFalse(samples.AsSpan(480).ContainsAnyExcept((short)0));
    }

    [TestMethod]
    public void TapRoundTripFromNativeThreadAndSafeRepeatedDispose()
    {
        probe_reset(0);
        var input = new AudioRing();
        using var device = Mac.Open(true, "monitor", "", input, message => Assert.Fail(message));
        Assert.AreEqual("UTAIS", Events);
        GC.Collect();
        Assert.AreEqual(0, probe_render());
        var block = new short[480];
        Assert.AreEqual(480, input.Read(block));
        Assert.IsTrue(block.Select((sample, i) => sample == (i % 2 == 0 ? 16384 : -8192)).All(ok => ok));
        device.Dispose();
        device.Dispose();
        Assert.AreEqual("UTAISsiuat", Events);
        var output = new AudioRing();
        output.Write(block);
        using (Mac.Open(false, "out:Headset UID", "", output, message => Assert.Fail(message)))
        {
            Assert.AreEqual(0, probe_render());
            Assert.AreEqual(0, output.Count);
        }
        Assert.AreEqual("UTAISsiuatUISsiu", Events);
    }

    [TestMethod]
    [DataRow('T', "UTu")]
    [DataRow('A', "UTAtu")] // The tap constructor rolls back before publishing a device to AUHAL.
    [DataRow('I', "UTAIuat")]
    [DataRow('S', "UTAISiuat")]
    public void PartialStartupUnwindsOnlyAcquiredHandles(char error, string expected)
    {
        probe_reset(error);
        Assert.ThrowsExactly<IOException>(() => Mac.Open(true, "monitor", "", new(), message => Assert.Fail(message)));
        Assert.AreEqual(expected, Events);
    }

    [TestMethod]
    public async Task SilentSystemTapStaysOpenUntilPlaybackResumes()
    {
        probe_reset(0);
        var error = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var device = Mac.Open(true, "monitor", "", new(), error.SetResult);
        await Task.Delay(6100);
        Assert.IsFalse(error.Task.IsCompleted);
        Assert.AreEqual(0, probe_render());
    }

    [TestMethod]
    public async Task DisconnectionIsReportedOutsideTheCallback()
    {
        probe_reset('x');
        var error = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var device = Mac.Open(false, "default", "", new(), error.SetResult);
        Assert.AreEqual("音频设备已断开", await error.Task.WaitAsync(TimeSpan.FromSeconds(5)));
    }
}
