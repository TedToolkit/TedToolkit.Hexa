using Hexa.NET.SDL3;
using TedToolkit.Hexa.Rendering.SDL3;
using TedToolkit.Hexa.UI.SDL3;

namespace TedToolkit.Hexa.UI;

/// <summary>Demand-driven SDL host with shared 3D textures. Create resources in Ready.</summary>
public abstract class GpuWindow : DesktopWindow
{
    /// <summary>Device that owns all meshes and viewports in this window.</summary>
    protected GpuDevice Device { get; private set; } = null!;

    /// <summary>Optional SDL driver override for diagnostics.</summary>
    protected virtual string? Driver => null;

    /// <inheritdoc/>
    protected sealed override SDLRendererPtr CreateRenderer(SDLWindowPtr window, bool snapshot)
    {
        Device = new GpuDevice(window, Driver);
        return Device.Renderer;
    }

    /// <inheritdoc/>
    protected sealed override void DestroyRenderer(SDLRendererPtr renderer) => Device.Dispose();
}
