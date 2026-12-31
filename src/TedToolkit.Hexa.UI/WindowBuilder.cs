using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI;

/// <summary>Reusable window configuration. Only Draw enters the native window.</summary>
public readonly struct WindowBuilder
{
    private enum Sizing : byte { Native, Initial, Viewport }

    private readonly string _title;
    private Vector2 Extent { get; init; }
    private ImGuiWindowFlags Flags { get; init; }
    private Sizing Mode { get; init; }

    internal WindowBuilder(string title)
    {
        ArgumentException.ThrowIfNullOrEmpty(title);
        _title = title;
    }

    /// <summary>Set the initial size without overriding later user resizing.</summary>
    public WindowBuilder Size(float width, float height) =>
        this with { Extent = new(width, height), Mode = Sizing.Initial };

    /// <summary>Follow the main viewport on every frame.</summary>
    public WindowBuilder FillViewport() => this with { Mode = Sizing.Viewport };

    /// <summary>Hide the title, resize grip, collapse button and scrollbar.</summary>
    public WindowBuilder Borderless() => this with { Flags = Flags | ImGuiWindowFlags.NoDecoration };

    /// <summary>Allow or prevent manual resizing.</summary>
    public WindowBuilder Resizable(bool enabled = true) => this with
    {
        Flags = enabled ? Flags & ~ImGuiWindowFlags.NoResize : Flags | ImGuiWindowFlags.NoResize,
    };

    /// <summary>Begin a window without a close button. Dispose the returned owner once.</summary>
    public WindowScope Draw() => new(ImGuiRaii.Window(_title, Prepare()));

    /// <summary>Consume the close flag during Begin. A closed window skips all native setup.</summary>
    public WindowScope Draw(scoped ref bool open)
    {
        if (!open) return new WindowScope(default(ImGuiRaii.WindowDisposable0));
        var visible = ImGui.Begin(_title, ref open, Prepare());
        return new WindowScope(new ImGuiRaii.WindowDisposable0(visible, entered: true));
    }

    private ImGuiWindowFlags Prepare()
    {
        if (_title is null) throw new InvalidOperationException("Create a window with Ui.Window(title).");
        if (Mode == Sizing.Viewport)
        {
            var viewport = ImGui.GetMainViewport();
            ImGui.SetNextWindowPos(viewport.Pos);
            ImGui.SetNextWindowSize(viewport.Size);
            return Flags | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoResize;
        }
        if (Mode == Sizing.Initial) ImGui.SetNextWindowSize(Extent, ImGuiCond.FirstUseEver);
        return Flags;
    }
}

/// <summary>Reusable child configuration. Zero dimensions fill the remaining space.</summary>
public readonly struct ChildBuilder
{
    private Vector2 Extent { get; init; }
    private int Identity { get; init; }
    private bool Keyed { get; init; }
    private bool Bordered { get; init; }
    private bool ScrollX { get; init; }

    /// <summary>Set both dimensions in pixels.</summary>
    public ChildBuilder Size(float width, float height) => this with { Extent = new(width, height) };

    /// <summary>Set the child width.</summary>
    public ChildBuilder Width(float pixels) => Size(pixels, Extent.Y);

    /// <summary>Set the child height.</summary>
    public ChildBuilder Height(float pixels) => Size(Extent.X, pixels);

    /// <summary>Draw the native child border.</summary>
    public ChildBuilder Border(bool enabled = true) => this with { Bordered = enabled };

    /// <summary>Enable the native horizontal scrollbar.</summary>
    public ChildBuilder HorizontalScroll(bool enabled = true) => this with { ScrollX = enabled };

    /// <summary>Keep the child stable as siblings move. Zero is a valid key.</summary>
    public ChildBuilder Key(int key) => this with { Identity = key, Keyed = true };

    /// <summary>Enter the child under the active parent and inherit its visibility.</summary>
    public WindowScope Draw()
    {
        if (WindowScope.Hidden) return new WindowScope(default(ImGuiRaii.ChildDisposable0));
        uint id;
        using (ImGuiRaii.ID(Keyed ? Identity : LayoutStorage.NextScope()))
            id = ImGui.GetID(Keyed ? "##HexaKeyedChild" : "##HexaChild");
        return new WindowScope(ImGuiRaii.Child(id, Extent, Bordered ? ImGuiChildFlags.Borders : default,
            ScrollX ? ImGuiWindowFlags.HorizontalScrollbar : default));
    }
}
