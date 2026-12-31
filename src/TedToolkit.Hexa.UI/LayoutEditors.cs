using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI;

public readonly ref partial struct Layout
{
    /// <summary>Configure a native slider. Supply its persistent value last.</summary>
    public LayoutSlider Slider(string label) => new(this, label);

    /// <summary>Configure a native single-line editor. Supply its persistent value last.</summary>
    public LayoutTextInput TextInput(string label) => new(this, label, new TextInputBuilder("##input"));

    internal void Bind(RowItem item)
    {
        ArgumentNullException.ThrowIfNull(item.Binding);
        DeferredRow.ValidateLabel(item.Label!);
        Append(item, 1, default);
    }

    private static Vector2 EditorSize(string label, float width)
    {
        var height = ImGui.GetFrameHeight();
        if (label.Length > 0)
            height += ImGui.GetTextLineHeightWithSpacing();
        return new Vector2(width, height);
    }

    private static void SubmitEditor(in RowItem item)
    {
        using var id = ImGuiRaii.ID(item.Label!);
        if (item.Label!.Length > 0)
            ImGui.TextUnformatted(item.Label);
        if (item.Binding is UiState<string> text)
            text.Value = item.Editor.Submit(text.Value, item.Size.X).Value;
        else
        {
            ImGui.SetNextItemWidth(item.Size.X);
            item.Range.Submit(item.Binding!);
        }
    }
}

/// <summary>A deferred single-line text editor.</summary>
public readonly ref struct LayoutTextInput
{
    private readonly Layout _layout;
    private readonly string _label;
    private readonly TextInputBuilder _editor;

    internal LayoutTextInput(Layout layout, string label, TextInputBuilder editor)
    {
        _layout = layout;
        _label = label;
        _editor = editor;
    }

    /// <summary>Sets a hint for an empty input.</summary>
    public LayoutTextInput Placeholder(string text) => new(_layout, _label, _editor.Placeholder(text));

    /// <summary>Disables editing and interaction.</summary>
    public LayoutTextInput Disabled(bool disabled = true) => new(_layout, _label, _editor.Disabled(disabled));

    /// <summary>Allows selection and copying only.</summary>
    public LayoutTextInput ReadOnly(bool readOnly = true) => new(_layout, _label, _editor.ReadOnly(readOnly));

    /// <summary>Sets the UTF-8 buffer capacity including its terminator.</summary>
    public LayoutTextInput BufferSize(int bytes) => new(_layout, _label, _editor.BufferSize(bytes));

    /// <summary>Queues one input. The state is updated during root submission.</summary>
    public void Draw(UiState<string> state) => _layout.Bind(new RowItem
    {
        Kind = ItemKind.Editor, Label = _label, Editor = _editor, Binding = state,
    });
}

/// <summary>Chooses a numeric slider type from its endpoints.</summary>
public readonly ref struct LayoutSlider
{
    private readonly Layout _layout;
    private readonly string _label;

    internal LayoutSlider(Layout layout, string label)
    {
        _layout = layout;
        _label = label;
    }

    /// <summary>Sets int, float or double endpoints.</summary>
    public LayoutRange<T> Range<T>(T min, T max) where T : unmanaged, INumber<T> =>
        new(_layout, _label, new RangedSlider<T>("##slider", min, max));
}

/// <summary>A typed slider declaration. Configuration and values stay unboxed.</summary>
public readonly ref struct LayoutRange<T> where T : unmanaged, INumber<T>
{
    private readonly Layout _layout;
    private readonly string _label;
    private readonly RangedSlider<T> _slider;

    internal LayoutRange(Layout layout, string label, RangedSlider<T> slider)
    {
        _layout = layout;
        _label = label;
        _slider = slider;
    }

    /// <summary>Snap to a minimum-relative step.</summary>
    public LayoutRange<T> Step(T step) => new(_layout, _label, _slider.Step(step));

    /// <summary>Disables editing and interaction.</summary>
    public LayoutRange<T> Disabled(bool disabled = true) => new(_layout, _label, _slider.Disabled(disabled));

    /// <summary>Queues a single slider bound to the supplied state.</summary>
    public void Draw(UiState<T> state) => _layout.Bind(new RowItem
    {
        Kind = ItemKind.Editor, Label = _label, Range = _slider.Spec, Binding = state,
    });
}

// All supported numeric endpoints are exactly representable as doubles.
internal readonly record struct SliderSpec(double Min, double Max, double Step, bool Disabled)
{
    internal void Submit(object state)
    {
        switch (state)
        {
            case UiState<int> integer: Submit(integer); break;
            case UiState<float> single: Submit(single); break;
            case UiState<double> number: Submit(number); break;
            default: throw new InvalidOperationException("Unsupported slider state.");
        }
    }

    private void Submit<T>(UiState<T> state) where T : unmanaged, INumber<T>
    {
        var slider = new RangedSlider<T>("##slider", T.CreateChecked(Min), T.CreateChecked(Max)).Disabled(Disabled);
        if (Step > 0)
            slider = slider.Step(T.CreateChecked(Step));
        if (slider.Changed(state.Value, out var next))
            state.Value = next;
    }
}
