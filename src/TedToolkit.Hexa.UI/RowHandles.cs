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
    private readonly ItemSlot<ButtonData> _slot;

    internal RowButton(ItemSlot<ButtonData> slot) => _slot = slot;

    private RowButton Set(ButtonBuilder builder)
    {
        _slot.Configuration.Button = builder;
        return this;
    }

    /// <summary>Disables activation.</summary>
    public RowButton Disabled(bool disabled = true) => Set(_slot.Configuration.Button.Disabled(disabled));

    /// <summary>Sets literal help text.</summary>
    public RowButton Tooltip(string text) => Set(_slot.Configuration.Button.Tooltip(text));

    /// <summary>Overrides only this button's idle background during submission.</summary>
    public RowButton Background(Vector4 color) => Set(_slot.Configuration.Button.Background(color));

    /// <summary>Native state captured when the row drew this item.</summary>
    public ButtonResponse Response => _slot.Result.Activation;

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
    private readonly ItemSlot<RowItem> _slot;

    internal RowInput(ItemSlot<RowItem> slot) => _slot = slot;

    /// <summary>Native text edit state captured before the next sibling.</summary>
    public TextResponse Response => _slot.Result.Edit;

    /// <summary>The current value, including edits from this draw.</summary>
    public string Value => Response.Value;

    /// <summary>Whether the value changed.</summary>
    public bool Changed => Response.Changed;

    /// <summary>Whether ImGui accepted Enter.</summary>
    public bool Submitted => Response.Submitted;
}
