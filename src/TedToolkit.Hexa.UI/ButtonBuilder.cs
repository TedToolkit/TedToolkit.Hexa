using System.Numerics;
using System.Runtime.CompilerServices;

using Hexa.NET.ImGui;

using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI;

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
        if (Activate(action.IsRunning)) action.Execute();
        return Ui.Current;
    }

    /// <summary>Submits once and discards the result.</summary>
    public readonly Ui Draw()
    {
        Clicked();
        return Ui.Current;
    }

    /// <summary>Submits once and returns native activation, including keyboard activation.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly bool Clicked() => Activate(false);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private readonly bool Activate(bool running)
    {
        if (WindowScope.Hidden) return false;
        if (!running && Plain)
            return ImGui.Button(_label);
        return DrawConfigured(0, running || Running, false, out _);
    }

    /// <summary>Submit once and invoke the secondary action on a native right press.</summary>
    public readonly Ui OnRightClick(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        ActivateBoth(0, Running, out var right);
        if (right) action();
        return Ui.Current;
    }

    /// <summary>Submit once with separate activation and right press handlers.</summary>
    public readonly Ui OnClick(Action action, Action onRightClick)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(onRightClick);
        var clicked = ActivateBoth(0, Running, out var right);
        if (clicked) action();
        if (right) onRightClick();
        return Ui.Current;
    }

    /// <summary>Disable both actions while the primary command is busy.</summary>
    public readonly Ui OnClick(AsyncAction action, Action onRightClick)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(onRightClick);
        var clicked = ActivateBoth(0, action.IsRunning, out var right);
        if (clicked) action.Execute();
        if (right) onRightClick();
        return Ui.Current;
    }

    /// <summary>Submit a secondary command, respecting cancellation and busy state.</summary>
    public readonly Ui OnRightClick(AsyncAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        ActivateBoth(0, action.IsRunning, out var right);
        if (right) action.Execute();
        return Ui.Current;
    }

    private readonly bool Plain => !Running && !DisabledByCaller && !_background && Hint is null;

    internal readonly string MeasuredCaption => Caption(Running);

    internal readonly bool Activate(float width)
    {
        if (WindowScope.Hidden) return false;
        return Plain ? ImGui.Button(_label, new Vector2(width, 0))
            : DrawConfigured(width, Running, false, out _);
    }

    internal readonly bool ActivateBoth(float width, bool running, out bool right)
    {
        right = false;
        if (WindowScope.Hidden) return false;
        if (running || !Plain) return DrawConfigured(width, running, true, out right);
        var clicked = ImGui.Button(_label, new Vector2(width, 0));
        right = ImGui.IsItemClicked(ImGuiMouseButton.Right);
        return clicked;
    }

    private readonly bool DrawConfigured(float width, bool running, bool checkRight, out bool right)
    {
        var disabled = DisabledByCaller || running;
        bool clicked;
        using (ImGuiRaii.Disabled(enable: disabled))
        {
            ref readonly var colors = ref _colors;
            using var border = ImGuiRaii.StyleVar(ImGuiStyleVar.FrameBorderSize, 1f, enable: colors.Border);
            using var normal = ImGuiRaii.StyleColor(ImGuiCol.Button, colors.Normal, enable: _background);
            using var hover = ImGuiRaii.StyleColor(ImGuiCol.ButtonHovered, colors.Hovered, enable: _palette);
            using var active = ImGuiRaii.StyleColor(ImGuiCol.ButtonActive, colors.Active, enable: _palette);
            using var text = ImGuiRaii.StyleColor(ImGuiCol.Text, colors.Text, enable: _palette);
            using var identity = ImGuiRaii.ID(_label, enable: running && PendingLabel is not null);
            clicked = ImGui.Button(Caption(running), new Vector2(width, 0));
            right = checkRight && !disabled && ImGui.IsItemClicked(ImGuiMouseButton.Right);
        }

        // ImGui can focus the first item even when navigation is inactive.
        if (Hint is not null && (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled) ||
            (ImGui.GetIO().NavVisible && ImGui.IsItemFocused())))
        {
            using var tooltip = ImGuiRaii.Tooltip();
            if (tooltip)
                ImGui.TextUnformatted(Hint);
        }

        return clicked;
    }
}
