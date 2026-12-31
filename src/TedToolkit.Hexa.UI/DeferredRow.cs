using System.Numerics;

namespace TedToolkit.Hexa.UI;

/// <summary>Collects a single line of items before submitting them to the current ImGui window.</summary>
public readonly ref partial struct DeferredRow
{
    private readonly LayoutLease _lease;
    private Layout Content => _lease.Data is null ? default : new(_lease.Get(RowState.Collecting));

    /// <summary>Submit remaining controls once.</summary>
    public void Dispose()
    {
        if (_lease.Data is not null) new Layout(_lease.Current()).Dispose();
    }

    /// <summary>Discard controls that have not yet been submitted.</summary>
    public void Cancel() => Content.Cancel();

    /// <summary>Submit up to this checkbox and return whether it changed.</summary>
    public bool CheckBox(string label, ref bool value) => Content.CheckBox(label, ref value);

    /// <summary>Configure a slider in this row.</summary>
    public LayoutSlider Slider(string label) => Content.Slider(label);

    /// <summary>Configure a text editor in this row.</summary>
    public LayoutTextInput TextInput(string label) => Content.TextInput(label);

    /// <summary>Nest a wrapping group.</summary>
    public Layout Wrap(float? gap = null) => Content.Wrap(gap);

    /// <summary>Nest a stack of layers.</summary>
    public Layout Stack() => Content.Stack();

    /// <summary>Nest an equal-column grid.</summary>
    public Layout GridColumns(int columns, float? gap = null) => Content.GridColumns(columns, gap);

    /// <summary>Pass this row to a function accepting any layout.</summary>
    public static implicit operator Layout(DeferredRow row) => row.Content;

    /// <summary>Uses the current host spacing.</summary>
    public DeferredRow() : this(null) { }

    /// <summary>Uses the host spacing unless an explicit gap is supplied.</summary>
    public DeferredRow(float? gap) => _lease = Window.Hidden ? default : LayoutStorage.Rent(LayoutMode.Row, LayoutGap.Validate(gap));

    /// <summary>Records unformatted single-line text.</summary>
    public Layout Text(string text, Vector4? color = null) => Content.Text(text, color: color);

    /// <summary>Share remaining width. Use OnClick for a group of trailing actions in source order.</summary>
    public Layout Spacer(int weight = 1) => Content.Spacer(weight);

    /// <summary>Declare a button. Call Clicked() to test it in place.</summary>
    public RowButton Button(string label) => Content.Button(label);

    /// <summary>Queues a flexible single-line input with a hidden ## ID and a value snapshot.</summary>
    public RowInput Edit(TextInputBuilder editor, string value) => new(QueueInput(editor, value));

    private ItemSlot QueueInput(TextInputBuilder editor, string value)
    {
        editor.Validate(value, true);
        return Content.Append(new RowItem { Kind = ItemKind.Editor, Editor = editor, Label = value, Weight = 1, Inline = true }, 1, default);
    }

    /// <summary>Measures and submits the row once, stacking items if the row is too narrow.</summary>
    public void Draw(float? width = null) => Content.Draw(width);

    /// <summary>Return a measured cell for a reusable layout function.</summary>
    public Layout Cell(int? key = null) => Content.Cell(key: key);

    /// <summary>Configure a checkbox before calling Changed(ref value).</summary>
    public LayoutCheck CheckBox(string label) => Content.CheckBox(label);

    internal static void ValidateLabel(string label)
    {
        ArgumentNullException.ThrowIfNull(label);
        if (label.AsSpan().IndexOfAny('\0', '\r', '\n') >= 0)
            throw new ArgumentException("Expected a single line without embedded NUL.", nameof(label));
    }
}
