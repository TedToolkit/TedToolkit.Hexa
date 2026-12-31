using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI;

/// <summary>Owns one native window or child. Keep the owner in a single using declaration.</summary>
public readonly ref struct WindowScope
{
    // The current native window is thread-local. A failed Begin still owns its matching End.
    [ThreadStatic] private static bool _hidden;
    private readonly bool _previous;
    private readonly bool _ownsScope;
    private readonly ImGuiRaii.WindowDisposable0 _window;
    private readonly ImGuiRaii.ChildDisposable0 _child;

    internal WindowScope(ImGuiRaii.WindowDisposable0 window)
    {
        _window = window;
        _ownsScope = true;
        _previous = _hidden;
        _hidden = !window.Succeed;
    }

    internal WindowScope(ImGuiRaii.ChildDisposable0 child)
    {
        _child = child;
        _ownsScope = true;
        _previous = _hidden;
        _hidden = !child.Succeed;
    }

    internal static bool Hidden => _hidden;

    /// <summary>Use only to guard custom native calls or expensive application work.</summary>
    public bool Visible => _window.Succeed || _child.Succeed;

    /// <inheritdoc cref="Ui.Child"/>
    public ChildBuilder Child() => Content.Child();

    /// <summary>Restore the parent content and native stack.</summary>
    public void Dispose()
    {
        if (!_ownsScope) return;
        _hidden = _previous;
        _child.Dispose();
        _window.Dispose();
    }

    /// <summary>Access all controls and extensions in the active native scope.</summary>
    public Ui Content => Ui.Current;

    /// <inheritdoc cref="Ui.Native"/>
    public NativeLayouts Native => Content.Native;

    /// <inheritdoc cref="Ui.LineHeight"/>
    public float LineHeight => Content.LineHeight;
    /// <inheritdoc cref="Ui.SameLine"/>
    public Ui SameLine() => Content.SameLine();
    /// <inheritdoc cref="Ui.WrappedText"/>
    public Ui WrappedText(string text) => Content.WrappedText(text);
    /// <summary>Return to the top of the current scrolling region when visible.</summary>
    public bool ScrollToTop()
    {
        if (!Content.Visible) return false;
        ImGui.SetScrollY(0);
        return true;
    }

    /// <summary>Submit a selectable row.</summary>
    public bool Selectable(string label, bool selected = false) =>
        Content.Visible && ImGui.Selectable(label, selected);

    /// <inheritdoc cref="Ui.Available"/>
    public Vector2 Available => Content.Available;
    /// <inheritdoc cref="Ui.FontSize"/>
    public float FontSize => Content.FontSize;
    /// <inheritdoc cref="Ui.Text"/>
    public Ui Text(string text, Vector4? color = null) => Content.Text(text, color);
    /// <inheritdoc cref="Ui.Spacing"/>
    public Ui Spacing() => Content.Spacing();
    /// <inheritdoc cref="Ui.Separator"/>
    public Ui Separator(string? label = null) => Content.Separator(label);
    /// <inheritdoc cref="Ui.Button"/>
    public ButtonBuilder Button(string label) => Content.Button(label);
    /// <inheritdoc cref="Ui.CheckBox(string)"/>
    public CheckBoxBuilder CheckBox(string label) => Content.CheckBox(label);
    /// <inheritdoc cref="Ui.CheckBox(string,ref bool)"/>
    public bool CheckBox(string label, ref bool value) => Content.CheckBox(label, ref value);
    /// <inheritdoc cref="Ui.TextInput"/>
    public TextInputBuilder TextInput(string label) => Content.TextInput(label);
    /// <inheritdoc cref="Ui.TextArea"/>
    public TextInputBuilder TextArea(string label, int rows = Ui.DefaultTextAreaRows) => Content.TextArea(label, rows);
    /// <inheritdoc cref="Ui.Slider"/>
    public SliderBuilder Slider(string label) => Content.Slider(label);
    /// <inheritdoc cref="Ui.Select{T}"/>
    public SelectBuilder<T> Select<T>(string label, (T Value, string Text)[] choices) => Content.Select(label, choices);
    /// <summary>Configure a row before entering its scope with Draw.</summary>
    public RowBuilder Row() => Content.Row();

    /// <summary>Configure row alignment. Equivalent to Row().Align(alignment).</summary>
    public RowBuilder Row(Alignment alignment) => Row().Align(alignment);

    /// <summary>Configure a grid before entering its scope with Draw.</summary>
    public GridBuilder Grid() => Content.Grid();

    /// <summary>Configure a grid with equal columns. Equivalent to Grid().Columns(columns).</summary>
    public GridBuilder Grid(int columns) => Grid().Columns(columns);

    /// <summary>Configure a wrap before entering its scope with Draw.</summary>
    public LayoutBuilder Wrap() => Content.Wrap();

    /// <summary>Configure a stack before entering its scope with Draw.</summary>
    public LayoutBuilder Stack() => Content.Stack();

    /// <summary>Configure a column before entering its scope with Draw.</summary>
    public LayoutBuilder Column() => Content.Column();

    /// <inheritdoc cref="Ui.VisibleRows"/>
    public VisibleRows VisibleRows(int count, float rowHeight) => Content.VisibleRows(count, rowHeight);
}

/// <summary>Immutable configuration consumed by Draw.</summary>
public readonly record struct WindowBuilder
{
    private readonly string _title;
    private ImGuiWindowFlags Flags { get; init; }
    private Vector2? InitialSize { get; init; }
    private bool Full { get; init; }

    internal WindowBuilder(string title)
    {
        ArgumentException.ThrowIfNullOrEmpty(title);
        _title = title;
    }

    /// <summary>Set the initial size without overriding later user resizing.</summary>
    public WindowBuilder Size(float width, float height) => this with { InitialSize = new(width, height), Full = false };

    /// <summary>Follow the main viewport on every frame.</summary>
    public WindowBuilder FillViewport() => this with { Full = true };

    /// <summary>Hide the title, resize grip, collapse button and scrollbar.</summary>
    public WindowBuilder Borderless() => this with { Flags = Flags | ImGuiWindowFlags.NoDecoration };

    /// <summary>Allow or prevent manual resizing.</summary>
    public WindowBuilder Resizable(bool enabled = true) => this with
    {
        Flags = enabled ? Flags & ~ImGuiWindowFlags.NoResize : Flags | ImGuiWindowFlags.NoResize,
    };

    private ImGuiWindowFlags Prepare()
    {
        if (Full)
        {
            var viewport = ImGui.GetMainViewport();
            ImGui.SetNextWindowPos(viewport.Pos);
            ImGui.SetNextWindowSize(viewport.Size);
            return Flags | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoResize;
        }
        if (InitialSize is { } size) ImGui.SetNextWindowSize(size, ImGuiCond.FirstUseEver);
        return Flags;
    }

    /// <summary>Begin the configured window.</summary>
    public WindowScope Draw() => new(ImGuiRaii.Window(_title, Prepare()));

    /// <summary>Skip closed windows and update the caller's close state during Begin.</summary>
    public WindowScope Draw(scoped ref bool open)
    {
        if (!open) return new WindowScope(default(ImGuiRaii.WindowDisposable0));
        // The native call consumes the reference here. The returned scope owns only End.
        var visible = ImGui.Begin(_title, ref open, Prepare());
        return new WindowScope(new ImGuiRaii.WindowDisposable0(visible, entered: true));
    }
}

/// <summary>Configure a child region. Zero dimensions fill the remaining space.</summary>
public readonly record struct ChildBuilder
{
    private Vector2 Extent { get; init; }
    private bool Bordered { get; init; }
    private bool ScrollX { get; init; }
    private int? Identity { get; init; }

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

    /// <summary>Keep the child stable as siblings move.</summary>
    public ChildBuilder Key(int key) => this with { Identity = key };

    /// <summary>Enter the child and inherit parent visibility.</summary>
    public WindowScope Draw()
    {
        if (WindowScope.Hidden) return new WindowScope(default(ImGuiRaii.ChildDisposable0));
        uint id;
        using (ImGuiRaii.ID(Identity ?? LayoutStorage.NextScope()))
            id = ImGui.GetID(Identity.HasValue ? "##HexaKeyedChild" : "##HexaChild");
        return new WindowScope(ImGuiRaii.Child(id, Extent, Bordered ? ImGuiChildFlags.Borders : default,
            ScrollX ? ImGuiWindowFlags.HorizontalScrollbar : default));
    }
}
