using System.Numerics;
using Hexa.NET.ImGui;
using TedToolkit.Hexa.Rendering;
using TedToolkit.Hexa.Rendering.SDL3;

namespace TedToolkit.Hexa.UI;

/// <summary>Local-axis manipulation for the active occurrence.</summary>
public enum GizmoMode
{
    /// <summary>Hide the handles.</summary>
    None,
    /// <summary>Translate along the chosen axis.</summary>
    Move,
    /// <summary>Rotate around the chosen axis.</summary>
    Rotate,
    /// <summary>Multiply one local scale component.</summary>
    Scale,
}

/// <summary>Persistent camera and render target for one interactive panel.</summary>
public sealed class Viewport : IDisposable
{
    private static int _next;
    private readonly int _identity = Interlocked.Increment(ref _next);
    private readonly GpuTarget _target;
    private ViewportGesture _gesture;
    private ViewportGizmo _gizmo;
    private ViewportMarquee _marquee;

    /// <summary>Triangle hit of the most recent selection click in this frame, if any.</summary>
    public PickHit? ClickHit { get; private set; }
    private int _lastFrame = -1;

    /// <summary>Create a panel for the current GPU window.</summary>
    public Viewport(GpuDevice device) => _target = device.CreateTarget();

    /// <summary>Editable camera. Drag to orbit, Shift+drag to pan and scroll to zoom.</summary>
    public OrbitCamera Camera = new();

    /// <summary>Actual GPU scene passes including the first visible frame.</summary>
    public long PassCount => _target.PassCount;

    /// <summary>Indexed draws in the last geometry pass.</summary>
    public int DrawCalls => _target.DrawCalls;

    /// <summary>Command records visited on the latest frame.</summary>
    public int CommandsVisited => _target.CommandsVisited;

    /// <summary>CPU instance encodes since the panel was created.</summary>
    public long InstancesEncoded => _target.InstancesEncoded;

    /// <summary>Number of contiguous ranges transferred to the GPU.</summary>
    public long InstanceRanges => _target.InstanceRanges;

    /// <summary>Total uploaded instance bytes.</summary>
    public long InstanceBytes => _target.InstanceBytes;

    /// <summary>Total display passes, including changes to selection.</summary>
    public long CompositeCount => _target.CompositeCount;

    /// <summary>Tracked parts inside this panel's frustum.</summary>
    public int VisibleParts => _target.VisibleParts;
    /// <summary>Shown parts rejected by frustum culling.</summary>
    public int CulledParts => _target.CulledParts;
    /// <summary>Number of BVH and object boxes visited this frame.</summary>
    public int BoundsVisited => _target.BoundsVisited;

    internal unsafe RenderFrame Begin(Vector2 extent, Vector4 background, int samples, Lighting? lights, bool culling,
        SceneNode node, GizmoMode mode, SceneSelection? selection)
    {
        ClickHit = null;
        if (extent.X <= 0 || extent.Y <= 0) { _marquee = default; _gizmo.Cancel(); return default; }
        var frame = ImGui.GetFrameCount();
        if (_lastFrame == frame) throw new InvalidOperationException("Use one viewport per visible panel.");
        if (frame != _lastFrame + 1) { _gesture = default; _marquee = default; _gizmo.Cancel(); }
        _lastFrame = frame;
        ImGui.PushID(_identity);
        try { ImGui.InvisibleButton("##mesh", extent); }
        finally { ImGui.PopID(); }
        if (!ImGui.IsItemVisible()) { _gesture = default; _marquee = default; _gizmo.Cancel(); return default; }

        var io = ImGui.GetIO();
        var origin = ImGui.GetItemRectMin();
        var pixels = extent * io.DisplayFramebufferScale * samples;
        var width = Math.Max(1, (int)MathF.Round(pixels.X));
        var height = Math.Max(1, (int)MathF.Round(pixels.Y));
        float aspect = (float)width / height;
        bool followPrimary = selection != null && selection.Primary == node;
        selection?.Prune();
        var projection = Camera.Project(aspect);
        bool captured = _marquee.Update(selection, projection, origin, extent) ||
            _gizmo.Update(node, mode, projection, origin, extent);
        if (captured) _gesture = default;
        bool click = !captured && _gesture.Update(ref Camera, extent, selection != null);
        var pointer = ImGui.IsItemHovered()
            ? new PanelPointer((io.MousePos - ImGui.GetItemRectMin()) / extent, click, pixels.Y / extent.Y)
            : new PanelPointer(new Vector2(-1), false, pixels.Y / extent.Y);
        projection = Camera.Project(aspect);
        var view = _target.Begin(width, height, projection, background, lights, pointer, culling);
        var image = new ImTextureRef(null, new ImTextureID(_target.Texture.Handle));
        ImGui.GetWindowDrawList().AddImage(image, ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        if (selection != null)
        {
            if (view.Clicked())
            {
                ClickHit = view.Pick(selection.Scene);
                selection.Select(ClickHit?.Node, _marquee.Mode);
            }
            if (selection.Primary is { } primary) view.Outline(primary).Draw();
            _marquee.Draw(selection, projection, origin, extent);
            if (followPrimary) node = selection.Primary ?? default;
        }
        _gizmo.Draw(node, mode, projection, origin, extent);
        return view;
    }

    /// <summary>Release the panel outside a submitted UI frame. Meshes remain shareable.</summary>
    public void Dispose() => _target.Dispose();
}

/// <summary>Fluent entry points for windows and child panels.</summary>
public static class ViewportExtensions
{
    /// <summary>Use the remaining content area by default.</summary>
    public static ViewportBuilder Viewport(this Ui ui, Viewport panel) =>
        ui.Visible ? new(panel, ui.Available) : default;

    /// <inheritdoc cref="Viewport(Ui, Viewport)"/>
    public static ViewportBuilder Viewport(this in WindowScope window, Viewport panel) =>
        window.Visible ? window.Content.Viewport(panel) : default;
}

/// <summary>Stack-only viewport settings. Draw enters the mesh scope.</summary>
public readonly ref struct ViewportBuilder
{
    private readonly Viewport? _panel;
    private Vector2 Extent { get; init; }
    private Lighting? Lights { get; init; }
    private EnvironmentMap? Map { get; init; }
    private bool OverrideMap { get; init; }
    private bool Cull { get; init; }
    private int Samples { get; init; }
    private Vector4 Clear { get; init; }
    private SceneNode Target { get; init; }
    private GizmoMode Mode { get; init; }
    private SceneSelection? Selected { get; init; }

    /// <summary>Enable click and Alt+drag selection on one scene. Shift adds and Ctrl toggles.</summary>
    public ViewportBuilder Selection(SceneSelection selection) =>
        this with { Selected = selection ?? throw new ArgumentNullException(nameof(selection)) };

    internal ViewportBuilder(Viewport panel, Vector2 extent)
    {
        _panel = panel ?? throw new ArgumentNullException(nameof(panel));
        Extent = extent;
        Samples = 1;
        Cull = true;
        Clear = new(0.08f, 0.1f, 0.14f, 1);
    }

    /// <summary>Choose a logical size independent of framebuffer scaling.</summary>
    public ViewportBuilder Size(float width, float height) => this with { Extent = new(width, height) };

    /// <summary>Render at twice the physical width and height. Uses four times as many pixels.</summary>
    public ViewportBuilder Supersample(bool enabled = true) => this with { Samples = enabled ? 2 : 1 };

    /// <summary>Skip tracked objects outside the view. Enabled by default.</summary>
    public ViewportBuilder Culling(bool enabled = true) => this with { Cull = enabled };

    /// <summary>Use device-owned diffuse and specular maps for this view.</summary>
    public ViewportBuilder Environment(EnvironmentMap? map) =>
        this with { Map = map, OverrideMap = true };

    /// <summary>Set the key light and environment for physical materials.</summary>
    public ViewportBuilder Lighting(scoped in Lighting lighting) => this with { Lights = lighting };

    /// <summary>Set the clear color.</summary>
    public ViewportBuilder Background(Vector4 color) => this with { Clear = color };

    /// <summary>Manipulate the local pose of one occurrence. Escape cancels a captured drag.</summary>
    public ViewportBuilder Gizmo(SceneNode? node, GizmoMode mode = GizmoMode.Move) =>
        this with { Target = node ?? default, Mode = mode };

    /// <summary>Reserve an image and submit any changed geometry at the end of the scope.</summary>
    public RenderFrame Draw() => _panel is null ? default : _panel.Begin(Extent, Clear, Samples,
        OverrideMap ? (Lights ?? global::TedToolkit.Hexa.Rendering.Lighting.Studio) with { EnvironmentMap = Map } : Lights,
        Cull, Target, Mode, Selected);
}
