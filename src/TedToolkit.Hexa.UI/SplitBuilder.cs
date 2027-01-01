using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI;

/// <summary>Configuration for a pair of child panes separated by a draggable divider.</summary>
public readonly struct SplitBuilder
{
    private readonly string _id;
    private bool Vertical { get; init; }
    private bool Bordered { get; init; }
    private float FirstMin { get; init; }
    private float SecondMin { get; init; }

    internal SplitBuilder(string id)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        _id = id;
    }

    /// <summary>Place the second pane below the first. The default is side by side.</summary>
    public SplitBuilder Stacked(bool enabled = true) => this with { Vertical = enabled };

    /// <summary>Draw a native child border around each pane.</summary>
    public SplitBuilder Border(bool enabled = true) => this with { Bordered = enabled };

    /// <summary>Request minimum pane lengths in pixels along the split axis.</summary>
    public SplitBuilder MinSizes(float first, float second)
    {
        if (!float.IsFinite(first) || first < 0) throw new ArgumentOutOfRangeException(nameof(first));
        if (!float.IsFinite(second) || second < 0) throw new ArgumentOutOfRangeException(nameof(second));
        return this with { FirstMin = first, SecondMin = second };
    }

    /// <summary>Draw the divider and return the two pane scopes to open in order.
    /// Only a drag changes the caller's preferred fraction of space for the first pane.</summary>
    public SplitPanes Draw(scoped ref float fraction)
    {
        if (WindowScope.Hidden) return default;
        if (_id is null) throw new InvalidOperationException("Create a split with Ui.Split(id).");
        if (!float.IsFinite(fraction) || fraction < 0 || fraction > 1)
            throw new ArgumentOutOfRangeException(nameof(fraction));

        var origin = ImGui.GetCursorScreenPos();
        var available = ImGui.GetContentRegionAvail();
        var width = MathF.Floor(available.X);
        var height = MathF.Floor(available.Y);
        var length = Vertical ? height : width;
        // A zero-size native child fills the remaining region. Never submit one by accident.
        const float floor = 4;
        if (length < 2 * floor + 1 || MathF.Min(width, height) < floor) return default;
        var grip = MathF.Min(length - 2 * floor, MathF.Max(4, MathF.Round(ImGui.GetFontSize() * 0.4f)));
        var usable = length - grip;
        var minA = MathF.Max(floor, MathF.Ceiling(FirstMin));
        var minB = MathF.Max(floor, MathF.Ceiling(SecondMin));
        if (minA + minB > usable)
        {
            // Compress both requests proportionally until the parent grows again.
            minA = Math.Clamp(MathF.Round((float)(minA / ((double)minA + minB) * usable)), floor, usable - floor);
            minB = usable - minA;
        }

        var first = Math.Clamp(MathF.Round(usable * fraction), minA, usable - minB);
        var second = usable - first;
        var axis = Vertical ? Vector2.UnitY : Vector2.UnitX;
        var cross = Vertical ? new Vector2(width, 0) : new Vector2(0, height);
        using var key = ImGuiRaii.ID(_id);
        // Keep a narrow separator while accepting drags across the entire gap.
        var inset = MathF.Max(0, MathF.Floor((grip - 2) / 2));
        var start = origin + axis * (first + inset);
        var previous = first;
        ImGuiP.SplitterBehavior(new ImRect(start, start + cross + axis * (grip - 2 * inset)), ImGui.GetID("##divider"),
            Vertical ? ImGuiAxis.Y : ImGuiAxis.X, ref first, ref second, minA, minB, inset);
        if (first != previous) fraction = first / usable;
        return new SplitPanes(origin, cross + axis * first, origin + axis * (first + grip), cross + axis * second,
            ImGui.GetID("##first"), ImGui.GetID("##second"), Bordered);
    }
}

/// <summary>Frame-local pane positions. Close the first child before opening the second.</summary>
public readonly ref struct SplitPanes
{
    private readonly Vector2 _firstPos, _firstSize, _secondPos, _secondSize;
    private readonly uint _firstId, _secondId;
    private readonly bool _border;

    internal SplitPanes(Vector2 firstPos, Vector2 firstSize, Vector2 secondPos, Vector2 secondSize,
        uint firstId, uint secondId, bool border)
    {
        _firstPos = firstPos;
        _firstSize = firstSize;
        _secondPos = secondPos;
        _secondSize = secondSize;
        _firstId = firstId;
        _secondId = secondId;
        _border = border;
    }

    /// <summary>Enter the left or top child.</summary>
    public WindowScope First() => Open(_firstPos, _firstSize, _firstId);

    /// <summary>Enter the right or bottom child.</summary>
    public WindowScope Second() => Open(_secondPos, _secondSize, _secondId);

    private WindowScope Open(Vector2 position, Vector2 size, uint id)
    {
        if (WindowScope.Hidden || size == default) return new WindowScope(default(ImGuiRaii.ChildDisposable0));
        ImGui.SetCursorScreenPos(position);
        return new WindowScope(ImGuiRaii.Child(id, size, _border ? ImGuiChildFlags.Borders : default));
    }
}
