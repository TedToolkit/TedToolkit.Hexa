using System.Numerics;
using System.Runtime.CompilerServices;

using Hexa.NET.ImGui;

using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI;

/// <summary>Immediate controls in the current ImGui context and visible window.</summary>
public readonly ref partial struct Ui
{
    private const int DefaultTextAreaRows = 3;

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
    public ColumnScope Column(float? gap = null) => new(gap);

    /// <summary>Creates an immediate button. Use ### for a stable hidden ID.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ButtonBuilder Button(string label) => new(label);

    /// <summary>Draws literal, unformatted text.</summary>
    public void Text(string text, Vector4? color = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        using var foreground = ImGuiRaii.StyleColor(ImGuiCol.Text, color.GetValueOrDefault(), enable: color.HasValue);
        ImGui.TextUnformatted(text);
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
    public ImGuiRaii.IDDisposable0 Key(int key) => ImGuiRaii.ID(key);

    /// <summary>Scopes child identities to a stable application key.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ImGuiRaii.IDDisposable0 Key(string key) => ImGuiRaii.ID(key);

    /// <summary>Enumerates visible fixed-pitch rows. Include spacing in the pitch.</summary>
    public VisibleRows VisibleRows(int count, float rowHeight) => new(count, rowHeight);
}
