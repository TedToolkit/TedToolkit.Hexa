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
    [ThreadStatic] private static uint _next;
    [ThreadStatic] private static uint _current;
    private readonly uint _token, _parent;
    private readonly ImGuiRaii.WindowDisposable0 _window;
    private readonly ImGuiRaii.ChildDisposable0 _child;

    internal WindowScope(ImGuiRaii.WindowDisposable0 window)
    {
        _window = window;
        _token = Push(out _parent);
        _previous = _hidden;
        _hidden = !window.Succeed;
    }

    internal WindowScope(ImGuiRaii.ChildDisposable0 child)
    {
        _child = child;
        _token = Push(out _parent);
        _previous = _hidden;
        _hidden = !child.Succeed;
    }

    // A copied owner must never End a sibling or an already closed scope.
    private static uint Push(out uint parent)
    {
        parent = _current;
        if (++_next == 0) ++_next;
        return _current = _next;
    }

    internal static bool Hidden => _hidden;

    /// <summary>Use only to guard custom native calls or expensive application work.</summary>
    public bool Visible => _window.Succeed || _child.Succeed;

    /// <inheritdoc cref="Ui.Child"/>
    public WindowScope Child(scoped in ChildOptions options = default) => Content.Child(in options);

    /// <summary>Restore the parent content and native stack.</summary>
    public void Dispose()
    {
        if (_token == 0 || _token != _current) return;
        _current = _parent;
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
    /// <summary>Configure a row in the current scope.</summary>
    public Layout Row() => Content.Row();

    /// <summary>Configure row alignment. Equivalent to Row().Align(alignment).</summary>
    public Layout Row(Alignment alignment) => Content.Row(alignment);

    /// <summary>Configure a grid in the current scope.</summary>
    public Layout Grid() => Content.Grid();

    /// <summary>Configure a grid with equal columns. Equivalent to Grid().Columns(columns).</summary>
    public Layout Grid(int columns) => Content.Grid(columns);

    /// <summary>Configure a wrap in the current scope.</summary>
    public Layout Wrap() => Content.Wrap();

    /// <summary>Configure a stack in the current scope.</summary>
    public Layout Stack() => Content.Stack();

    /// <summary>Configure a column in the current scope.</summary>
    public Layout Column() => Content.Column();

    /// <inheritdoc cref="Ui.VisibleRows"/>
    public VisibleRows VisibleRows(int count, float rowHeight) => Content.VisibleRows(count, rowHeight);
}

/// <summary>Immutable native window options. Build once or inline.</summary>
public readonly record struct WindowOptions
{
    /// <summary>Start with native defaults.</summary>
    public static WindowOptions Default => default;
    private ImGuiWindowFlags Flags { get; init; }
    private Vector2? InitialSize { get; init; }
    private bool Full { get; init; }

    /// <summary>Set the initial size without overriding later user resizing.</summary>
    public WindowOptions Size(float width, float height) => this with { InitialSize = new(width, height), Full = false };

    /// <summary>Follow the main viewport on every frame.</summary>
    public WindowOptions FillViewport() => this with { Full = true };

    /// <summary>Hide the title, resize grip, collapse button and scrollbar.</summary>
    public WindowOptions Borderless() => this with { Flags = Flags | ImGuiWindowFlags.NoDecoration };

    /// <summary>Allow or prevent manual resizing.</summary>
    public WindowOptions Resizable(bool enabled = true) => this with
    {
        Flags = enabled ? Flags & ~ImGuiWindowFlags.NoResize : Flags | ImGuiWindowFlags.NoResize,
    };

    internal ImGuiWindowFlags Prepare()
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
}

/// <summary>Configure a child region. Zero dimensions fill the remaining space.</summary>
public readonly record struct ChildOptions
{
    /// <summary>Start with native defaults.</summary>
    public static ChildOptions Default => default;

    private Vector2 Extent { get; init; }
    private bool Bordered { get; init; }
    private bool ScrollX { get; init; }
    private int? Identity { get; init; }

    /// <summary>Set both dimensions in pixels.</summary>
    public ChildOptions Size(float width, float height) => this with { Extent = new(width, height) };

    /// <summary>Set the child width.</summary>
    public ChildOptions Width(float pixels) => Size(pixels, Extent.Y);

    /// <summary>Set the child height.</summary>
    public ChildOptions Height(float pixels) => Size(Extent.X, pixels);

    /// <summary>Draw the native child border.</summary>
    public ChildOptions Border(bool enabled = true) => this with { Bordered = enabled };

    /// <summary>Enable the native horizontal scrollbar.</summary>
    public ChildOptions HorizontalScroll(bool enabled = true) => this with { ScrollX = enabled };

    /// <summary>Keep the child stable as siblings move.</summary>
    public ChildOptions Key(int key) => this with { Identity = key };

    /// <summary>Enter the child and inherit parent visibility.</summary>
    internal WindowScope Open()
    {
        if (WindowScope.Hidden) return new WindowScope(default(ImGuiRaii.ChildDisposable0));
        uint id;
        using (ImGuiRaii.ID(Identity ?? LayoutStorage.NextScope()))
            id = ImGui.GetID(Identity.HasValue ? "##HexaKeyedChild" : "##HexaChild");
        return new WindowScope(ImGuiRaii.Child(id, Extent, Bordered ? ImGuiChildFlags.Borders : default,
            ScrollX ? ImGuiWindowFlags.HorizontalScrollbar : default));
    }
}
