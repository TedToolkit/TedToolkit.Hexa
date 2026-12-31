using System.Numerics;

namespace TedToolkit.Hexa.UI;

internal struct ButtonData
{
    public ButtonBuilder Button;
    public ButtonResponse Activation;
}

/// <summary>Configures one queued button before Draw and reads its result afterwards.</summary>
public readonly ref struct RowButton
{
    private readonly ItemSlot _slot;

    internal RowButton(ItemSlot slot) => _slot = slot;

    private RowButton Set(ButtonBuilder builder)
    {
        _slot.Configuration.Action.Button = builder;
        return this;
    }

    /// <summary>Disables activation.</summary>
    public RowButton Disabled(bool disabled = true) => Set(_slot.Configuration.Action.Button.Disabled(disabled));

    /// <summary>Sets literal help text.</summary>
    public RowButton Tooltip(string text) => Set(_slot.Configuration.Action.Button.Tooltip(text));

    /// <summary>Overrides only this button's idle background during submission.</summary>
    public RowButton Background(Vector4 color) => Set(_slot.Configuration.Action.Button.Background(color));

    /// <summary>Use a palette for this button only.</summary>
    public RowButton Colors(ButtonColors colors) => Set(_slot.Configuration.Action.Button.Colors(colors));

    /// <summary>Native state captured when the row drew this item.</summary>
    public ButtonResponse Response => _slot.Result.Action.Activation;

    /// <summary>Whether the native button was activated in this draw.</summary>
    public bool Clicked => Response.Clicked;

    /// <summary>Top-left screen coordinate reported by ImGui.</summary>
    public Vector2 Min => Response.Min;

    /// <summary>Bottom-right screen coordinate reported by ImGui.</summary>
    public Vector2 Max => Response.Max;
}

/// <summary>The result of a deferred single-line edit, available after Draw.</summary>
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

    /// <summary>Gets the new value after root submission.</summary>
    public bool Value => _slot.Result.Checked;

    /// <summary>True when this frame toggled the checkbox.</summary>
    public bool Changed => _slot.Result.Changed;
}
