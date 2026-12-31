using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI;

public readonly ref partial struct Layout
{
    /// <summary>Configure a checkbox before calling Changed(ref value).</summary>
    public LayoutCheck CheckBox(string label) => new(this, label);

    /// <summary>Configure a native slider. Supply its persistent value last.</summary>
    public LayoutSlider Slider(string label) => new(this, label);

    /// <summary>Configure a native single-line editor. Supply its persistent value last.</summary>
    public LayoutTextInput TextInput(string label) => new(this, label, new TextInputBuilder("##input"));

    internal void Bind(RowItem item)
    {
        ArgumentNullException.ThrowIfNull(item.Binding);
        Queue(item);
    }

    internal ItemSlot Queue(RowItem item)
    {
        DeferredRow.ValidateLabel(item.Label!);
        return Append(item, 1, default);
    }

    private static Vector2 EditorSize(string label, float width)
    {
        var height = ImGui.GetFrameHeight();
        if (label.Length > 0)
            height += ImGui.GetTextLineHeightWithSpacing();
        return new Vector2(width, height);
    }

    private static void SubmitEditor(ref RowItem item)
    {
        // Keep the field below its caption in the same grid column.
        using var group = ImGuiRaii.Group();
        using var id = ImGuiRaii.ID(item.Label!);
        if (item.Label!.Length > 0)
            ImGui.TextUnformatted(item.Label);
        if (item.Kind == ItemKind.Editor)
        {
            var text = item.Binding as UiState<string>;
            item.Edit = item.Editor.Submit(text?.Value ?? item.Edit.Value, item.Size.X);
            item.Changed = item.Edit.Changed;
            if (text is not null && item.Changed)
                text.Value = item.Edit.Value;
        }
        else
        {
            ImGui.SetNextItemWidth(item.Size.X);
            if (item.Binding is null)
                item.Changed = item.Range.Submit(ref item.Numeric);
            else
                item.Range.Submit(item.Binding);
        }
    }
}

/// <summary>A deferred single-line text editor.</summary>
public readonly ref partial struct LayoutTextInput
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

    /// <summary>Submit once and update the string in place.</summary>
    public bool Changed(ref string value) => Queue(value).Changed(ref value, Read);

    /// <summary>Write back immediately and continue in the same container.</summary>
    public Layout Draw(scoped ref string value)
    {
        Changed(ref value);
        return _layout;
    }

    /// <summary>Report the new value once after root submission if the user edited it.</summary>
    public void OnChange(string value, Action<string> action) => Queue(value).OnChange(action, Read);

    /// <summary>Pass the owner and new value to a static handler without a closure.</summary>
    public void OnChange<TState>(string value, TState state, Action<TState, string> action) where TState : class =>
        Queue(value).OnChange(state, action, Read);

    private ItemSlot Queue(string value)
    {
        _editor.Validate(value, false);
        return _layout.Queue(new RowItem
        {
            Kind = ItemKind.Editor, Label = _label, Editor = _editor, Edit = new(value, false, false, false),
        });
    }

    private static string Read(in RowItem item) => item.Edit.Value;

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
public readonly ref partial struct LayoutRange<T> where T : unmanaged, INumber<T>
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

    /// <summary>Submit once and update the number in place.</summary>
    public bool Changed(ref T value) => Queue(value).Changed(ref value, Read);

    /// <summary>Write back immediately and continue in the same container.</summary>
    public Layout Draw(scoped ref T value)
    {
        Changed(ref value);
        return _layout;
    }

    /// <summary>Report the new value once after root submission if the user edited it.</summary>
    public void OnChange(T value, Action<T> action) => Queue(value).OnChange(action, Read);

    /// <summary>Pass the owner and new value to a static handler without a closure.</summary>
    public void OnChange<TState>(T value, TState state, Action<TState, T> action) where TState : class =>
        Queue(value).OnChange(state, action, Read);

    private ItemSlot Queue(T value) => _layout.Queue(new RowItem
    {
        Kind = ItemKind.Slider, Label = _label, Range = _slider.Spec, Numeric = double.CreateChecked(value),
    });

    private static T Read(in RowItem item) => T.CreateChecked(item.Numeric);

    /// <summary>Queues a single slider bound to the supplied state.</summary>
    public void Draw(UiState<T> state) => _layout.Bind(new RowItem
    {
        Kind = ItemKind.Slider, Label = _label, Range = _slider.Spec, Binding = state,
    });
}

// All supported numeric endpoints are exactly representable as doubles.
internal readonly record struct SliderSpec(double Min, double Max, double Step, bool Disabled, ImGuiDataType Type)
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

    internal bool Submit(ref double number) => Type switch
    {
        ImGuiDataType.S32 => Edit<int>(ref number),
        ImGuiDataType.Float => Edit<float>(ref number),
        _ => Edit<double>(ref number),
    };

    private bool Edit<T>(ref double number) where T : unmanaged, INumber<T>
    {
        if (!Slider<T>().Changed(T.CreateChecked(number), out var next)) return false;
        number = double.CreateChecked(next);
        return true;
    }

    private void Submit<T>(UiState<T> state) where T : unmanaged, INumber<T>
    {
        if (Slider<T>().Changed(state.Value, out var next))
            state.Value = next;
    }

    private RangedSlider<T> Slider<T>() where T : unmanaged, INumber<T>
    {
        var slider = new RangedSlider<T>("##slider", T.CreateChecked(Min), T.CreateChecked(Max)).Disabled(Disabled);
        if (Step > 0)
            slider = slider.Step(T.CreateChecked(Step));
        return slider;
    }
}

/// <summary>Configure a checkbox and pass the current value last.</summary>
public readonly ref partial struct LayoutCheck
{
    private readonly Layout _layout;
    private readonly string _label;
    private readonly bool _disabled;

    internal LayoutCheck(Layout layout, string label, bool disabled = false)
    {
        _layout = layout;
        _label = label;
        _disabled = disabled;
    }

    /// <summary>Disable input for this checkbox.</summary>
    public LayoutCheck Disabled(bool disabled = true) => new(_layout, _label, disabled);

    /// <summary>Submit once and update the caller's value before returning.</summary>
    public bool Changed(ref bool value) => Queue(value).Changed(ref value, Read);

    /// <summary>Write back immediately and continue in the same container.</summary>
    public Layout Draw(scoped ref bool value)
    {
        Changed(ref value);
        return _layout;
    }

    /// <summary>Report the new value once after root submission if the user edited it.</summary>
    public void OnChange(bool value, Action<bool> action) => Queue(value).OnChange(action, Read);

    /// <summary>Pass the owner and new value to a static handler without a closure.</summary>
    public void OnChange<TState>(bool value, TState state, Action<TState, bool> action) where TState : class =>
        Queue(value).OnChange(state, action, Read);

    private ItemSlot Queue(bool value) => _layout.Queue(new RowItem
    {
        Kind = ItemKind.CheckBox, Label = _label, Checked = value, Disabled = _disabled,
    });

    private static bool Read(in RowItem item) => item.Checked;
}
