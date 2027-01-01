using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI;

public readonly ref partial struct Ui
{
    /// <summary>Open a property grid for a stable object key. Close it with using.</summary>
    public PropertyGrid PropertyGrid(string id, int objectKey) => new(id, objectKey);
}

/// <summary>Immediate, typed property rows. Edits write to the supplied variables during the call.</summary>
public readonly ref struct PropertyGrid
{
    private readonly ImGuiRaii.IDDisposable0 _grid, _object;
    private readonly float _column;
    private bool Visible => _grid.Succeed && !WindowScope.Hidden;

    internal PropertyGrid(string id, int objectKey)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        if (WindowScope.Hidden) return;
        _grid = ImGuiRaii.ID(id);
        _object = ImGuiRaii.ID(objectKey);
        float width = ImGui.GetContentRegionAvail().X;
        float em = ImGui.GetFontSize();
        if (width >= 18 * em) _column = MathF.Floor(MathF.Min(10 * em, width * 0.34f));
    }

    /// <summary>Draw a section heading and scope row identities until the returned owner is disposed.</summary>
    public ImGuiRaii.IDDisposable0 Group(string title)
    {
        if (!Visible) return default;
        ArgumentException.ThrowIfNullOrEmpty(title);
        ImGui.SeparatorText(title);
        return ImGuiRaii.ID(title);
    }

    /// <summary>Display a read-only value.</summary>
    public void Text(string label, string value)
    {
        if (!Visible) return;
        ArgumentNullException.ThrowIfNull(value);
        Label(label, framed: false);
        Ui.Current.WrappedText(value);
    }

    /// <summary>Edit a boolean and report a change.</summary>
    public bool CheckBox(string label, scoped ref bool value, bool readOnly = false)
    {
        if (!Visible) return false;
        Label(label);
        using var id = ImGuiRaii.ID(label);
        return Ui.Current.CheckBox("##value").Disabled(readOnly).Changed(ref value);
    }

    /// <summary>Edit a bounded int, float or double. Invalid ranges are rejected before submission.</summary>
    public bool Number<T>(string label, scoped ref T value, T min, T max, bool readOnly = false)
        where T : unmanaged, INumber<T>
    {
        if (!Visible) return false;
        var slider = Ui.Current.Slider("##value").Range(min, max).Disabled(readOnly);
        if (!T.IsFinite(value) || value < min || value > max) throw new ArgumentOutOfRangeException(nameof(value));
        Label(label);
        using var id = ImGuiRaii.ID(label);
        ImGui.SetNextItemWidth(Width);
        if (!slider.Changed(value, out var next) || !T.IsFinite(next)) return false;
        value = T.Clamp(next, min, max);
        return true;
    }

    /// <summary>Edit an enum using caller-owned value and caption pairs that include the current value.</summary>
    public bool Select<T>(string label, scoped ref T value, ReadOnlySpan<(T Value, string Text)> choices,
        bool readOnly = false) where T : struct, Enum
    {
        if (!Visible) return false;
        if (choices.IsEmpty) throw new ArgumentException("Provide at least one choice.", nameof(choices));
        bool found = false;
        foreach (ref readonly var choice in choices)
        {
            if (string.IsNullOrEmpty(choice.Text))
                throw new ArgumentException("Each choice needs a caption.", nameof(choices));
            found |= EqualityComparer<T>.Default.Equals(choice.Value, value);
        }
        if (!found) throw new ArgumentOutOfRangeException(nameof(value), "The current value must be one of the choices.");
        Label(label);
        using var id = ImGuiRaii.ID(label);
        using var disabled = ImGuiRaii.Disabled(enable: readOnly);
        ImGui.SetNextItemWidth(Width);
        return new SelectBuilder<T>("##value", choices).Changed(ref value);
    }

    /// <summary>Drag three finite coordinates or enter values with Ctrl+click. Narrow rows stack the axes.</summary>
    public bool Vector(string label, scoped ref Vector3 value, bool readOnly = false)
    {
        if (!Visible) return false;
        if (!Finite(value)) throw new ArgumentOutOfRangeException(nameof(value));
        float gap = ImGui.GetStyle().ItemSpacing.X;
        float minAxis = 5 * ImGui.GetFontSize();
        Label(label, minWidth: 3 * minAxis + 2 * gap);
        using var id = ImGuiRaii.ID(label);
        using var disabled = ImGuiRaii.Disabled(enable: readOnly);
        float width = Width;
        float third = MathF.Floor((width - 2 * gap) / 3);
        bool stacked = third < minAxis;
        var next = value;
        float axisWidth = stacked ? width : third;
        ImGui.SetNextItemWidth(axisWidth);
        ImGui.DragFloat("##x", ref next.X, 0.1f, "X  %.2f");
        if (!stacked) ImGui.SameLine();
        ImGui.SetNextItemWidth(axisWidth);
        ImGui.DragFloat("##y", ref next.Y, 0.1f, "Y  %.2f");
        if (!stacked) ImGui.SameLine();
        ImGui.SetNextItemWidth(stacked ? width : Width);
        ImGui.DragFloat("##z", ref next.Z, 0.1f, "Z  %.2f");
        if (next == value || !Finite(next)) return false;
        value = next;
        return true;
    }

    private static bool Finite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);

    private static float Width => MathF.Max(1, ImGui.GetContentRegionAvail().X);

    private void Label(string label, bool framed = true, float minWidth = 0)
    {
        ArgumentException.ThrowIfNullOrEmpty(label);
        float x = ImGui.GetCursorPosX();
        bool inline = _column > 0 && Width - _column >= minWidth &&
            ImGui.CalcTextSize(label).X + ImGui.GetStyle().ItemSpacing.X <= _column;
        if (inline && framed) ImGui.AlignTextToFramePadding();
        Ui.Current.WrappedText(label);
        if (!inline) return;
        ImGui.SameLine();
        ImGui.SetCursorPosX(x + _column);
    }

    /// <summary>Restore the parent's ID stack.</summary>
    public void Dispose()
    {
        _object.Dispose();
        _grid.Dispose();
    }
}
