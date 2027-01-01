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
    public ChildBuilder Child() => Content.Child();

    /// <inheritdoc cref="Ui.Split"/>
    public SplitBuilder Split(string id) => Content.Split(id);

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

    /// <summary>Pass active content to a function without copying the native owner.</summary>
    public static implicit operator Ui(in WindowScope window) => window.Content;

    /// <inheritdoc cref="Ui.Native"/>
    public NativeLayouts Native => Content.Native;

    /// <inheritdoc cref="Ui.LineHeight"/>
    public float LineHeight => Content.LineHeight;
    /// <inheritdoc cref="Ui.SameLine"/>
    public Ui SameLine() => Content.SameLine();
    /// <inheritdoc cref="Ui.WrappedText(string)"/>
    public Ui WrappedText(string text) => Content.WrappedText(text);
    /// <inheritdoc cref="Ui.WrappedText(ReadOnlySpan{byte})"/>
    public Ui WrappedText(scoped ReadOnlySpan<byte> utf8) => Content.WrappedText(utf8);

    /// <inheritdoc cref="Ui.ScrollToTop"/>
    public bool ScrollToTop() => Content.ScrollToTop();
    /// <inheritdoc cref="Ui.Selectable"/>
    public bool Selectable(string label, bool selected = false) => Content.Selectable(label, selected);
    /// <inheritdoc cref="Ui.ItemSpacing"/>
    public Vector2 ItemSpacing => Content.ItemSpacing;
    /// <inheritdoc cref="Ui.Key(int)"/>
    public ImGuiRaii.IDDisposable0 Key(int key) => Content.Key(key);
    /// <inheritdoc cref="Ui.Key(string)"/>
    public ImGuiRaii.IDDisposable0 Key(string key) => Content.Key(key);
    /// <inheritdoc cref="Ui.Draw"/>
    public Vector2 Draw(LayoutComponent component, float? width = null) => Content.Draw(component, width);

    /// <inheritdoc cref="Ui.Available"/>
    public Vector2 Available => Content.Available;
    /// <inheritdoc cref="Ui.FontSize"/>
    public float FontSize => Content.FontSize;
    /// <inheritdoc cref="Ui.Text(string, Vector4?)"/>
    public Ui Text(string text, Vector4? color = null) => Content.Text(text, color);
    /// <inheritdoc cref="Ui.Text(ReadOnlySpan{byte}, Vector4?)"/>
    public Ui Text(scoped ReadOnlySpan<byte> utf8, Vector4? color = null) => Content.Text(utf8, color);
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
    /// <inheritdoc cref="Ui.VariableRows"/>
    public VariableRows VariableRows(VariableRowIndex index, bool followEnd = false, int overscan = 2) =>
        Content.VariableRows(index, followEnd, overscan);

    /// <inheritdoc cref="Ui.Table"/>
    public ImGuiRaii.TableDisposable0 Table(string id, int columns, ImGuiTableFlags flags = default) => Content.Table(id, columns, flags);
    /// <inheritdoc cref="Ui.Cell"/>
    public bool Cell() => Content.Cell();
    /// <inheritdoc cref="Ui.Tree"/>
    public ImGuiRaii.TreeNodeDisposable0 Tree(string label) => Content.Tree(label);
    /// <inheritdoc cref="Ui.TreeView"/>
    public TreeViewBuilder TreeView(string id, TreeViewState state) => Content.TreeView(id, state);
    /// <inheritdoc cref="Ui.PropertyGrid"/>
    public PropertyGrid PropertyGrid(string id, int objectKey) => Content.PropertyGrid(id, objectKey);
    /// <inheritdoc cref="Ui.Tabs"/>
    public ImGuiRaii.TabBarDisposable0 Tabs(string id) => Content.Tabs(id);
    /// <inheritdoc cref="Ui.Tab"/>
    public ImGuiRaii.TabItemDisposable0 Tab(string label, bool select = false) => Content.Tab(label, select);
    /// <inheritdoc cref="Ui.Menu"/>
    public ImGuiRaii.MenuDisposable0 Menu(string label) => Content.Menu(label);
    /// <inheritdoc cref="Ui.MenuItem"/>
    public bool MenuItem(string label, bool selected = false, bool enabled = true) => Content.MenuItem(label, selected, enabled);
    /// <inheritdoc cref="Ui.OpenPopup"/>
    public void OpenPopup(string id) => Content.OpenPopup(id);
    /// <inheritdoc cref="Ui.Popup"/>
    public ImGuiRaii.PopupDisposable0 Popup(string id) => Content.Popup(id);
    /// <inheritdoc cref="Ui.Dialog"/>
    public ImGuiRaii.PopupDisposable0 Dialog(string title) => Content.Dialog(title);
    /// <inheritdoc cref="Ui.ClosePopup"/>
    public void ClosePopup() => Content.ClosePopup();
    /// <inheritdoc cref="Ui.ColorPicker"/>
    public ColorPickerBuilder ColorPicker(string label, bool inline = false) => Content.ColorPicker(label, inline);
}
