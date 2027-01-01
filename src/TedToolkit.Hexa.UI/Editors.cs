using System.Numerics;

using Hexa.NET.ImGui;

using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI;

public readonly ref partial struct Ui
{
    /// <summary>Write back a native checkbox and report its edit.</summary>
    public bool CheckBox(string label, ref bool value) => CheckBox(label).Changed(ref value);
}

/// <summary>A native checkbox with caller-owned state.</summary>
public readonly record struct CheckBoxBuilder
{
    private readonly string _label;
    private bool IsDisabled { get; init; }

    internal CheckBoxBuilder(string label) => _label = label;

    /// <summary>Disables editing.</summary>
    public CheckBoxBuilder Disabled(bool disabled = true) => this with { IsDisabled = disabled };

    /// <summary>Notify the handler if the submitted value changes.</summary>
    public Change OnChange(Action<bool> action) => new(this, action);

    /// <summary>An editor with a synchronous value handler.</summary>
    public readonly ref struct Change
    {
        private readonly CheckBoxBuilder _editor;
        private readonly Action<bool> _action;

        internal Change(scoped in CheckBoxBuilder editor, Action<bool> action)
        {
            _editor = editor;
            _action = action ?? throw new ArgumentNullException(nameof(action));
        }

        /// <summary>Submit once and return to the current UI.</summary>
        public Ui Draw(bool value)
        {
            if (_editor.Changed(ref value)) _action(value);
            return Ui.Current;
        }
    }

    /// <summary>Submits and writes back the current value.</summary>
    public Ui Draw(scoped ref bool value)
    {
        Changed(ref value);
        return Ui.Current;
    }

    /// <summary>Writes back the edited value and reports a change.</summary>
    public bool Changed(ref bool value)
    {
        if (WindowScope.Hidden) return false;
        if (!IsDisabled) return ImGui.Checkbox(_label, ref value);
        using var disabled = ImGuiRaii.Disabled();
        return ImGui.Checkbox(_label, ref value);
    }

    /// <summary>Edits a property value without a setter delegate.</summary>
    public bool Changed(bool value, out bool next)
    {
        next = value;
        return Changed(ref next);
    }
}

/// <summary>Configures a numeric slider before choosing the type of its range.</summary>
public readonly struct SliderBuilder
{
    private readonly string _label;

    internal SliderBuilder(string label) => _label = label;

    /// <summary>Accepts int, float or double endpoints. Their type determines the edited type.</summary>
    public RangedSlider<T> Range<T>(T min, T max) where T : unmanaged, INumber<T> =>
        new(_label, min, max);
}

/// <summary>A native numeric slider with optional minimum-relative stepping.</summary>
public readonly record struct RangedSlider<T> where T : unmanaged, INumber<T>
{
    private readonly string _label;
    private readonly T _min;
    private readonly T _max;
    private readonly ImGuiDataType _type;
    private T Increment { get; init; }
    private bool IsDisabled { get; init; }

    internal SliderSpec Spec => new(double.CreateChecked(_min), double.CreateChecked(_max),
        double.CreateChecked(Increment), IsDisabled, _type);

    internal RangedSlider(string label, T min, T max)
    {
        _type = typeof(T) == typeof(int) ? ImGuiDataType.S32 :
            typeof(T) == typeof(float) ? ImGuiDataType.Float :
            typeof(T) == typeof(double) ? ImGuiDataType.Double :
            throw new NotSupportedException("Supported slider types are int, float and double.");
        if (!T.IsFinite(min) || !T.IsFinite(max) || min >= max)
            throw new ArgumentOutOfRangeException(nameof(max));

        _label = label;
        _min = min;
        _max = max;
    }

    /// <summary>Rounds native edits to the nearest step, preserving both endpoints.</summary>
    public RangedSlider<T> Step(T step)
    {
        if (!T.IsFinite(step) || step <= T.Zero)
            throw new ArgumentOutOfRangeException(nameof(step));
        return this with { Increment = step };
    }

    /// <summary>Disables editing.</summary>
    public RangedSlider<T> Disabled(bool disabled = true) => this with { IsDisabled = disabled };

    /// <summary>Notify the handler if the submitted value changes.</summary>
    public Change OnChange(Action<T> action) => new(this, action);

    /// <summary>An editor with a synchronous value handler.</summary>
    public readonly ref struct Change
    {
        private readonly RangedSlider<T> _editor;
        private readonly Action<T> _action;

        internal Change(scoped in RangedSlider<T> editor, Action<T> action)
        {
            _editor = editor;
            _action = action ?? throw new ArgumentNullException(nameof(action));
        }

        /// <summary>Submit once and return to the current UI.</summary>
        public Ui Draw(T value)
        {
            if (_editor.Changed(ref value)) _action(value);
            return Ui.Current;
        }
    }

    /// <summary>Submits and writes back the edited value.</summary>
    public Ui Draw(scoped ref T value)
    {
        Changed(ref value);
        return Ui.Current;
    }

    /// <summary>Writes a changed value and reports whether it differed after snapping.</summary>
    public bool Changed(ref T value)
    {
        if (!Changed(value, out var next))
            return false;

        value = next;
        return true;
    }

    /// <summary>Returns an edited property value without retaining a reference.</summary>
    public unsafe bool Changed(T value, out T next)
    {
        next = value;
        if (WindowScope.Hidden) return false;
        using var disabled = ImGuiRaii.Disabled(enable: IsDisabled);
        var current = value;
        var min = _min;
        var max = _max;
        if (!ImGui.SliderScalar(_label, _type, &current, &min, &max, ImGuiSliderFlags.AlwaysClamp))
            return false;

        if (Increment > T.Zero && current > min && current < max)
        {
            var origin = double.CreateChecked(min);
            var interval = double.CreateChecked(Increment);
            var units = (double.CreateChecked(current) - origin) / interval;
            var snapped = origin + Math.Round(units, MidpointRounding.AwayFromZero) * interval;
            current = T.Clamp(T.CreateSaturating(snapped), min, max);
        }

        next = current;
        return next != value;
    }
}

/// <summary>Native selection with caller-owned value and caption pairs.</summary>
public readonly ref struct SelectBuilder<T>
{
    private readonly string _label;
    private readonly ReadOnlySpan<(T Value, string Text)> _choices;

    internal SelectBuilder(string label, ReadOnlySpan<(T Value, string Text)> choices)
    {
        _label = label;
        _choices = choices;
    }

    /// <summary>Notify the handler if the submitted value changes.</summary>
    public Change OnChange(Action<T> action) => new(this, action);

    /// <summary>An editor with a synchronous value handler.</summary>
    public readonly ref struct Change
    {
        private readonly SelectBuilder<T> _editor;
        private readonly Action<T> _action;

        internal Change(SelectBuilder<T> editor, Action<T> action)
        {
            _editor = editor;
            _action = action ?? throw new ArgumentNullException(nameof(action));
        }

        /// <summary>Submit once and return to the current UI.</summary>
        public Ui Draw(T value)
        {
            if (_editor.Changed(ref value)) _action(value);
            return Ui.Current;
        }
    }

    /// <summary>Submits and writes back the selection.</summary>
    public Ui Draw(scoped ref T value)
    {
        Changed(ref value);
        return Ui.Current;
    }

    /// <summary>Reports a changed selection.</summary>
    public bool Changed(ref T value)
    {
        if (!Changed(value, out var next))
            return false;

        value = next;
        return true;
    }

    /// <summary>Returns the selected value while keeping display text separate.</summary>
    public bool Changed(T value, out T next)
    {
        next = value;
        if (WindowScope.Hidden) return false;
        var selected = -1;
        for (var i = 0; i < _choices.Length; i++)
        {
            if (EqualityComparer<T>.Default.Equals(_choices[i].Value, value))
            {
                selected = i;
                break;
            }
        }

        using var combo = ImGuiRaii.Combo(_label, selected < 0 ? "" : _choices[selected].Text);
        if (!combo)
            return false;

        for (var i = 0; i < _choices.Length; i++)
        {
            using var key = ImGuiRaii.ID(i);
            if (ImGui.Selectable(_choices[i].Text, i == selected) && i != selected)
            {
                next = _choices[i].Value;
                return !EqualityComparer<T>.Default.Equals(value, next);
            }

            if (i == selected)
                ImGui.SetItemDefaultFocus();
        }

        return false;
    }
}
