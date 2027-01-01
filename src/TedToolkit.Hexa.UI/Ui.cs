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

    /// <summary>Configure a window. Draw enters it with an optional close flag.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static WindowBuilder Window(string title) => new(title);

    /// <summary>Configure a child. Draw enters it under the active native parent.</summary>
    public ChildBuilder Child() => default;

    /// <summary>Split the remaining content into two resizable child panes with a stable ID.</summary>
    public SplitBuilder Split(string id) => new(id);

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

    /// <summary>Wrap a complete UTF-8 prefix. The span needs no trailing zero and is only borrowed for this call.</summary>
    public Ui WrappedText(scoped ReadOnlySpan<byte> utf8)
    {
        using var wrap = ImGuiRaii.TextWrapPos(0, enable: Visible);
        return Text(utf8);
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

    /// <summary>Configure a row in the current scope.</summary>
    public Layout Row() => Layout.Open(LayoutMode.Row);

    /// <summary>Configure row alignment. Equivalent to Row().Align(alignment).</summary>
    public Layout Row(Alignment alignment) => Layout.Open(LayoutMode.Row, alignment: alignment);

    /// <summary>Configure a grid in the current scope.</summary>
    public Layout Grid() => Layout.Open(LayoutMode.Grid);

    /// <summary>Configure a grid with equal columns. Equivalent to Grid().Columns(columns).</summary>
    public Layout Grid(int columns) => Layout.Open(LayoutMode.Grid, columns: columns);

    /// <summary>Configure a wrap in the current scope.</summary>
    public Layout Wrap() => Layout.Open(LayoutMode.Wrap);

    /// <summary>Configure a stack in the current scope.</summary>
    public Layout Stack() => Layout.Open(LayoutMode.Stack);

    /// <summary>Configure a column in the current scope.</summary>
    public Layout Column() => Layout.Open(LayoutMode.Column);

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

    /// <summary>Draw a complete UTF-8 span without a terminator or an intermediate string.</summary>
    public unsafe Ui Text(scoped ReadOnlySpan<byte> utf8, Vector4? color = null)
    {
        if (!Visible) return this;
        if (utf8.IsEmpty) return Text(string.Empty, color);
        using var foreground = ImGuiRaii.StyleColor(ImGuiCol.Text, color.GetValueOrDefault(), enable: color.HasValue);
        fixed (byte* start = utf8)
            ImGui.TextUnformatted(start, start + utf8.Length);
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
