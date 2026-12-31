using System.Numerics;

using Hexa.NET.ImGui;

using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI;

/// <summary>Collects a single line of items before submitting them to the current ImGui window.</summary>
public readonly ref partial struct DeferredRow
{
    private const int MinimumEditorFrameWidths = 3;
    private readonly LayoutLease _lease;

    /// <summary>Uses the current host spacing.</summary>
    public DeferredRow() : this(null) { }

    /// <summary>Uses the host spacing unless an explicit gap is supplied.</summary>
    public DeferredRow(float? gap) => _lease = LayoutStorage.Rent(LayoutMode.Row, LayoutGap.Validate(gap));

    /// <summary>Records unformatted single-line text.</summary>
    public void Text(string text, Vector4? color = null)
    {
        ValidateLabel(text);
        Append(new RowItem { Kind = ItemKind.Text, Label = text, TextColor = color });
    }

    /// <summary>Shares the remaining horizontal space in proportion to positive weights.</summary>
    public void Spacer(int weight = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(weight);
        Append(new RowItem { Kind = ItemKind.Spacer, Weight = weight });
    }

    /// <summary>Records a native button. Use a stable ### suffix for a changing caption.</summary>
    /// <returns>A borrowed result readable after <see cref="Draw"/> completes.</returns>
    public RowButton Button(string label)
    {
        ValidateLabel(label);
        var slot = Append(new RowItem { Kind = ItemKind.Button, Action = new() { Button = new(label) } });
        return new RowButton(slot);
    }

    /// <summary>Queues a flexible single-line input with a hidden ## ID and a value snapshot.</summary>
    public RowInput Edit(TextInputBuilder editor, string value)
    {
        editor.Validate(value, true);
        var slot = Append(new RowItem { Kind = ItemKind.Editor, Editor = editor, Label = value, Weight = 1 });
        return new RowInput(slot);
    }

    /// <summary>Measures and submits the row once, stacking items if the row is too narrow.</summary>
    public void Draw(float? width = null) => Draw(default(Edits.None), width);

    /// <summary>Submit the row, apply edits and notify nested components.</summary>
    public void Draw<T>(scoped T edits, float? width = null) where T : ILayoutEdits, allows ref struct
    {
        var data = _lease.Get(RowState.Collecting);
        Edits.Validate(data, edits);
        var available = Layout.AvailableWidth(width);
        data.State = RowState.Drawing;
        if (data.Items.Count > 0)
            Submit(data.Span, data.Gap, available);
        data.State = RowState.Complete;
        edits.Apply();
        if (data.HasComponents)
            Layout.Notify(data);
    }

    private static void Submit(Span<RowItem> items, float? gap, float width)
    {
        var style = ImGui.GetStyle();
        var spacing = gap.HasValue ? new Vector2(gap.Value) : style.ItemSpacing;
        var hasContent = false;
        foreach (ref var item in items)
        {
            if (item.Kind == ItemKind.Spacer)
                continue;

            if (item.Kind == ItemKind.Container)
            {
                item.Size = Layout.Arrange(item.Child!, width);
                if (item.Size == Vector2.Zero) continue;
            }
            hasContent = true;
            item.Width = item.Kind switch
            {
                ItemKind.Container => item.Size.X,
                ItemKind.CheckBox => ImGui.GetFrameHeight() + style.ItemInnerSpacing.X + ImGui.CalcTextSize(item.Label!, true).X,
                ItemKind.Button => item.Action.Button.Measure(style.FramePadding.X),
                ItemKind.Editor => MathF.Ceiling(ImGui.GetFrameHeight() * MinimumEditorFrameWidths),
                _ => ImGui.CalcTextSize(item.Label!).X,
            };
        }

        if (!hasContent)
            return;

        var horizontal = RowLayout.Arrange(items, width, spacing.X);
        using var group = ImGuiRaii.Group();
        using var unwrapped = ImGuiRaii.TextWrapPos(-1);
        using var itemSpacing = ImGuiRaii.StyleVar(ImGuiStyleVar.ItemSpacing, spacing, enable: gap.HasValue);
        var first = true;
        foreach (ref var item in items)
        {
            if ((!horizontal && item.Kind == ItemKind.Spacer) || (item.Kind == ItemKind.Container && item.Size == Vector2.Zero))
                continue;

            if (horizontal && !first)
                ImGui.SameLine();
            first = false;
            switch (item.Kind)
            {
                case ItemKind.Container:
                    using (ImGuiRaii.ID(item.Key!.Value))
                        Layout.Submit(item.Child!, item.Size);
                    break;
                case ItemKind.CheckBox:
                    using (ImGuiRaii.Disabled(enable: item.Disabled))
                        item.Changed = ImGui.Checkbox(item.Label!, ref item.Checked);
                    break;
                case ItemKind.Spacer:
                    ImGui.Dummy(new Vector2(item.Width, 0));
                    break;
                case ItemKind.Text:
                    ImGui.AlignTextToFramePadding();
                    new Ui().Text(item.Label!, item.TextColor);
                    break;
                case ItemKind.Button:
                    item.Action.Activation = item.Action.Button.Submit(item.Width);
                    break;
                case ItemKind.Editor:
                    item.Edit = item.Editor.Submit(item.Label!, horizontal ? item.Width : MathF.Max(1, width));
                    item.Changed = item.Edit.Changed;
                    break;
            }
        }
    }

    internal static void ValidateLabel(string label)
    {
        ArgumentNullException.ThrowIfNull(label);
        if (label.AsSpan().IndexOfAny('\0', '\r', '\n') >= 0)
            throw new ArgumentException("Expected a single line without embedded NUL.", nameof(label));
    }

    private ItemSlot Append(RowItem item)
    {
        var items = _lease.Get(RowState.Collecting).Items;
        items.Add(item);
        return new ItemSlot(_lease, items.Count - 1);
    }
}
