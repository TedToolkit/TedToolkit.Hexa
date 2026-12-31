using System.Numerics;
using System.Runtime.CompilerServices;

using Hexa.NET.ImGui;

using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI;

/// <summary>Native button state captured before a tooltip or sibling changes the last item.</summary>
public readonly record struct ButtonResponse(bool Clicked, bool RightClicked, bool Hovered,
    bool Focused, bool Active, Vector2 Min, Vector2 Max);

/// <summary>Optional packed ImGui colors and frame border for one native button.</summary>
public readonly record struct ButtonColors(uint Normal, uint Hovered, uint Active, uint Text, bool Border = false);

/// <summary>Immutable button configuration shared by immediate and deferred controls.</summary>
public struct ButtonBuilder
{
    private readonly string _label;
    internal string? PendingLabel;
    internal string? Hint;
    private ButtonColors _colors;
    private bool _palette;
    private bool _background;
    internal bool Running;
    internal bool DisabledByCaller;

    private readonly string Caption(bool running) => running && PendingLabel is not null ? PendingLabel : _label;

    internal ButtonBuilder(string label)
    {
        ArgumentException.ThrowIfNullOrEmpty(label);
        _label = label;
    }

    /// <summary>Disables pointer and keyboard activation.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly ButtonBuilder Disabled(bool disabled = true) => this with { DisabledByCaller = disabled };

    /// <summary>Sets literal help text for hover or keyboard focus.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly ButtonBuilder Tooltip(string text) => this with { Hint = text };

    /// <summary>Overrides only the idle background of this native button.</summary>
    public readonly ButtonBuilder Background(in Vector4 color)
    {
        var button = this;
        button.SetBackground(in color);
        return button;
    }

    internal void SetBackground(in Vector4 color)
    {
        _colors = _colors with { Normal = ImGui.ColorConvertFloat4ToU32(color) };
        _background = true;
    }

    /// <summary>Apply an explicit palette during this button's submission.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly ButtonBuilder Colors(in ButtonColors colors) =>
        this with { _colors = colors, _palette = true, _background = true };

    internal void SetColors(in ButtonColors colors)
    {
        _colors = colors;
        _palette = _background = true;
    }

    /// <summary>Show this caption while the associated asynchronous action runs.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly ButtonBuilder BusyText(string text)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);
        return this with { PendingLabel = text };
    }

    /// <summary>Invoke a cached synchronous handler on native activation.</summary>
    public readonly Ui OnClick(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (Clicked()) action();
        return Ui.Current;
    }

    /// <summary>Submit a disabled button while its action is running.</summary>
    public readonly Ui OnClick(AsyncAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (Submit(0, action.IsRunning).Clicked) action.Execute();
        return Ui.Current;
    }

    /// <summary>Submits once and discards the result.</summary>
    public readonly Ui Draw()
    {
        Response();
        return Ui.Current;
    }

    /// <summary>Submits once and returns native activation, including keyboard activation.</summary>
    public readonly bool Clicked() => Response().Clicked;

    /// <summary>Submits once and captures the complete response.</summary>
    public readonly ButtonResponse Response() => Submit(0);

    internal readonly float Measure(float padding) =>
        MathF.Max(1, MathF.Ceiling(ImGui.CalcTextSize(Caption(Running), true).X + 2 * padding));

    internal readonly ButtonResponse Submit(float width, bool running = false)
    {
        if (WindowScope.Hidden) return default;
        running |= Running;
        var disabled = DisabledByCaller || running;
        ButtonResponse result;
        using (ImGuiRaii.Disabled(enable: disabled))
        {
            ref readonly var colors = ref _colors;
            using var border = ImGuiRaii.StyleVar(ImGuiStyleVar.FrameBorderSize, 1f, enable: colors.Border);
            using var normal = ImGuiRaii.StyleColor(ImGuiCol.Button, colors.Normal, enable: _background);
            using var hover = ImGuiRaii.StyleColor(ImGuiCol.ButtonHovered, colors.Hovered, enable: _palette);
            using var active = ImGuiRaii.StyleColor(ImGuiCol.ButtonActive, colors.Active, enable: _palette);
            using var text = ImGuiRaii.StyleColor(ImGuiCol.Text, colors.Text, enable: _palette);
            using var identity = ImGuiRaii.ID(_label, enable: running && PendingLabel is not null);
            var clicked = ImGui.Button(Caption(running), new Vector2(width, 0));
            result = new ButtonResponse(clicked, !disabled && ImGui.IsItemClicked(ImGuiMouseButton.Right),
                ImGui.IsItemHovered(), ImGui.IsItemFocused(), ImGui.IsItemActive(),
                ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        }

        // ImGui can focus the first item even when navigation is inactive.
        if (Hint is not null && (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled) ||
            (result.Focused && ImGui.GetIO().NavVisible)))
        {
            using var tooltip = ImGuiRaii.Tooltip();
            if (tooltip)
                ImGui.TextUnformatted(Hint);
        }

        return result;
    }
}
