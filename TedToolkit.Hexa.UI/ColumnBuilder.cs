using System.Numerics;

using Hexa.NET.ImGui;

using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI;

/// <summary>Configures an immediate, vertically stacked group.</summary>
public readonly record struct ColumnBuilder
{
    private readonly float? _gap;

    private ColumnBuilder(float gap) => _gap = gap;

    /// <summary>Overrides vertical spacing for this group.</summary>
    public ColumnBuilder Gap(float gap)
    {
        if (!float.IsFinite(gap) || gap < 0)
            throw new ArgumentOutOfRangeException(nameof(gap));
        return new(gap);
    }

    /// <summary>Begins an immediate group. Dispose with using.</summary>
    public ColumnScope Begin() => new(_gap);
}

/// <summary>Restores spacing and closes the native group on scope exit.</summary>
public readonly ref struct ColumnScope
{
    private readonly ImGuiRaii.GroupDisposable0 _group;
    private readonly ImGuiRaii.StyleVarDisposable1 _spacing;

    internal ColumnScope(float? gap)
    {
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
