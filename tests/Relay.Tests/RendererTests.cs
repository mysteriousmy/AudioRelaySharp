using AwAUI;
using AwAUI.Graphics;
using AwAUI.Render;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Relay;

namespace RelayTests;

[TestClass]
public sealed class RendererTests
{
    [TestMethod]
    public void VulkanIsTheDefaultAndNoDriverIsProbedUntilThereIsAWindow()
    {
        foreach (var value in new string?[] { null, "", " ", "auto", " VulKan " })
        {
            using var renderer = VulkanFirstRenderer.Choose(value, Unexpected);
            Assert.IsInstanceOfType<VulkanFirstRenderer>(renderer);
            Assert.IsNull(((VulkanFirstRenderer)renderer).FallbackReason);
        }
    }

    [TestMethod]
    public void ManualRendererOverridesDoNotProbeVulkan()
    {
        using var forced = VulkanFirstRenderer.Create(Unexpected, forceSoftware: true);
        using var software = VulkanFirstRenderer.Choose(" Software ", Unexpected);
        Assert.IsInstanceOfType<SoftwareRenderBackend>(forced);
        Assert.IsInstanceOfType<SoftwareRenderBackend>(software);
        foreach (var value in new[] { "gles", "D3D11", "opengl" })
        {
            var platform = new SoftwareRenderBackend();
            using var renderer = VulkanFirstRenderer.Choose(value, () => platform);
            Assert.AreSame(platform, renderer);
        }
    }

    [TestMethod]
    public void NoPresentationSurfaceFallsBackOnceAndReportsTheActiveBackend()
    {
        int attempts = 0;
        var primary = new TestDevice("primary", new NotSupportedException("No presentation surface"));
        using var renderer = new VulkanFirstRenderer(primary, () =>
        {
            attempts++;
            return new SoftwareRenderBackend();
        });
        var surface = new Framebuffer();
        using var first = renderer.CreateRenderTarget(surface);
        using var second = renderer.CreateRenderTarget(surface);
        Assert.AreEqual("No presentation surface", renderer.FallbackReason);
        Assert.IsTrue(primary.Disposed);
        Assert.AreEqual(1, attempts);
        Assert.AreEqual("Software", renderer.Name);
        Assert.IsFalse(renderer.Capabilities.HasFlag(BackendCapabilities.Gpu));
        Assert.AreEqual(surface.Size, second.PixelSize);
    }

    [TestMethod]
    public void MissingLoaderUsesPlatformButAnApplicationErrorIsNotHidden()
    {
        var platform = new TestDevice("platform");
        var surface = new Framebuffer();
        using var missing = new VulkanFirstRenderer(new TestDevice("primary", new DllNotFoundException()), () => platform);
        using var target = missing.CreateRenderTarget(surface);
        Assert.AreEqual("platform", missing.Name);
        Assert.IsTrue(missing.Capabilities.HasFlag(BackendCapabilities.Gpu));
        using var broken = new VulkanFirstRenderer(new TestDevice("primary", new InvalidOperationException()), Unexpected);
        Assert.ThrowsExactly<InvalidOperationException>(() => broken.CreateRenderTarget(surface));
    }

    [TestMethod]
    public void Win32LeavesPresentationToTheSelectedBackend()
    {
        var gpu = new TestDevice("primary");
        using var renderer = new VulkanFirstRenderer(gpu, Unexpected);
        var surface = new WindowsSurface();
        using var target = renderer.CreateRenderTarget(surface);
        Assert.AreSame(gpu.Target, target, "AwAUI owns the Win32 presentation lifecycle");
        var damage = new PixelRect(2, 3, 4, 5);
        var frame = new RenderOptions(default, damage);
        target.Render(DisplayList.Empty, frame);
        Assert.IsTrue(target.LastFramePresented);
        Assert.AreEqual(damage, gpu.Damage);
        gpu.Presented = false;
        target.Resize(surface.Size, 2);
        target.Render(DisplayList.Empty, frame);
        Assert.IsFalse(target.LastFramePresented);
        Assert.IsFalse(surface.Gpu);
        Assert.AreEqual(0, surface.Presents, "The selector must not duplicate backend notifications");
    }

    [TestMethod]
    public void Win32FallbackControlsItsOwnPaintState()
    {
        using var renderer = new VulkanFirstRenderer(
            new TestDevice("primary", new NotSupportedException()), () => new TestDevice("platform"));
        var surface = new WindowsSurface();
        using var target = renderer.CreateRenderTarget(surface);
        target.Render(DisplayList.Empty, new RenderOptions(default));
        Assert.IsFalse(surface.Gpu);
        Assert.AreEqual(0, surface.Presents);
    }

    [TestMethod]
    public void AndroidResizesInPlaceAndRebindsOnlyWhenTheWindowChanges()
    {
        var gpu = new TestDevice("primary");
        using var renderer = new VulkanFirstRenderer(gpu, Unexpected);
        var surface = new AndroidSurface();
        using var target = renderer.CreateRenderTarget(surface);
        var damage = new PixelRect(4, 8, 10, 12);
        var redraw = new RenderOptions(default, damage);

        using var preview = renderer.CreateOffscreenTarget(surface.Size, 1);
        target.Render(DisplayList.Empty, redraw);
        Assert.AreEqual(0, gpu.Created);
        Assert.IsFalse(target.LastFramePresented);

        surface.ANativeWindow = 1;
        target.Render(DisplayList.Empty, redraw);
        Assert.AreEqual(1, gpu.Created);
        Assert.IsTrue(target.LastFramePresented);
        Assert.IsNull(gpu.Damage, "First paint must refresh the entire surface");
        target.Resize(surface.Size, 2);
        target.Render(DisplayList.Empty, redraw);
        Assert.AreEqual(1, gpu.Created);
        Assert.AreEqual(damage, gpu.Damage);

        target.Resize(new PixelSize(40, 80), 2);
        target.Render(DisplayList.Empty, redraw);
        Assert.AreEqual(1, gpu.Created);
        Assert.AreEqual(0, gpu.Released);
        Assert.IsNull(gpu.Damage);
        Assert.AreEqual(new PixelSize(40, 80), target.PixelSize);
        target.Render(DisplayList.Empty, redraw);
        Assert.AreEqual(damage, gpu.Damage);

        surface.ANativeWindow = 0;
        target.Render(DisplayList.Empty, redraw);
        Assert.AreEqual(1, gpu.Released);
        Assert.IsFalse(target.LastFramePresented);
        surface.ANativeWindow = 2;
        target.Render(DisplayList.Empty, redraw);
        surface.ANativeWindow = 3;
        target.Render(DisplayList.Empty, redraw);
        Assert.AreEqual(3, gpu.Created);
        Assert.AreEqual(2, gpu.Released);
        Assert.IsFalse(gpu.Disposed);
    }

    [TestMethod]
    public void RejectedSurfaceSwitchesOnNextPaintAndPreservesCacheBudgetAndEvents()
    {
        var gpu = new TestDevice("primary");
        var legacy = new TestDevice("platform");
        using var renderer = new VulkanFirstRenderer(gpu, () => legacy);
        var cache = new RenderCacheOptions { MaxGpuResourceBytes = 1024 };
        renderer.ConfigureCacheOptions(cache);
        cache.MaxGpuResourceBytes = 2048;
        var events = new List<string>();
        renderer.Degraded += events.Add;
        using var target = renderer.CreateRenderTarget(new AndroidSurface { ANativeWindow = 1 });
        var redraw = new RenderOptions(default, new PixelRect(1, 2, 3, 4));
        target.Render(DisplayList.Empty, redraw);
        gpu.Report();
        renderer.RejectBlankSurface();
        Assert.IsFalse(gpu.Disposed);
        target.Render(DisplayList.Empty, redraw);
        Assert.IsTrue(gpu.Disposed);
        Assert.AreEqual("platform", renderer.Name);
        Assert.AreEqual(1024L, legacy.Budget);
        Assert.IsNull(legacy.Damage);
        Assert.IsNotNull(renderer.FallbackReason);
        gpu.Report();
        legacy.Report();
        CollectionAssert.AreEqual(new[] { "primary", "platform" }, events);
        renderer.RejectBlankSurface();
        target.Render(DisplayList.Empty, redraw);
        Assert.AreEqual(1, legacy.Created);
        Assert.AreEqual(redraw.Damage, legacy.Damage);
    }

    [TestMethod]
    public void OnlyUniformBlackWhiteOrTransparentSamplesAreBlank()
    {
        const int black = unchecked((int)0xff000000);
        foreach (int pixel in new[] { 0, -1, black })
        {
            Assert.IsTrue(VulkanFirstRenderer.IsBlankFrame([pixel, pixel]));
            Assert.IsFalse(VulkanFirstRenderer.IsBlankFrame([pixel, pixel ^ 1]));
        }
        Assert.IsFalse(VulkanFirstRenderer.IsBlankFrame([]));
        Assert.IsFalse(VulkanFirstRenderer.IsBlankFrame([black + 1, black + 1]));
        Assert.IsFalse(VulkanFirstRenderer.IsBlankFrame([-1, black]));
    }

    static RenderBackend Unexpected() => throw new AssertFailedException("Unexpected platform renderer");

    sealed class WindowsSurface : NativeSurface, IWin32WindowSurface
    {
        public override PixelSize Size => new(80, 40);
        public override double Scale => 1;
        public nint Hwnd => 1;
        public bool Gpu;
        public int Presents;
        public void SetGpuPresented(bool active) => Gpu = active;
        public void NotifyGpuFramePresented() => Presents++;
    }

    sealed class AndroidSurface : NativeSurface, IAndroidWindowSurface
    {
        public override PixelSize Size => new(80, 40);
        public override double Scale => 1;
        public nint ANativeWindow { get; set; }
    }

    // Never pass the simulated window handles to a graphics driver.
    sealed class TestDevice(string name, Exception? failure = null) : RenderBackend
    {
        public override string Name => name;
        public override BackendCapabilities Capabilities => BackendCapabilities.Gpu;
        public int Created, Released;
        public RenderTarget? Target;
        public bool Disposed;
        public bool Presented = true;
        public PixelRect? Damage;
        public long? Budget;
        public void Report() => ReportDegradation(Name);
        public override void ConfigureCacheOptions(RenderCacheOptions options) => Budget = options.MaxGpuResourceBytes;
        public override RenderTarget CreateOffscreenTarget(PixelSize size, double scale) =>
            throw new AssertFailedException("Offscreen preview tried to choose a GPU before the window existed");
        public override RenderTarget CreateRenderTarget(NativeSurface surface)
        {
            Assert.IsFalse(Disposed);
            if (failure != null) throw failure;
            Assert.AreEqual(Created, Released, "Previous swapchain is still live");
            Created++;
            return Target = new TestTarget(this);
        }
        public override void Dispose()
        {
            Assert.AreEqual(Created, Released, "Targets must be released before their device");
            Disposed = true;
        }

        sealed class TestTarget(TestDevice device) : RenderTarget
        {
            public override bool LastFramePresented => device.Presented;
            public override PixelSize PixelSize => new(80, 40);
            public override double Scale => 1;
            public override void Resize(PixelSize size, double scale) { }
            public override void Render(DisplayList content, in RenderOptions options) => device.Damage = options.Damage;
            public override void ReadPixels(PixelRect rect, Span<byte> destination, PixelFormat format) => destination.Clear();
            public override void Dispose() => device.Released++;
        }
    }

    sealed class Framebuffer : NativeSurface, IFramebufferSurface
    {
        public override PixelSize Size => new(80, 40);
        public override double Scale => 1;
        public ILockedFramebuffer Lock() => throw new AssertFailedException("No frame should be rendered during selection");
    }
}
