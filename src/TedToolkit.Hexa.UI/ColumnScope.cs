using System.Numerics;

using Hexa.NET.ImGui;

using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI;

internal static class LayoutGap
{
    internal static float? Validate(float? gap)
    {
        if (gap is not { } value)
            return null;
        if (!float.IsFinite(value) || value < 0)
            throw new ArgumentOutOfRangeException(nameof(gap));
        return MathF.Round(value);
    }
}

/// <summary>Restores spacing and closes the native group on scope exit.</summary>
public readonly ref struct ColumnScope
{
    private readonly ImGuiRaii.GroupDisposable0 _group;
    private readonly ImGuiRaii.StyleVarDisposable1 _spacing;

    internal ColumnScope(float? gap)
    {
        gap = LayoutGap.Validate(gap);
        var spacing = ImGui.GetStyle().ItemSpacing;
        _group = ImGuiRaii.Group();
        _spacing = ImGuiRaii.StyleVar(ImGuiStyleVar.ItemSpacing,
            new Vector2(spacing.X, gap ?? spacing.Y), enable: gap.HasValue);
    }

    /// <summary>Unwinds both scopes in reverse order.</summary>
    public void Dispose()
    {
        _spacing.Dispose();
        _group.Dispose();
    }
}
