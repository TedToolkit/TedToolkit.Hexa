using System.Numerics;

using Hexa.NET.ImGui;

using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI;

/// <summary>Native button state captured before a tooltip or sibling changes the last item.</summary>
public readonly record struct ButtonResponse(bool Clicked, bool RightClicked, bool Hovered,
    bool Focused, bool Active, Vector2 Min, Vector2 Max);

/// <summary>Optional packed ImGui colors and frame border for one native button.</summary>
public readonly record struct ButtonColors(uint Normal, uint Hovered, uint Active, uint Text, bool Border = false);

/// <summary>Immutable button configuration shared by immediate and deferred controls.</summary>
public readonly record struct ButtonBuilder
{
    private readonly string _label;
    private string? PendingLabel { get; init; }
    private bool Running { get; init; }
    private string Caption => Running && PendingLabel is not null ? PendingLabel : _label;
    private bool IsDisabled { get; init; }
    private string? Hint { get; init; }
    private Vector4? Fill { get; init; }
    private ButtonColors? Palette { get; init; }

    internal ButtonBuilder(string label)
    {
        ArgumentException.ThrowIfNullOrEmpty(label);
        _label = label;
    }

    /// <summary>Disables pointer and keyboard activation.</summary>
    public ButtonBuilder Disabled(bool disabled = true) => this with { IsDisabled = disabled || Running };

    /// <summary>Sets literal help text for hover or keyboard focus.</summary>
    public ButtonBuilder Tooltip(string text) => this with { Hint = text };

    /// <summary>Overrides only the idle background of this native button.</summary>
    public ButtonBuilder Background(Vector4 color) => this with { Fill = color };

    /// <summary>Apply an explicit palette during this button's submission.</summary>
    public ButtonBuilder Colors(ButtonColors colors) => this with { Palette = colors, Fill = null };

    /// <summary>Show this caption while the associated asynchronous action runs.</summary>
    public ButtonBuilder BusyText(string text)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);
        return this with { PendingLabel = text };
    }

    internal ButtonBuilder For(AsyncAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        return action.IsRunning ? this with { Running = true, IsDisabled = true } : this;
    }

    /// <summary>Invoke a cached synchronous handler on native activation.</summary>
    public Ui OnClick(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (Clicked()) action();
        return Ui.Current;
    }

    /// <summary>Submit a disabled button while its action is running.</summary>
    public Ui OnClick(AsyncAction action)
    {
        if (For(action).Clicked()) action.Execute();
        return Ui.Current;
    }

    /// <summary>Submits once and discards the result.</summary>
    public Ui Draw()
    {
        Response();
        return Ui.Current;
    }

    /// <summary>Submits once and returns native activation, including keyboard activation.</summary>
    public bool Clicked() => Response().Clicked;

    /// <summary>Submits once and captures the complete response.</summary>
    public ButtonResponse Response() => Submit(0);

    internal float Measure(float padding) =>
        MathF.Max(1, MathF.Ceiling(ImGui.CalcTextSize(Caption, true).X + 2 * padding));

    internal ButtonResponse Submit(float width)
    {
        if (Window.Hidden) return default;
        ButtonResponse result;
        using (ImGuiRaii.Disabled(enable: IsDisabled))
        {
            var colors = Palette.GetValueOrDefault();
            using var border = ImGuiRaii.StyleVar(ImGuiStyleVar.FrameBorderSize, 1f, enable: colors.Border);
            using var normal = ImGuiRaii.StyleColor(ImGuiCol.Button, colors.Normal, enable: Palette.HasValue);
            using var hover = ImGuiRaii.StyleColor(ImGuiCol.ButtonHovered, colors.Hovered, enable: Palette.HasValue);
            using var active = ImGuiRaii.StyleColor(ImGuiCol.ButtonActive, colors.Active, enable: Palette.HasValue);
            using var text = ImGuiRaii.StyleColor(ImGuiCol.Text, colors.Text, enable: Palette.HasValue);
            using var background = ImGuiRaii.StyleColor(ImGuiCol.Button, Fill.GetValueOrDefault(), enable: Fill.HasValue);
            using var identity = ImGuiRaii.ID(_label, enable: Running && PendingLabel is not null);
            var clicked = ImGui.Button(Caption, new Vector2(width, 0));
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
