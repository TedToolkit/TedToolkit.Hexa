using System.Numerics;

using Hexa.NET.ImGui;

using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI;

/// <summary>Native button state captured before a tooltip or sibling changes the last item.</summary>
public readonly record struct ButtonResponse(bool Clicked, bool RightClicked, bool Hovered,
    bool Focused, bool Active, Vector2 Min, Vector2 Max);

/// <summary>Immutable button configuration shared by immediate and deferred controls.</summary>
public readonly record struct ButtonBuilder
{
    private readonly string _label;
    private bool IsDisabled { get; init; }
    private string? Hint { get; init; }
    private Vector4? Fill { get; init; }

    internal ButtonBuilder(string label)
    {
        ArgumentException.ThrowIfNullOrEmpty(label);
        _label = label;
    }

    /// <summary>Disables pointer and keyboard activation.</summary>
    public ButtonBuilder Disabled(bool disabled = true) => this with { IsDisabled = disabled };

    /// <summary>Sets literal help text for hover or keyboard focus.</summary>
    public ButtonBuilder Tooltip(string text) => this with { Hint = text };

    /// <summary>Overrides only the idle background of this native button.</summary>
    public ButtonBuilder Background(Vector4 color) => this with { Fill = color };

    /// <summary>Submits once and discards the result.</summary>
    public void Draw() => _ = Response();

    /// <summary>Submits once and returns native activation, including keyboard activation.</summary>
    public bool Clicked() => Response().Clicked;

    /// <summary>Submits once and captures the complete response.</summary>
    public ButtonResponse Response() => Submit(0);

    internal float Measure(float padding) =>
        MathF.Max(1, MathF.Ceiling(ImGui.CalcTextSize(_label, true).X + 2 * padding));

    internal ButtonResponse Submit(float width)
    {
        ButtonResponse result;
        using (ImGuiRaii.Disabled(enable: IsDisabled))
        {
            using var background = ImGuiRaii.StyleColor(ImGuiCol.Button, Fill.GetValueOrDefault(), enable: Fill.HasValue);
            var clicked = ImGui.Button(_label, new Vector2(width, 0));
            result = new ButtonResponse(clicked, !IsDisabled && ImGui.IsItemClicked(ImGuiMouseButton.Right),
                ImGui.IsItemHovered(), ImGui.IsItemFocused(), ImGui.IsItemActive(),
                ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        }

        if (Hint is not null && (result.Focused || ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)))
        {
            using var tooltip = ImGuiRaii.Tooltip();
            if (tooltip)
                ImGui.TextUnformatted(Hint);
        }

        return result;
    }
}
