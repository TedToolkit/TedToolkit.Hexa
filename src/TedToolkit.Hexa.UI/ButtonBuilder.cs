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
    internal string Label;
    internal string? PendingLabel;
    internal string? Hint;
    // Only Action and AsyncAction reach these slots. Both are cached references.
    private object? _primary;
    private object? _secondary;
    private ButtonColors _colors;
    private bool _palette;
    private bool _background;
    internal bool Running;
    internal bool DisabledByCaller;

    private readonly string Caption(bool running) => running && PendingLabel is not null ? PendingLabel : Label;

    internal ButtonBuilder(string label)
    {
        ArgumentException.ThrowIfNullOrEmpty(label);
        Label = label;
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

    /// <summary>Configure native activation, including keyboard activation. Finish with Draw.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly ButtonBuilder OnClick(Action action) => this with { _primary = Handler(_primary, action) };

    /// <summary>Configure asynchronous activation. Either running action disables the button.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly ButtonBuilder OnClick(AsyncAction action) => this with { _primary = Handler(_primary, action) };

    /// <summary>Configure a secondary mouse press. Finish with Draw.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly ButtonBuilder OnRightClick(Action action) => this with { _secondary = Handler(_secondary, action) };

    /// <summary>Configure an asynchronous secondary action.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly ButtonBuilder OnRightClick(AsyncAction action) => this with { _secondary = Handler(_secondary, action) };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static object Handler(object? previous, object action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (previous is not null)
            throw new InvalidOperationException("A control can register one callback per event.");
        return action;
    }

    /// <summary>Submit once, dispatch configured events and continue in the parent.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly Ui Draw()
    {
        Clicked();
        return Ui.Current;
    }

    /// <summary>Submit once and return native activation, including keyboard activation.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly bool Clicked()
    {
        if (_primary is null && _secondary is null) return Activate(0, false, false, out _);
        // Recheck both commands when a retained builder is drawn in a later frame.
        var running = _primary is AsyncAction { IsRunning: true } || _secondary is AsyncAction { IsRunning: true };
        var clicked = Activate(0, running, _secondary is not null, out var right);
        if (clicked) Invoke(_primary);
        if (right) Invoke(_secondary);
        return clicked;
    }

    private static void Invoke(object? handler)
    {
        if (handler is Action action) action();
        else if (handler is AsyncAction command) command.Execute();
    }

    private readonly bool Plain => !DisabledByCaller && !_background && Hint is null;

    internal readonly string MeasuredCaption => Caption(Running);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal readonly bool Activate(float width, bool running, bool checkRight, out bool right)
    {
        right = false;
        if (WindowScope.Hidden) return false;
        if (running || !Plain) return DrawConfigured(width, running, checkRight, out right);
        var clicked = ImGui.Button(Label, new Vector2(width, 0));
        right = checkRight && ImGui.IsItemClicked(ImGuiMouseButton.Right);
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
            using var identity = ImGuiRaii.ID(Label, enable: running && PendingLabel is not null);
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
