using System.Numerics;

namespace TedToolkit.Hexa.UI;

internal enum ItemKind : byte
{
    Text,
    Button,
    Spacer,
}

internal struct RowItem
{
    public ItemKind Kind;
    public string? Label;
    public bool Disabled;
    public int Weight;
    public float Width;
    public bool Clicked;
    public Vector2 Min;
    public Vector2 Max;
}

internal static class RowLayout
{
    // Return false for vertical fallback. Only spacers have nonzero weights.
    internal static bool Arrange(Span<RowItem> items, float available, float gap)
    {
        var free = MathF.Floor(available) - gap * (items.Length - 1);
        long total = 0;
        foreach (ref readonly var item in items)
        {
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
            item.Width = boundary - used;
            used = boundary;
        }

        return true;
    }
}
