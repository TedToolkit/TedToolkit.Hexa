using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI;

public readonly ref partial struct Layout
{
    /// <summary>Share row width. Use OnClick for a group of trailing actions in source order.</summary>
    public Layout Spacer(int weight = 1)
    {
        if (_lease.Data is null) return this;
        if (weight <= 0) throw new ArgumentOutOfRangeException(nameof(weight));
        if (_lease.Get(RowState.Collecting).Mode != LayoutMode.Row)
            throw new InvalidOperationException("Spacers need a row.");
        Append(new RowItem { Kind = ItemKind.Spacer, Weight = weight }, 1, default);
        return this;
    }

    /// <summary>Write back and report the native result on this line.</summary>
    public bool CheckBox(string label, ref bool value) => CheckBox(label).Changed(ref value);

    // Only the branch requesting a result can grow after this pass. An overlay
    // needs all its layers for hit testing. A surface needs its final bounds.
    internal static void Flush(LayoutData source)
    {
        var root = source.Root;
        if (root.EditCount != 0)
            throw new InvalidOperationException("Finish explicit edits with Submit before reading their results.");
        LayoutData? seal = null;
        for (var node = source; node != null; node = node.Parent)
        {
            if (node.Parent is { } parent && parent.Span[^1].Child != node)
                throw new InvalidOperationException("Read an interaction before starting the next sibling or after closing the root.");
            if (node.Mode == LayoutMode.Stack || node.Surface is not null)
                seal = node;
        }

        for (var node = source; node != null; node = node.Parent)
            node.OpenPath = true;
        Present(root, null);
        root.State = RowState.Collecting;
        if (seal is not null)
        {
            for (var node = source; node != null; node = node.Parent)
            {
                node.OpenPath = false;
                if (node == seal) break;
            }
        }
    }

    private static Vector2 Present(LayoutData root, float? width)
    {
        if (!root.Pending)
            return root.Extent;

        if (root.Width == 0)
        {
            root.Width = AvailableWidth(width);
            root.Origin = LayoutStorage.ActiveContext.CurrentWindow.DC.CursorPos;
            root.Scope = LayoutStorage.NextLayoutScope();
        }
        else if (width.HasValue && AvailableWidth(width) != root.Width)
            throw new InvalidOperationException("Cannot resize a layout after requesting a result.");

        // Reserve once per submission so a first press has no allocation cost.
        if (root.EventCount > 0)
            (root.Callbacks ??= []).EnsureCapacity(root.EventCount);
        root.State = RowState.Drawing;
        try
        {
            if (root.Mode == LayoutMode.Row && !root.HasNonButton && !root.OpenPath &&
                root.Submitted == 0 && root.Surface is null && TrySubmitButtonRow(root))
                return root.Extent;

            var size = Arrange(root, root.Width);
            ImGui.SetCursorScreenPos(root.Origin);
            using var id = ImGuiRaii.ID(root.Scope);
            Submit(root, size, root.Origin);
            return size;
        }
        catch
        {
            root.State = RowState.Cancelled;
            root.Callbacks?.Clear();
            throw;
        }
    }

    // A complete, flat row needs only one measurement pass and one submission pass.
    // No item is submitted until the whole row is known to fit.
    private static bool TrySubmitButtonRow(LayoutData root)
    {
        var items = root.Span;
        var context = LayoutStorage.ActiveContext;
        ref var style = ref context.Style;
        root.Measurements.Prepare(root, context);
        var gap = root.HorizontalGap ?? style.ItemSpacing.X;
        var padding = style.FramePadding.X;
        var height = context.FontSize + 2 * style.FramePadding.Y;
        var remaining = root.Width - gap * (items.Length - 1);
        for (var i = 0; i < items.Length; i++)
        {
            ref var item = ref items[i];
            var width = MathF.Ceiling(root.Measurements.ButtonWidth(i, in item, padding));
            remaining -= width;
            if (!(remaining >= 0)) return false;
            item.Size = new(width, height);
        }

        var x = RowLayout.Offset(root.Alignment, remaining);
        using var scope = ImGuiRaii.ID(root.Scope);
        using var group = ImGuiRaii.Group();
        for (var i = 0; i < items.Length; i++)
        {
            ref var item = ref items[i];
            item.Position = new(x, 0);
            ImGui.SetCursorScreenPos(root.Origin + item.Position);
            using var id = ImGuiRaii.ID(i);
            SubmitButton(root, i, ref item.Action, item.Size.X);
            x += item.Size.X + gap;
        }

        root.Extent = items[^1].Position + items[^1].Size;
        root.Submitted = items.Length;
        root.Pending = false;
        return true;
    }

    // A function can ask for an edit, then add more controls in the same
    // cell. Preserve the original origin and extend only the last open child.
    private static void GrowChild(LayoutData data, float width, Vector2 gap)
    {
        ref var item = ref data.Span[data.Submitted - 1];
        var limit = data.Mode == LayoutMode.Grid ? item.Size.X : MathF.Max(1, width - item.Position.X);
        var size = Arrange(item.Child!, limit);
        if (data.Mode == LayoutMode.Grid)
            size.X = limit;
        item.Size = size;
        data.Extent = Vector2.Max(data.Extent, item.Position + size);
        if (data.Mode == LayoutMode.Column)
            data.Cursor.Y = data.Extent.Y + gap.Y;
        else if (data.Mode is LayoutMode.Wrap or LayoutMode.Row)
            data.Cursor.X = item.Position.X + size.X + gap.X;
    }
}
