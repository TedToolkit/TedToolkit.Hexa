using System.Numerics;

namespace TedToolkit.Hexa.UI;

/// <summary>A handle to one queued text slot.</summary>
public readonly ref struct RowText
{
    private readonly RowSlot _slot;

    internal RowText(RowSlot slot) => _slot = slot;

    /// <summary>Uses the theme's subdued text color.</summary>
    public RowText Muted()
    {
        _slot.Configuration.Muted = true;
        return this;
    }
}

/// <summary>Configures one queued button before Draw and reads its result afterwards.</summary>
public readonly ref struct RowButton
{
    private readonly RowSlot _slot;

    internal RowButton(RowSlot slot) => _slot = slot;

    private RowButton Set(ButtonBuilder builder)
    {
        _slot.Configuration.Button = builder;
        return this;
    }

    /// <summary>Emphasizes this action with the theme accent.</summary>
    public RowButton Primary() => Set(_slot.Configuration.Button.Primary());

    /// <summary>Removes the idle background.</summary>
    public RowButton Ghost() => Set(_slot.Configuration.Button.Ghost());

    /// <summary>Uses the destructive action color.</summary>
    public RowButton Danger() => Set(_slot.Configuration.Button.Danger());

    /// <summary>Disables activation.</summary>
    public RowButton Disabled(bool disabled = true) => Set(_slot.Configuration.Button.Disabled(disabled));

    /// <summary>Sets literal help text.</summary>
    public RowButton Tooltip(string text) => Set(_slot.Configuration.Button.Tooltip(text));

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
    private readonly RowSlot _slot;

    internal RowInput(RowSlot slot) => _slot = slot;

    /// <summary>Native text edit state captured before the next sibling.</summary>
    public TextResponse Response => _slot.Result.Edit;

    /// <summary>The current value, including edits from this draw.</summary>
    public string Value => Response.Value;

    /// <summary>Whether the value changed.</summary>
    public bool Changed => Response.Changed;

    /// <summary>Whether ImGui accepted Enter.</summary>
    public bool Submitted => Response.Submitted;
}
