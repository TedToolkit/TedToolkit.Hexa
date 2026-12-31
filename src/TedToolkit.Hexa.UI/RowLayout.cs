using System.Numerics;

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
