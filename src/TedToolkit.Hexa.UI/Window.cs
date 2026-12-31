using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI;

/// <summary>Owns one native window or child. Keep the owner in a single using declaration.</summary>
public readonly ref struct Window
{
    // The current native window is thread-local. A failed Begin still owns its matching End.
    [ThreadStatic] private static bool _hidden;
    private readonly bool _previous;
    private readonly bool _ownsScope;
    private readonly ImGuiRaii.WindowDisposable0 _window;
    private readonly ImGuiRaii.ChildDisposable0 _child;

    internal Window(ImGuiRaii.WindowDisposable0 window)
    {
        _window = window;
        _ownsScope = true;
        _previous = _hidden;
        _hidden = !window.Succeed;
    }

    private Window(ImGuiRaii.ChildDisposable0 child)
    {
        _child = child;
        _ownsScope = true;
        _previous = _hidden;
        _hidden = !child.Succeed;
    }

    internal static bool Hidden => _hidden;

    /// <summary>Use only to guard custom native calls or expensive application work.</summary>
    public bool Visible => _window.Succeed || _child.Succeed;

    /// <summary>Configure a window before opening it.</summary>
    public static WindowBuilder Create(string title) => new(title);

    /// <summary>Open a standard window.</summary>
    public static Window Open(string title) => Create(title).Open();

    /// <summary>Open a closable window and write the close button result back immediately.</summary>
    public static Window Open(string title, scoped ref bool open) => Create(title).Open(ref open);

    /// <summary>Open a child. Zero dimensions fill the remaining space.</summary>
    public Window Child(Vector2 size = default, bool border = false, int? key = null) =>
        Content.Child(size, border, key);

    internal static Window OpenChild(Vector2 size, bool border, int? key)
    {
        if (_hidden) return new Window(default(ImGuiRaii.ChildDisposable0));
        uint id;
        using (ImGuiRaii.ID(key ?? LayoutStorage.NextScope()))
            id = ImGui.GetID(key.HasValue ? "##HexaKeyedChild" : "##HexaChild");
        return new Window(ImGuiRaii.Child(id, size, border ? ImGuiChildFlags.Borders : default));
    }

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
    /// <inheritdoc cref="Ui.Row"/>
    public DeferredRow Row(float? gap = null) => Content.Row(gap);
    /// <inheritdoc cref="Ui.Grid"/>
    public Layout Grid(float minWidth, float? gap = null) => Content.Grid(minWidth, gap);
    /// <inheritdoc cref="Ui.GridColumns(int,float?)"/>
    public Layout GridColumns(int columns, float? gap = null) => Content.GridColumns(columns, gap);
    /// <inheritdoc cref="Ui.GridColumns(ReadOnlySpan{int},float?)"/>
    public Layout GridColumns(scoped ReadOnlySpan<int> weights, float? gap = null) => Content.GridColumns(weights, gap);
    /// <inheritdoc cref="Ui.Wrap"/>
    public Layout Wrap(float? gap = null) => Content.Wrap(gap);
    /// <inheritdoc cref="Ui.Stack"/>
    public Layout Stack() => Content.Stack();
    /// <inheritdoc cref="Ui.Vertical"/>
    public Layout Vertical(float? gap = null) => Content.Vertical(gap);
    /// <inheritdoc cref="Ui.VisibleRows"/>
    public VisibleRows VisibleRows(int count, float rowHeight) => Content.VisibleRows(count, rowHeight);
}

/// <summary>Immutable configuration consumed by Open.</summary>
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
    public Window Open() => new(ImGuiRaii.Window(_title, Prepare()));

    /// <summary>Skip closed windows and update the caller's close state during Begin.</summary>
    public Window Open(scoped ref bool open)
    {
        if (!open) return new Window(default(ImGuiRaii.WindowDisposable0));
        // The native call consumes the reference here. The returned scope owns only End.
        var visible = ImGui.Begin(_title, ref open, Prepare());
        return new Window(new ImGuiRaii.WindowDisposable0(visible, entered: true));
    }
}
