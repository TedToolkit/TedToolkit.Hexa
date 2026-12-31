using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI;

public readonly ref partial struct Layout
{
    /// <summary>Lay out the children of a cell horizontally.</summary>
    public Layout Row(float? gap = null, int? key = null, int span = 1, Anchor anchor = default) =>
        Nest(LayoutMode.Row, gap, key, span, anchor);

    /// <summary>Share row width. The generator measures consecutive fixed-caption actions in source order.</summary>
    public void Spacer(int weight = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(weight);
        if (_lease.Get(RowState.Collecting).Mode != LayoutMode.Row)
            throw new InvalidOperationException("Spacers need a row.");
        Append(new RowItem { Kind = ItemKind.Spacer, Weight = weight }, 1, default);
    }

    internal void ReserveButtons(scoped ReadOnlySpan<string> captions)
    {
        var data = _lease.Get(RowState.Collecting);
        var style = ImGui.GetStyle();
        var gap = data.Gap ?? style.ItemSpacing.X;
        var reserve = 0f;
        foreach (var caption in captions)
            reserve += gap + new ButtonBuilder(caption).Measure(style.FramePadding.X);
        data.ReservedWidth = reserve;
        data.FollowingButtons = captions.Length;
    }

    /// <summary>Write back and report the native result on this line.</summary>
    public bool CheckBox(string label, ref bool value) => CheckBox(label).Changed(ref value);

    // Only the branch requesting a result can grow after this pass. An overlay
    // needs all its layers for hit testing. A surface needs its final bounds.
    internal static void Flush(LayoutData source)
    {
        var root = source.Root;
        if (root.EditCount != 0)
            throw new InvalidOperationException("Finish explicit edits with Draw before reading their results.");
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
            root.Origin = ImGui.GetCursorScreenPos();
            root.Scope = LayoutStorage.NextScope();
        }
        else if (width.HasValue && AvailableWidth(width) != root.Width)
            throw new InvalidOperationException("Cannot resize a layout after requesting a result.");

        root.State = RowState.Drawing;
        try
        {
            var size = Arrange(root, root.Width);
            ImGui.SetCursorScreenPos(root.Origin);
            using var id = ImGuiRaii.ID(root.Scope);
            Submit(root, size);
            return size;
        }
        catch
        {
            root.State = RowState.Cancelled;
            throw;
        }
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

/// <summary>Support for compiler-generated row measurement calls.</summary>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public static class RowMeasurement
{
    /// <summary>Measure later captions with the current font without submitting any controls.</summary>
    public static void Spacer(Layout row, int weight, scoped ReadOnlySpan<string> following)
    {
        row.Spacer(weight);
        row.ReserveButtons(following);
    }
}
