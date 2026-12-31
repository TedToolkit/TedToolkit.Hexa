using System.Numerics;

using Hexa.NET.ImGui;

namespace TedToolkit.Hexa.UI;

internal enum ItemKind : byte
{
    Text,
    Button,
    Spacer,
    Editor,
    Slider,
    Container,
    Component,
    CheckBox,
}

internal struct RowItem
{
    public ItemKind Kind;
    public string? Label;
    public Vector4? TextColor;
    public float FontSize;
    public ButtonData Action;
    public TextInputBuilder Editor;
    public TextResponse Edit;
    public int Weight;
    public float Width;
    public LayoutData? Child;
    public Component? View;
    public int? Key;
    public bool Automatic;
    public bool Inline;
    public object? Binding;
    public SliderSpec Range;
    public int Span;
    public Anchor Anchor;
    public Vector2 Position;
    public Vector2 Size;
    public double Numeric;
    public int ValidationPass;
    public bool Disabled;
    public bool Checked;
    public bool Changed;
}

internal static class RowLayout
{
    private const int MinimumEditorFrameWidths = 3;

    internal static Vector2 Place(LayoutData data, Span<RowItem> items, float width, Vector2 gap)
    {
        var style = ImGui.GetStyle();
        var frame = ImGui.GetFrameHeight();
        var hasContent = false;
        var height = 0f;
        var buttonsOnly = true;
        foreach (ref var item in items)
        {
            buttonsOnly &= item.Kind == ItemKind.Button;
            if (item.Kind == ItemKind.Spacer) continue;
            item.Size = item.Kind switch
            {
                ItemKind.Container => Layout.Arrange(item.Child!, width),
                ItemKind.Component => item.View!.Measure(width),
                ItemKind.CheckBox => new(frame + style.ItemInnerSpacing.X + ImGui.CalcTextSize(item.Label!, true).X, frame),
                ItemKind.Text => Layout.MeasureText(in item),
                ItemKind.Editor or ItemKind.Slider => new(MinimumEditorFrameWidths * frame,
                    item.Inline || item.Label!.Length == 0 ? frame : frame + ImGui.GetTextLineHeightWithSpacing()),
                _ => new(Math.Max(item.Width, item.Action.Button.Measure(style.FramePadding.X)), frame),
            };
            if (item.Size == Vector2.Zero) continue;
            if (!float.IsFinite(item.Size.X) || !float.IsFinite(item.Size.Y) || item.Size.X < 0 || item.Size.Y < 0)
                throw new InvalidOperationException("Invalid row item size.");
            hasContent = true;
            if (item.Kind is ItemKind.Editor or ItemKind.Slider)
                item.Weight = 1;
            item.Width = MathF.Ceiling(item.Size.X);
            height = Math.Max(height, item.Size.Y);
        }

        if (data.FollowingButtons > 0 && data.ReservedWidth == 0 && items is [{ Kind: ItemKind.Button }])
        {
            // This group is wider than an empty line. Stack in native submission order.
            ref var next = ref items[0];
            next.Size.X = Math.Min(width, next.Width);
            next.Position = new(width - next.Size.X, data.Extent.Y + gap.Y);
            data.Extent.Y = next.Position.Y + next.Size.Y;
            data.Cursor = new(0, data.Extent.Y + gap.Y);
            data.FollowingButtons--;
            return data.Extent;
        }
        if (buttonsOnly && data.ActionLeft is float left)
            return ContinueActions(data, items, width, gap, left);

        data.ActionLeft = null;
        if (!hasContent) return data.Extent;
        var cursor = data.Cursor;
        var afterSpacer = items is [.., { Kind: ItemKind.Spacer }, { Kind: ItemKind.Button }];
        var reserve = afterSpacer ? data.ReservedWidth : 0;
        data.ReservedWidth = 0;
        var stack = reserve > 0 && reserve + items[^1].Width > width;
        if (!stack) data.FollowingButtons = 0;
        var available = width - reserve;
        var horizontal = Arrange(items, available - cursor.X, gap.X);
        if (!horizontal && cursor.X > 0)
        {
            cursor = new(0, data.Extent.Y + gap.Y);
            horizontal = Arrange(items, available, gap.X);
        }
        if (cursor.X > 0) height = Math.Max(height, data.Extent.Y - cursor.Y);
        foreach (ref var item in items)
        {
            if (item.Kind == ItemKind.Spacer)
            {
                item.Position = cursor;
                if (horizontal) cursor.X += item.Width + gap.X;
                continue;
            }
            if (item.Size == Vector2.Zero) continue;
            item.Size.X = !horizontal && item.Weight > 0 ? width : Math.Min(item.Width, width);
            item.Position = cursor;
            if (horizontal && item.Kind == ItemKind.Text)
                item.Position.Y += MathF.Floor((height - item.Size.Y) / 2);
            data.Extent = Vector2.Max(data.Extent, item.Position + item.Size);
            if (horizontal)
                cursor.X += item.Size.X + gap.X;
            else
                cursor.Y = data.Extent.Y + gap.Y;
        }
        // A single result directly after a spacer pins the first button to
        // the right. Later requests can consume the unused space on its left.
        if (data.OpenPath && afterSpacer)
        {
            if (reserve == 0)
                data.ActionLeft = horizontal ? items[^2].Position.X : 0;
            if (!horizontal)
            {
                ref var button = ref items[^1];
                button.Position.X = (stack ? width : available) - button.Size.X;
                data.Extent.X = Math.Max(data.Extent.X, button.Position.X + button.Size.X);
                if (reserve > 0 && !stack)
                    cursor = new(available + gap.X, button.Position.Y);
            }
        }
        data.Cursor = cursor;
        return data.Extent;
    }

    private static Vector2 ContinueActions(LayoutData data, Span<RowItem> items, float width, Vector2 gap, float left)
    {
        var previous = data.Span[data.Submitted - 1].Position;
        var right = previous.X - gap.X;
        var top = previous.Y;
        foreach (ref var item in items)
        {
            item.Size.X = Math.Min(width, item.Width);
            if (right - item.Size.X < left)
            {
                top = data.Extent.Y + gap.Y;
                left = 0;
                right = width;
            }
            item.Position = new(right - item.Size.X, top);
            right = item.Position.X - gap.X;
            data.Extent.Y = Math.Max(data.Extent.Y, top + item.Size.Y);
        }
        data.ActionLeft = left;
        data.Cursor = new(width + gap.X, top);
        return data.Extent;
    }

    // Reserve minimum editor widths before sharing the rest with spacers.
    internal static bool Arrange(Span<RowItem> items, float available, float gap)
    {
        var free = MathF.Floor(available) - gap * (items.Length - 1);
        long total = 0;
        foreach (ref readonly var item in items)
        {
            if (item.Kind == ItemKind.Container && item.Size == Vector2.Zero)
                free += gap;
            total += item.Weight;
            free -= item.Width;
        }

        if (free < 0)
            return false;

        long cumulative = 0;
        float used = 0;
        foreach (ref var item in items)
        {
            if (item.Weight == 0)
                continue;

            cumulative += item.Weight;
            var boundary = (float)Math.Round((double)free * cumulative / total);
            item.Width += boundary - used;
            used = boundary;
        }

        return true;
    }
}
