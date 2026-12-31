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
    private enum Variant : byte { Normal, Primary, Ghost, Danger }

    private readonly string _label;
    private Variant Style { get; init; }
    private bool IsDisabled { get; init; }
    private string? Hint { get; init; }

    internal ButtonBuilder(string label)
    {
        ArgumentException.ThrowIfNullOrEmpty(label);
        _label = label;
    }

    /// <summary>Emphasizes this action with the theme accent.</summary>
    public ButtonBuilder Primary() => this with { Style = Variant.Primary };

    /// <summary>Removes the idle background.</summary>
    public ButtonBuilder Ghost() => this with { Style = Variant.Ghost };

    /// <summary>Uses a destructive action color.</summary>
    public ButtonBuilder Danger() => this with { Style = Variant.Danger };

    /// <summary>Disables pointer and keyboard activation.</summary>
    public ButtonBuilder Disabled(bool disabled = true) => this with { IsDisabled = disabled };

    /// <summary>Sets literal help text for hover or keyboard focus.</summary>
    public ButtonBuilder Tooltip(string text) => this with { Hint = text };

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
        var colors = ImGui.GetStyle().Colors;
        var background = Style switch
        {
            Variant.Primary => colors[(int)ImGuiCol.ButtonActive],
            Variant.Danger => new Vector4(0.74f, 0.14f, 0.18f, 1),
            _ => Vector4.Zero,
        };
        using (ImGuiRaii.Disabled(disabled: IsDisabled, enable: IsDisabled))
        using (ImGuiRaii.StyleColor(ImGuiCol.Button, background, enable: Style != Variant.Normal))
        using (ImGuiRaii.StyleColor(ImGuiCol.ButtonHovered, new Vector4(0.88f, 0.2f, 0.24f, 1),
                   enable: Style == Variant.Danger))
        using (ImGuiRaii.StyleColor(ImGuiCol.ButtonActive, new Vector4(0.59f, 0.11f, 0.15f, 1),
                   enable: Style == Variant.Danger))
        {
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
