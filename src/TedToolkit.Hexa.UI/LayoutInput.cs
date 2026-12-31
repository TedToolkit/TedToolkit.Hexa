namespace TedToolkit.Hexa.UI;

public readonly ref partial struct Layout
{
    /// <summary>Queues a flexible single-line input with a hidden ## ID and a value snapshot.</summary>
    public RowInput Edit(TextInputBuilder editor, string value) => new(QueueInput(editor, value));

    private ItemSlot QueueInput(TextInputBuilder editor, string value)
    {
        if (_lease.Data is null) return default;
        if (_lease.Get(RowState.Collecting).Mode != LayoutMode.Row)
            throw new InvalidOperationException("An inline editor needs a row.");
        editor.Validate(value, true);
        return Append(new RowItem { Kind = ItemKind.Editor, Editor = editor, Label = value, Weight = 1, Inline = true }, 1, default);
    }

    private static void ValidateLabel(string label)
    {
        ArgumentNullException.ThrowIfNull(label);
        if (label.AsSpan().IndexOfAny('\0', '\r', '\n') >= 0)
            throw new ArgumentException("Expected a single line without embedded NUL.", nameof(label));
    }
}
