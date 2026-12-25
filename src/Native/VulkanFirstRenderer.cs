using AwAUI;
using AwAUI.Graphics;
using AwAUI.Render;
using AwAUI.Render.Rhi;
using AwAUI.Rhi.Vulkan;

namespace Relay;

// A loader or an offscreen Vulkan device alone does not mean that this window
// can present frames. Let AwAUI choose the device against the first real surface.
internal sealed class VulkanFirstRenderer : RenderBackend
{
    enum State { WaitingForWindow, Primary, Rejected, Fallback, Disposed }

    readonly Func<RenderBackend> fallback;
    RenderBackend backend;
    SoftwareRenderBackend? preview;
    RenderCacheOptions? cache;
    State state;

    internal VulkanFirstRenderer(RenderBackend candidate, Func<RenderBackend> fallback)
    {
        backend = candidate;
        this.fallback = fallback;
    }

    public static RenderBackend Create(Func<RenderBackend> fallback, bool forceSoftware = false)
    {
        if (forceSoftware) return new SoftwareRenderBackend();
        return Choose(Environment.GetEnvironmentVariable(VulkanRenderer.EnvironmentVariable), fallback);
    }

    internal static RenderBackend Choose(string? requested, Func<RenderBackend> fallback) =>
        requested?.Trim().ToLowerInvariant() switch
        {
            null or "" or "auto" or "vulkan" => new VulkanFirstRenderer(VulkanRenderer.CreateDeferred(), fallback),
            "software" => new SoftwareRenderBackend(),
            _ => fallback()
        };

    public override string Name => backend.Name;
    public override BackendCapabilities Capabilities => backend.Capabilities;
    public string? FallbackReason { get; private set; }
    internal bool UsingVulkan => state == State.Primary && backend is VulkanRenderBackend { IsSoftwareFallback: false };

    internal static bool IsBlankFrame(ReadOnlySpan<int> argb) =>
        !argb.IsEmpty && argb[0] is 0 or -1 or unchecked((int)0xff000000) &&
        !argb.ContainsAnyExcept(argb[0]);

    // PixelCopy completes on the UI thread, outside a frame. Defer disposal
    // until the next paint, after releasing the target that owns the swapchain.
    internal void RejectBlankSurface()
    {
        if (state == State.Primary) state = State.Rejected;
    }

    public override RenderTarget CreateRenderTarget(NativeSurface surface)
    {
        ObjectDisposedException.ThrowIf(state == State.Disposed, this);
        ArgumentNullException.ThrowIfNull(surface);
        if (surface.GetFeature<IAndroidWindowSurface>() is { } android)
            return new AndroidTarget(this, surface, android);
        return Bind(surface);
    }

    RenderTarget Bind(NativeSurface surface)
    {
        ObjectDisposedException.ThrowIf(state == State.Disposed, this);
        if (state is State.Primary or State.Fallback) return backend.CreateRenderTarget(surface);
        if (state == State.WaitingForWindow && TryVulkan(surface) is { } primary)
        {
            state = State.Primary;
            backend.Degraded += ReportDegradation;
            return primary;
        }

        if (state == State.Rejected) FallbackReason = "Vulkan presented empty Android frames";
        backend.Degraded -= ReportDegradation;
        backend.Dispose();
        backend = fallback();
        state = State.Fallback;
        if (cache != null) backend.ConfigureCacheOptions(cache);
        backend.Degraded += ReportDegradation;
        return backend.CreateRenderTarget(surface);
    }

    RenderTarget? TryVulkan(NativeSurface surface)
    {
        try
        {
            var target = backend.CreateRenderTarget(surface);
            if (backend is not VulkanRenderBackend { IsSoftwareFallback: true } vk) return target;
            // AwAUI supplies a software target on initialization failure. Give
            // the platform GPU backend a chance before accepting software.
            FallbackReason = vk.FallbackReason ?? "Vulkan initialization failed";
            target.Dispose();
        }
        catch (Exception e) when (e is NotSupportedException or GpuException or DllNotFoundException
                                      or EntryPointNotFoundException or BadImageFormatException)
        {
            FallbackReason = e.Message;
        }

        return null;
    }

    public override RenderTarget CreateOffscreenTarget(PixelSize size, double scale)
    {
        ObjectDisposedException.ThrowIf(state == State.Disposed, this);
        if (state != State.WaitingForWindow) return backend.CreateOffscreenTarget(size, scale);

        // An early preview must not pin a GPU that cannot present to the window.
        if (preview == null)
        {
            preview = new SoftwareRenderBackend();
            if (cache != null) preview.ConfigureCacheOptions(cache);
        }
        return preview.CreateOffscreenTarget(size, scale);
    }

    public override void ConfigureCacheOptions(RenderCacheOptions options)
    {
        cache = options.Clone();
        preview?.ConfigureCacheOptions(options);
        backend.ConfigureCacheOptions(options);
    }

    public override RenderCacheMetrics? GetCacheMetrics() => backend.GetCacheMetrics();
    public override void InvalidateDeviceResources() => backend.InvalidateDeviceResources();
    public override void TrimMemory(bool aggressive = false) => backend.TrimMemory(aggressive);
    public override T? GetFeature<T>() where T : class => backend.GetFeature<T>();

    public override void Dispose()
    {
        if (state == State.Disposed) return;
        state = State.Disposed;
        preview?.Dispose();
        backend.Degraded -= ReportDegradation;
        backend.Dispose();
    }

    // Defer device selection until SurfaceView attaches and keep the PixelCopy
    // fallback. AwAUI now resizes the swapchain on the existing target.
    sealed class AndroidTarget(VulkanFirstRenderer owner, NativeSurface surface, IAndroidWindowSurface android) : RenderTarget
    {
        RenderTarget? target;
        nint window;
        PixelSize size = surface.Size;
        double scale = surface.Scale;
        bool disposed, fullRedraw;

        public override PixelSize PixelSize => size;
        public override double Scale => scale;
        public override bool LastFramePresented => target?.LastFramePresented == true;

        public override void Resize(PixelSize newSize, double newScale)
        {
            if (newSize != size) fullRedraw = true;
            size = newSize;
            scale = newScale;
            target?.Resize(size, scale);
        }

        public override void Render(DisplayList content, in RenderOptions options)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            nint handle = android.ANativeWindow;
            if (window != handle || owner.state == State.Rejected) Unbind();
            if (handle == 0 || size.IsEmpty) return;
            if (target == null)
            {
                window = handle;
                target = owner.Bind(surface);
                target.Resize(size, scale);
                fullRedraw = true;
            }
            if (fullRedraw)
            {
                fullRedraw = false;
                target.Render(content, new RenderOptions(options.ClearColor, visualSlots: options.VisualSlots));
                return;
            }
            target.Render(content, in options);
        }

        public override void ReadPixels(PixelRect rect, Span<byte> destination, PixelFormat format)
        {
            if (target == null) destination.Clear();
            else target.ReadPixels(rect, destination, format);
        }

        public override T? GetFeature<T>() where T : class => target?.GetFeature<T>() ?? base.GetFeature<T>();

        void Unbind()
        {
            target?.Dispose();
            target = null;
            window = 0;
        }

        public override void Dispose()
        {
            disposed = true;
            Unbind();
        }
    }
}
