using System.Numerics;

namespace TedToolkit.Hexa.UI;

internal struct ButtonData
{
    public ButtonBuilder Button;
    public bool Clicked;
    public bool ListenRight;
    public bool Finished;
    public bool RightClicked;
}

/// <summary>Configure a button and request its result in place or after scope exit.</summary>
public readonly ref struct RowButton
{
    private readonly ItemSlot _slot;

    internal RowButton(ItemSlot slot) => _slot = slot;

    // Reacquire by index after every call. List growth can move the backing array.
    private ref ButtonBuilder Button => ref _slot.Configuration.Action.Button;

    /// <summary>Disables activation.</summary>
    public RowButton Disabled(bool disabled = true)
    {
        if (!_slot.Skipped) Button.DisabledByCaller = disabled;
        return this;
    }

    /// <summary>Sets literal help text.</summary>
    public RowButton Tooltip(string text)
    {
        if (!_slot.Skipped) Button.Hint = text;
        return this;
    }

    /// <summary>Overrides only this button's idle background during submission.</summary>
    public RowButton Background(scoped in Vector4 color)
    {
        if (!_slot.Skipped) Button.SetBackground(in color);
        return this;
    }

    /// <summary>Use a palette for this button only.</summary>
    public RowButton Colors(scoped in ButtonColors colors)
    {
        if (!_slot.Skipped) Button.SetColors(in colors);
        return this;
    }

    /// <summary>Register a native right press without submitting the row.</summary>
    public RowButton OnRightClick(Action action)
    {
        _slot.OnRightClick(action);
        return this;
    }

    /// <summary>Disable this button while its secondary command runs.</summary>
    public RowButton OnRightClick(AsyncAction action)
    {
        if (_slot.Skipped) return this;
        ArgumentNullException.ThrowIfNull(action);
        _slot.OnRightClick(action);
        Button.Running |= action.IsRunning;
        return this;
    }

    internal bool ClickedNow() => _slot.ReadNow().Action.Clicked;

    /// <summary>Show an alternate label during asynchronous execution.</summary>
    public RowButton BusyText(string text)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);
        if (!_slot.Skipped) Button.PendingLabel = text;
        return this;
    }

    /// <summary>Finish this declaration and continue in its parent. The root submits it once.</summary>
    public Layout Draw() => _slot.FinishButton();

    /// <summary>Measure the current caption and submit a disabled button while busy.</summary>
    public RowButton OnClick(AsyncAction action)
    {
        if (_slot.Skipped) return this;
        ArgumentNullException.ThrowIfNull(action);
        _slot.OnClick(action, static command => command.Execute());
        Button.Running |= action.IsRunning;
        return this;
    }

    /// <summary>Run once on activation after the root has submitted every control.</summary>
    public RowButton OnClick(Action action)
    {
        _slot.OnClick(action);
        return this;
    }

    /// <summary>Pass a reference to a static handler without capturing it in a closure.</summary>
    public RowButton OnClick<TState>(TState state, Action<TState> action) where TState : class
    {
        _slot.OnClick(state, action);
        return this;
    }

    /// <summary>Whether the native button was activated in this draw.</summary>
    public bool Clicked => _slot.Result.Action.Clicked;

    /// <summary>Top-left of the assigned layout rectangle.</summary>
    public Vector2 Min => _slot.Bounds(false);

    /// <summary>Bottom-right of the assigned layout rectangle.</summary>
    public Vector2 Max => _slot.Bounds(true);
}

/// <summary>The result of a deferred single-line edit, available as soon as the editor is submitted.</summary>
public readonly ref struct RowInput
{
    private readonly ItemSlot _slot;

    internal RowInput(ItemSlot slot) => _slot = slot;

    /// <summary>Native text edit state captured before the next sibling.</summary>
    public TextResponse Response => _slot.Result.Edit;

    /// <summary>The current value, including edits from this draw.</summary>
    public string Value => Response.Value;

    /// <summary>Whether the value changed.</summary>
    public bool Changed => Response.Changed;

    /// <summary>Whether ImGui accepted Enter.</summary>
    public bool Submitted => Response.Submitted;
}

/// <summary>Checkbox state captured when the containing layout draws.</summary>
public readonly ref struct LayoutCheckBox
{
    private readonly ItemSlot _slot;
    internal LayoutCheckBox(ItemSlot slot) => _slot = slot;

    /// <summary>Gets the new value after submission.</summary>
    public bool Value => _slot.Result.Checked;

    /// <summary>True when this frame toggled the checkbox.</summary>
    public bool Changed => _slot.Result.Changed;
}

/// <summary>Read an interaction in place without waiting for the closing brace.</summary>
public static class LayoutInteraction
{
    /// <summary>Submit pending siblings and return the captured click.</summary>
    public static bool Clicked(this RowButton button) => button.ClickedNow();
}
