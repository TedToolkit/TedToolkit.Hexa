using System.Numerics;

using Hexa.NET.ImGui;

namespace TedToolkit.Hexa.UI.Themes;

/// <summary>Card surfaces use the host style and the actual measured bounds.</summary>
public static class CardSurface
{
    private static readonly LayoutSurface Panel = new CardPanel();

    /// <summary>Add padding, a subtle lower shadow and rounded background to this container.</summary>
    public static void AsCard(this Layout content) => content.Surface(Panel);

    /// <summary>Add a vertical card and declare its children directly.</summary>
    public static Layout Card(this Layout parent, int span = 1, float? gap = null)
    {
        var card = parent.Column(gap: gap, span: span);
        card.AsCard();
        return card;
    }

    private sealed class CardPanel : LayoutSurface
    {
        public override Vector2 Padding => new(ImGui.GetStyle().FramePadding.X + ImGui.GetStyle().ChildBorderSize);

        public override void Paint(Vector2 origin, Vector2 size)
        {
            var list = ImGui.GetWindowDrawList();
            var style = ImGui.GetStyle();
            var radius = style.ChildRounding;
            var shadow = MathF.Min(size.Y, MathF.Ceiling(style.FramePadding.Y / 2));
            var lower = origin + size;
            var face = lower - new Vector2(0, shadow);
            list.AddRectFilled(origin + new Vector2(0, shadow), lower, ImGui.GetColorU32(ImGuiCol.BorderShadow), radius);
            var edge = MathF.Min(style.ChildBorderSize, Math.Min(size.X, face.Y - origin.Y) / 2);
            if (edge > 0)
                list.AddRectFilled(origin, face, ImGui.GetColorU32(ImGuiCol.Border), radius);
            var inset = new Vector2(edge);
            list.AddRectFilled(origin + inset, face - inset, ImGui.GetColorU32(ImGuiCol.ChildBg), Math.Max(0, radius - edge));
        }
    }
}
