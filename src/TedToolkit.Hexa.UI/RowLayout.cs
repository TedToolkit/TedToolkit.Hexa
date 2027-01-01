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
    public bool HasCallback;
}

internal static class RowLayout
{
    private const int MinimumEditorFrameWidths = 3;

    internal static Vector2 Place(LayoutData data, Span<RowItem> items, float width, Vector2 gap, ImGuiStylePtr style)
    {
        var frame = ImGui.GetFrameHeight();
        var hasContent = false;
        var height = 0f;
        var buttonsOnly = true;
        var free = MathF.Floor(width - data.Cursor.X) - gap.X * (items.Length - 1);
        var index = data.Submitted;
        foreach (ref var item in items)
        {
            var slot = index++;
            buttonsOnly &= item.Kind == ItemKind.Button;
            if (item.Kind == ItemKind.Spacer) continue;
            item.Size = item.Kind switch
            {
                ItemKind.Container => Layout.Arrange(item.Child!, width),
                ItemKind.Component => item.View!.Measure(width),
                ItemKind.CheckBox => new(frame + style.ItemInnerSpacing.X + data.Measurements.Measure(slot, item.Label!, true).X, frame),
                ItemKind.Text => data.Measurements.Literal(slot, in item),
                ItemKind.Editor or ItemKind.Slider => new(MinimumEditorFrameWidths * frame,
                    item.Inline || item.Label!.Length == 0 ? frame : frame + ImGui.GetTextLineHeightWithSpacing()),
                _ => new(data.Measurements.ButtonWidth(slot, in item, style.FramePadding.X), frame),
            };
            if (item.Size == Vector2.Zero) continue;
            if (!float.IsFinite(item.Size.X) || !float.IsFinite(item.Size.Y) || item.Size.X < 0 || item.Size.Y < 0)
                throw new InvalidOperationException("Invalid row item size.");
            hasContent = true;
            if (item.Kind is ItemKind.Editor or ItemKind.Slider)
                item.Weight = 1;
            item.Width = MathF.Ceiling(item.Size.X);
            height = Math.Max(height, item.Size.Y);
            free -= item.Width;
        }

        if (buttonsOnly && data.ActionLeft is float left)
            return ContinueActions(data, items, width, gap, left);

        data.ActionLeft = null;
        if (!hasContent) return data.Extent;
        var cursor = data.Cursor;
        var unused = free;
        var horizontal = buttonsOnly ? free >= 0 : Arrange(items, width - cursor.X, gap.X, out unused);
        if (!horizontal && cursor.X > 0)
        {
            cursor = new(0, data.Extent.Y + gap.Y);
            horizontal = Arrange(items, width, gap.X, out unused);
        }
        if (cursor.X > 0) height = Math.Max(height, data.Extent.Y - cursor.Y);
        if (horizontal && unused > 0)
            cursor.X += Offset(data.Alignment, unused);
        var alignRight = false;
        for (var i = 0; i < items.Length; i++)
        {
            ref var item = ref items[i];
            if (item.Kind == ItemKind.Spacer)
            {
                item.Position = cursor;
                if (horizontal) cursor.X += item.Width + gap.X;
                else
                {
                    // Keep a trailing group together below the title whenever it fits.
                    var tail = items[(i + 1)..];
                    alignRight = true;
                    if (tail.Length > 1 && Arrange(tail, width, gap.X, out _))
                    {
                        horizontal = true;
                        cursor.X = width - gap.X * (tail.Length - 1);
                        height = 0;
                        foreach (ref readonly var next in tail)
                        {
                            cursor.X -= next.Width;
                            height = Math.Max(height, next.Size.Y);
                        }
                    }
                }
                continue;
            }
            if (item.Size == Vector2.Zero) continue;
            item.Size.X = !horizontal && item.Weight > 0 ? width : Math.Min(item.Width, width);
            item.Position = cursor;
            if (!horizontal && alignRight) item.Position.X = width - item.Size.X;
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
        if (data.OpenPath && items is [.., { Kind: ItemKind.Spacer }, { Kind: ItemKind.Button }])
            data.ActionLeft = horizontal ? items[^2].Position.X : 0;
        data.Cursor = cursor;
        return data.Extent;
    }

    internal static float Offset(Alignment alignment, float unused) => alignment switch
    {
        Alignment.Center => MathF.Floor(unused / 2),
        Alignment.End => unused,
        _ => 0,
    };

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
    private static bool Arrange(Span<RowItem> items, float available, float gap, out float unused)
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

        unused = total == 0 ? free : 0;
        if (free < 0)
            return false;
        if (total == 0)
            return true;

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
