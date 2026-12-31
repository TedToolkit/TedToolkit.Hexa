using System.Numerics;
using System.Runtime.CompilerServices;

using Hexa.NET.ImGui;

using TedToolkit.Hexa.Raii;
using WindowScope = TedToolkit.Hexa.UI.Window;

namespace TedToolkit.Hexa.UI;

/// <summary>Immediate controls in the current ImGui context and visible window.</summary>
public readonly ref partial struct Ui
{
    internal const int DefaultTextAreaRows = 3;

    /// <summary>Stateless access to the current native window or cell. Does not open a window.</summary>
    public static Ui Current => default;

    /// <summary>Enter a standard window with the same using pattern as Child, Row and Grid.</summary>
    public static Window Window(string title) => WindowScope.Open(title);

    /// <summary>Enter a closable window and write back the user's close request.</summary>
    public static Window Window(string title, scoped ref bool open) => WindowScope.Open(title, ref open);

    /// <summary>Open a scrolling child in the current window or immediate cell.</summary>
    public Window Child(Vector2 size = default, bool border = false, int? key = null) =>
        WindowScope.OpenChild(size, border, key);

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

    /// <summary>Fits as many equal columns as the minimum width allows.</summary>
    public Layout Grid(float minWidth, float? gap = null) => new(LayoutMode.Grid, gap, minWidth);

    /// <summary>Starts a fixed count of equal columns.</summary>
    public Layout GridColumns(int columns, float? gap = null)
    {
        if (columns <= 0) throw new ArgumentOutOfRangeException(nameof(columns));
        return new(LayoutMode.Grid, gap, columns: columns);
    }

    /// <summary>Records positive column weights for this grid.</summary>
    public Layout GridColumns(scoped ReadOnlySpan<int> weights, float? gap = null)
    {
        if (weights.IsEmpty) throw new ArgumentOutOfRangeException(nameof(weights));
        return new(LayoutMode.Grid, gap, columns: weights.Length, weights: weights);
    }

    /// <summary>Flows items to a new line when the next item would overflow.</summary>
    public Layout Wrap(float? gap = null) => new(LayoutMode.Wrap, gap);

    /// <summary>Layers children within their maximum measured extent.</summary>
    public Layout Stack() => new(LayoutMode.Stack, null);

    /// <summary>Starts a vertical group of automatically measured children.</summary>
    public Layout Vertical(float? gap = null) => new(LayoutMode.Column, gap);

    /// <summary>Starts a locally measured row.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public DeferredRow Row(float? gap = null) => new(gap);

    /// <summary>Groups immediate items with scoped vertical spacing.</summary>
    public ColumnScope Column(float? gap = null) => WindowScope.Hidden ? default : new(gap);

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
