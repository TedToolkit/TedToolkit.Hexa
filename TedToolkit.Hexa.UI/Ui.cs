using Hexa.NET.ImGui;

using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI;

/// <summary>Immediate controls in the current ImGui context and visible window.</summary>
public readonly ref struct Ui
{
    /// <summary>Starts a locally measured row.</summary>
    public RowBuilder Row() => new();

    /// <summary>Groups immediate items with scoped vertical spacing.</summary>
    public ColumnBuilder Column() => new();

    /// <summary>Creates an immediate button. Use ### for a stable hidden ID.</summary>
    public ButtonBuilder Button(string label) => new(label);

    /// <summary>Creates literal unformatted text.</summary>
    public TextBuilder Text(string text) => new(text);

    /// <summary>Creates a checkbox.</summary>
    public CheckBoxBuilder CheckBox(string label) => new(label);

    /// <summary>Creates a numeric slider whose range fixes its data type.</summary>
    public SliderBuilder Slider(string label) => new(label);

    /// <summary>Creates a single-line editor. Use a unique ## label to hide its caption.</summary>
    public TextInputBuilder TextInput(string label) => new(label);

    /// <summary>Creates a multiline editor with native newline handling.</summary>
    public TextInputBuilder TextArea(string label, int rows = 3)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(rows, 2);
        return new(label, rows);
    }

    /// <summary>Creates a choice list with separate values and captions.</summary>
    public SelectBuilder<T> Select<T>(string label, (T Value, string Text)[] choices) =>
        new(label, choices);

    /// <summary>Scopes child identities to a stable application key.</summary>
    public ImGuiRaii.IDDisposable0 Key(int key) => ImGuiRaii.ID(key);

    /// <summary>Scopes child identities to a stable application key.</summary>
    public ImGuiRaii.IDDisposable0 Key(string key) => ImGuiRaii.ID(key);

    /// <summary>Enumerates visible fixed-pitch rows. Include spacing in the pitch.</summary>
    public VisibleRows VisibleRows(int count, float rowHeight) => new(count, rowHeight);
}

/// <summary>Configures a full-width row of measurable items.</summary>
public readonly record struct RowBuilder
{
    private readonly float _gap;

    private RowBuilder(float gap) => _gap = gap;

    /// <summary>Sets spacing in ImGui coordinates.</summary>
    public RowBuilder Gap(float gap) => new(gap);

    /// <summary>Creates a mutable stack local. Call Draw explicitly once.</summary>
    public DeferredRow Begin() => new(_gap);
}

/// <summary>Immediate literal text.</summary>
public readonly record struct TextBuilder
{
    private readonly string _text;
    private readonly bool _muted;

    internal TextBuilder(string text, bool muted = false)
    {
        ArgumentNullException.ThrowIfNull(text);
        _text = text;
        _muted = muted;
    }

    /// <summary>Uses the theme's subdued text color.</summary>
    public TextBuilder Muted() => new(_text, true);

    /// <summary>Submits the text once.</summary>
    public void Draw()
    {
        using var color = ImGuiRaii.StyleColor(ImGuiCol.Text,
            ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled], enable: _muted);
        ImGui.TextUnformatted(_text);
    }
}
