using Hexa.NET.SDL3;

namespace TedToolkit.Hexa.Rendering.SDL3;

/// <summary>Owns one SDL GPU device and a compatible SDL renderer on the render thread.</summary>
public sealed unsafe partial class GpuDevice : IDisposable
{
    private const uint Formats = (uint)(SDLGPUShaderFormat.Dxil | SDLGPUShaderFormat.Spirv | SDLGPUShaderFormat.Msl);
    private readonly HashSet<IDisposable> _resources = new();
    // A third-party Mesh subclass cannot claim this device's native buffer layout.
    internal object MeshOwner { get; } = new();
    internal SDLGPUDevicePtr Handle { get; private set; }
    internal SDLGPUGraphicsPipelinePtr Pipeline { get; private set; }

    internal SDLGPUComputePipelinePtr ScatterPipeline { get; private set; }
    internal SDLGPUGraphicsPipelinePtr UvPipeline, OverlayPipeline;
    internal SDLGPUSamplerPtr Repeat, Clamp, Nearest;
    internal GpuMaps White = null!;
    internal GpuEnvironment Empty = null!;

    /// <summary>SDL renderer used by the ImGui SDLRenderer3 backend.</summary>
    public SDLRendererPtr Renderer { get; private set; }

    /// <summary>Selected SDL GPU driver.</summary>
    public string Driver { get; }

    /// <summary>Number of submitted vertex and index upload batches.</summary>
    public long UploadCount { get; private set; }

    /// <summary>Total vertex and index bytes submitted.</summary>
    public long UploadedBytes { get; private set; }

    /// <summary>Create after initializing SDL video. A null window selects offscreen rendering.</summary>
    public GpuDevice(SDLWindowPtr window = default, string? driver = null)
    {
        Handle = driver is null ? SDL.CreateGPUDevice(Formats, false, (byte*)null)
            : SDL.CreateGPUDevice(Formats, false, driver);
        Check(!Handle.IsNull);
        try
        {
            Driver = SDL.GetGPUDeviceDriverS(Handle)!;
            Renderer = SDL.CreateGPURenderer(Handle, window);
            Check(!Renderer.IsNull);
            ScatterPipeline = CreateScatterPipeline();
            Pipeline = CreatePipeline();
            UvPipeline = CreatePipeline(uv: true);
            OverlayPipeline = CreatePipeline(overlay: true);
            Repeat = Sampler(SDLGPUSamplerAddressMode.Repeat);
            Clamp = Sampler(SDLGPUSamplerAddressMode.ClampToEdge);
            Nearest = Sampler(SDLGPUSamplerAddressMode.ClampToEdge, SDLGPUFilter.Nearest);
            White = (GpuMaps)CreateMaps(1, 1, [255, 255, 255, 255]);
            Empty = CreateEnvironment(null);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal static void Check(bool ok)
    {
        if (!ok) throw new InvalidOperationException(SDL.GetErrorS());
    }

    internal void Untrack(IDisposable resource) => _resources.Remove(resource);

    /// <summary>Create a reusable color and depth target.</summary>
    public GpuTarget CreateTarget()
    {
        EnsureAlive();
        var target = new GpuTarget(this);
        _resources.Add(target);
        return target;
    }

    /// <summary>Wait for prior submissions. Intended for diagnostics and shutdown.</summary>
    public void WaitIdle()
    {
        EnsureAlive();
        Check(SDL.WaitForGPUIdle(Handle));
    }

    private void EnsureAlive()
    {
        if (Handle.IsNull) throw new ObjectDisposedException(nameof(GpuDevice));
    }

    /// <summary>Release remaining resources, renderer and device, in that order.</summary>
    public void Dispose()
    {
        if (Handle.IsNull) return;
        SDL.WaitForGPUIdle(Handle);
        foreach (var resource in _resources.ToArray()) resource.Dispose();
        foreach (var sampler in new[] { Repeat, Clamp, Nearest })
            if (!sampler.IsNull) SDL.ReleaseGPUSampler(Handle, sampler);
        if (!ScatterPipeline.IsNull) SDL.ReleaseGPUComputePipeline(Handle, ScatterPipeline);
        if (!OverlayPipeline.IsNull) SDL.ReleaseGPUGraphicsPipeline(Handle, OverlayPipeline);
        if (!UvPipeline.IsNull) SDL.ReleaseGPUGraphicsPipeline(Handle, UvPipeline);
        if (!Pipeline.IsNull) SDL.ReleaseGPUGraphicsPipeline(Handle, Pipeline);
        if (!Renderer.IsNull) SDL.DestroyRenderer(Renderer);
        SDL.DestroyGPUDevice(Handle);
        Renderer = default;
        Handle = default;
    }
}
