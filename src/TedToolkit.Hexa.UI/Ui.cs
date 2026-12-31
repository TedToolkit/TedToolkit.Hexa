using System.Numerics;
using System.Runtime.CompilerServices;

using Hexa.NET.ImGui;

using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI;

/// <summary>Immediate controls in the current ImGui context and visible window.</summary>
public readonly ref partial struct Ui
{
    internal const int DefaultTextAreaRows = 3;

    /// <summary>Stateless access to the current native window or cell. Does not open a window.</summary>
    public static Ui Current => default;

    /// <summary>Configure a top-level window. Draw opens it with an optional close flag.</summary>
    public static WindowBuilder Window(string title) => new(title);

    /// <summary>Configure a scrolling child in the current window or native cell.</summary>
    public ChildBuilder Child() => default;

    /// <summary>Whether the current UI scope accepts controls.</summary>
    public bool Visible => !WindowScope.Hidden;

    /// <summary>Native text line pitch including vertical spacing.</summary>
    public float LineHeight => ImGui.GetTextLineHeightWithSpacing();

    /// <summary>Place the next item beside the previous item.</summary>
    public Ui SameLine()
    {
        if (Visible) ImGui.SameLine();
        return this;
    }

    /// <summary>Wrap literal text to the remaining width.</summary>
    public Ui WrappedText(string text)
    {
        using var wrap = ImGuiRaii.TextWrapPos(0, enable: Visible);
        return Text(text);
    }

    /// <summary>Current horizontal and vertical spacing between controls.</summary>
    public Vector2 ItemSpacing => ImGui.GetStyle().ItemSpacing;

    /// <summary>Available content size at the current cursor position.</summary>
    public Vector2 Available => WindowScope.Hidden ? default : ImGui.GetContentRegionAvail();

    /// <summary>Current scaled font size in pixels.</summary>
    public float FontSize => ImGui.GetFontSize();

    /// <summary>Draw a separator with an optional caption in the current window.</summary>
    public Ui Separator(string? label = null)
    {
        if (!Visible) return this;
        if (string.IsNullOrEmpty(label)) ImGui.Separator();
        else ImGui.SeparatorText(label);
        return this;
    }

    /// <summary>Insert the native vertical spacing before the next item.</summary>
    public Ui Spacing()
    {
        if (Visible) ImGui.Spacing();
        return this;
    }

    /// <summary>Configure a row before entering its scope with Draw.</summary>
    public RowBuilder Row() => new(new LayoutBuilder(LayoutMode.Row));

    /// <summary>Configure row alignment. Equivalent to Row().Align(alignment).</summary>
    public RowBuilder Row(Alignment alignment) => Row().Align(alignment);

    /// <summary>Configure a grid before entering its scope with Draw.</summary>
    public GridBuilder Grid() => new(new LayoutBuilder(LayoutMode.Grid));

    /// <summary>Configure a grid with equal columns. Equivalent to Grid().Columns(columns).</summary>
    public GridBuilder Grid(int columns) => Grid().Columns(columns);

    /// <summary>Configure a wrap before entering its scope with Draw.</summary>
    public LayoutBuilder Wrap() => new(LayoutMode.Wrap);

    /// <summary>Configure a stack before entering its scope with Draw.</summary>
    public LayoutBuilder Stack() => new(LayoutMode.Stack);

    /// <summary>Configure a column before entering its scope with Draw.</summary>
    public LayoutBuilder Column() => new(LayoutMode.Column);

    /// <summary>Creates an immediate button. Use ### for a stable hidden ID.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ButtonBuilder Button(string label) => new(label);

    /// <summary>Draws literal, unformatted text.</summary>
    public Ui Text(string text, Vector4? color = null)
    {
        if (!Visible) return this;
        ArgumentNullException.ThrowIfNull(text);
        using var foreground = ImGuiRaii.StyleColor(ImGuiCol.Text, color.GetValueOrDefault(), enable: color.HasValue);
        ImGui.TextUnformatted(text);
        return this;
    }

    /// <summary>Creates a checkbox.</summary>
    public CheckBoxBuilder CheckBox(string label) => new(label);

    /// <summary>Creates a numeric slider whose range fixes its data type.</summary>
    public SliderBuilder Slider(string label) => new(label);

    /// <summary>Creates a single-line editor. Use a unique ## label to hide its caption.</summary>
    public TextInputBuilder TextInput(string label) => new(label);

    /// <summary>Creates a multiline editor with native newline handling.</summary>
    public TextInputBuilder TextArea(string label, int rows = DefaultTextAreaRows)
    {
        if (rows < 2) throw new ArgumentOutOfRangeException(nameof(rows));
        return new(label, rows);
    }

    /// <summary>Creates a choice list with separate values and captions.</summary>
    public SelectBuilder<T> Select<T>(string label, (T Value, string Text)[] choices) =>
        new(label, choices);

    /// <summary>Scopes child identities to a stable application key.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ImGuiRaii.IDDisposable0 Key(int key) => ImGuiRaii.ID(key, enable: Visible);

    /// <summary>Scopes child identities to a stable application key.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ImGuiRaii.IDDisposable0 Key(string key) => ImGuiRaii.ID(key, enable: Visible);

    /// <summary>Enumerates visible fixed-pitch rows. Include spacing in the pitch.</summary>
    public VisibleRows VisibleRows(int count, float rowHeight) => new(count, rowHeight);
}
