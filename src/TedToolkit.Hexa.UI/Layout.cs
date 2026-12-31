using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI;

/// <summary>A reusable view. Construct once and keep application state on the view.</summary>
public abstract class Component
{
    /// <summary>Returns preferred size without submitting items or mutating state.</summary>
    public abstract Vector2 Measure(float availableWidth);

    /// <summary>Submits this view once at the current cursor within the assigned size.</summary>
    public abstract void Draw(Vector2 size);
}

/// <summary>Position of a stack layer within the largest child extent.</summary>
public enum Anchor
{
    /// <summary>Align to the top left.</summary>
    TopLeft,
    /// <summary>Center at the top.</summary>
    Top,
    /// <summary>Align to the top right.</summary>
    TopRight,
    /// <summary>Center on the left.</summary>
    Left,
    /// <summary>Center on both axes.</summary>
    Center,
    /// <summary>Center on the right.</summary>
    Right,
    /// <summary>Align to the bottom left.</summary>
    BottomLeft,
    /// <summary>Center at the bottom.</summary>
    Bottom,
    /// <summary>Align to the bottom right.</summary>
    BottomRight,
}

internal enum LayoutMode { Wrap, Grid, Stack }

/// <summary>A local grid, wrapping flow or layer stack. Keep one mutable local until Draw completes.</summary>
public ref struct Layout
{
    /// <summary>Maximum number of children per local layout.</summary>
    public const int Capacity = DeferredRow.Capacity;

    [InlineArray(Capacity)]
    private struct Items { private Entry _first; }

    private struct Entry
    {
        public Component? View;
        public int Key;
        public string? Text;
        public ButtonData Action;
        public int Span;
        public Anchor Anchor;
        public Vector2 Position;
        public Vector2 Size;
    }

    private Items _items;
    private int _count;
    private int? _clicked;
    private RowState _state;
    private readonly LayoutMode _mode;
    private readonly float? _gap;
    private readonly float _minWidth;
    private readonly int _columns;
    private readonly ReadOnlySpan<int> _weights;

    internal Layout(LayoutMode mode, float? gap, float minWidth = 1, int columns = 0,
        ReadOnlySpan<int> weights = default)
    {
        if (!float.IsFinite(minWidth) || minWidth < 1)
            throw new ArgumentOutOfRangeException(nameof(minWidth));
        _mode = mode;
        _gap = LayoutGap.Validate(gap);
        _minWidth = minWidth;
        _columns = columns;
        _weights = weights;
    }

    /// <summary>Queues a persistent view with a stable scoped ID.</summary>
    public void Add(int key, Component view, int span = 1, Anchor anchor = default)
    {
        ArgumentNullException.ThrowIfNull(view);
        ref var item = ref Append(span, anchor);
        item.Key = key;
        item.View = view;
    }

    /// <summary>Queues a single-line, pointer-transparent label.</summary>
    public void Text(string text, int span = 1, Anchor anchor = default)
    {
        DeferredRow.ValidateLabel(text);
        Append(span, anchor).Text = text;
    }

    /// <summary>Queues a native button. Read its result after Draw.</summary>
    [UnscopedRef]
    public RowButton Button(string label, int span = 1, Anchor anchor = default, float minWidth = 0)
    {
        DeferredRow.ValidateLabel(label);
        if (!float.IsFinite(minWidth) || minWidth < 0)
            throw new ArgumentOutOfRangeException(nameof(minWidth));
        var button = new ButtonBuilder(label);
        ref var item = ref Append(span, anchor);
        item.Size.X = minWidth;
        item.Action.Button = button;
        return new RowButton(new(in _state, ref item.Action));
    }

    [UnscopedRef]
    private ref Entry Append(int span, Anchor anchor)
    {
        EnsureCollecting();
        if (_count == Capacity)
            throw new InvalidOperationException("Layout capacity exceeded. Split the layout.");
        if (span < 1 || (span != 1 && _mode != LayoutMode.Grid))
            throw new ArgumentOutOfRangeException(nameof(span));
        if (!Enum.IsDefined(anchor) || (anchor != default && _mode != LayoutMode.Stack))
            throw new ArgumentOutOfRangeException(nameof(anchor));
        ref var item = ref _items[_count++];
        item.Span = span;
        item.Anchor = anchor;
        return ref item;
    }

    private readonly void EnsureCollecting()
    {
        if (_state != RowState.Collecting)
            throw new InvalidOperationException("Layout already submitted.");
    }

    /// <summary>Index of the activated button among all declarations, or null. Read after Draw.</summary>
    public readonly int? ClickedIndex => _state == RowState.Complete ? _clicked :
        throw new InvalidOperationException("Draw the layout before reading results.");

    internal static float AvailableWidth(float? width)
    {
        if (width is { } value && (!float.IsFinite(value) || value < 1))
            throw new ArgumentOutOfRangeException(nameof(width));
        return MathF.Max(1, MathF.Floor(width ?? ImGui.GetContentRegionAvail().X));
    }

    /// <summary>Measures all children, then submits each once. Returns the reserved size.</summary>
    public Vector2 Draw(float? width = null)
    {
        EnsureCollecting();
        var available = AvailableWidth(width);
        _state = RowState.Drawing;
        Span<Entry> items = _items[.._count];
        var size = Vector2.Zero;
        if (!items.IsEmpty)
        {
            size = Arrange(items, available);
            _clicked = Submit(items, size, _mode == LayoutMode.Stack);
        }
        _state = RowState.Complete;
        return size;
    }

    private readonly Vector2 Arrange(scoped Span<Entry> items, float width)
    {
        var style = ImGui.GetStyle();
        var gap = _gap.HasValue ? new Vector2(_gap.Value) : style.ItemSpacing;
        var columns = _columns;
        if (_mode == LayoutMode.Grid)
        {
            if (columns == 0)
                columns = Math.Max(1, (int)((width + gap.X) / (_minWidth + gap.X)));
            // Reserve at least one pixel per cell even in a nearly collapsed pane.
            columns = Math.Min(columns, (int)width);
            if (columns > 1)
                gap.X = Math.Min(gap.X, MathF.Floor((width - columns) / (columns - 1)));
        }
        var remaining = width - gap.X * (columns - 1) - columns;
        var weightSum = _weights.IsEmpty ? columns : Sum(_weights[..columns]);
        var column = 0;
        var cursor = Vector2.Zero;
        var extent = Vector2.Zero;
        foreach (ref var item in items)
        {
            var limit = width;
            if (_mode == LayoutMode.Grid)
            {
                var span = Math.Min(columns, item.Span);
                if (span > columns - column)
                {
                    column = 0;
                    cursor.Y = extent.Y + gap.Y;
                }
                cursor.X = Boundary(column, remaining, gap.X, weightSum);
                column += span;
                limit = Boundary(column, remaining, gap.X, weightSum) - gap.X - cursor.X;
            }

            var preferred = item.View is { } view ? view.Measure(limit) :
                item.Text is { } text ? ImGui.CalcTextSize(text) :
                new Vector2(Math.Max(item.Size.X, item.Action.Button.Measure(style.FramePadding.X)), ImGui.GetFrameHeight());
            if (!float.IsFinite(preferred.X) || !float.IsFinite(preferred.Y) || preferred.X < 0 || preferred.Y < 0)
                throw new InvalidOperationException("Invalid component size.");
            item.Size = new Vector2(_mode == LayoutMode.Grid ? limit : Math.Clamp(MathF.Ceiling(preferred.X), 1, limit),
                MathF.Max(1, MathF.Ceiling(preferred.Y)));
            if (_mode == LayoutMode.Wrap && cursor.X > 0 && cursor.X + item.Size.X > width)
                cursor = new Vector2(0, extent.Y + gap.Y);
            item.Position = cursor;
            extent = Vector2.Max(extent, cursor + item.Size);
            if (_mode == LayoutMode.Wrap)
                cursor.X += item.Size.X + gap.X;
        }
        if (_mode == LayoutMode.Grid)
            extent.X = width;
        if (_mode == LayoutMode.Stack)
        {
            foreach (ref var item in items)
            {
                var space = extent - item.Size;
                var center = new Vector2(MathF.Floor(space.X / 2), MathF.Floor(space.Y / 2));
                item.Position = item.Anchor switch
                {
                    Anchor.Top => new(center.X, 0),
                    Anchor.TopRight => new(space.X, 0),
                    Anchor.Left => new(0, center.Y),
                    Anchor.Center => center,
                    Anchor.Right => new(space.X, center.Y),
                    Anchor.BottomLeft => new(0, space.Y),
                    Anchor.Bottom => new(center.X, space.Y),
                    Anchor.BottomRight => space,
                    _ => Vector2.Zero,
                };
            }
        }
        return extent;
    }

    private readonly float Boundary(int column, float width, float gap, long total)
    {
        var before = _weights.IsEmpty ? column : Sum(_weights[..column]);
        return (float)Math.Round((double)width * before / total) + (gap + 1) * column;
    }

    private static long Sum(ReadOnlySpan<int> weights)
    {
        long total = 0;
        foreach (var weight in weights)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(weight);
            total += weight;
        }
        return total;
    }

    private static int? Submit(Span<Entry> items, Vector2 size, bool stack)
    {
        int? clicked = null;
        var origin = ImGui.GetCursorScreenPos();
        using var group = ImGuiRaii.Group();
        for (var index = 0; index < items.Length; index++)
        {
            ref var item = ref items[index];
            var start = origin + item.Position;
            ImGui.SetCursorScreenPos(start);
            using var clip = ImGuiRaii.ClipRect(start, start + item.Size, true);
            var covered = stack && Covered(items[(index + 1)..], ImGui.GetMousePos() - origin);
            // A disabled item alone can still claim the hover ID before a later layer submits.
            using var overlap = ImGuiRaii.ItemFlag((ImGuiItemFlags)ImGuiItemFlagsPrivate.AllowOverlap, true, enable: covered);
            using var alpha = ImGuiRaii.StyleVar(ImGuiStyleVar.DisabledAlpha, 1f, enable: covered);
            using var blocked = ImGuiRaii.Disabled(enable: covered);
            if (item.View is { } view)
            {
                using var id = ImGuiRaii.ID(item.Key);
                using var content = ImGuiRaii.Group();
                using var width = ImGuiRaii.ItemWidth(item.Size.X);
                view.Draw(item.Size);
            }
            else if (item.Text is { } text)
            {
                using var unwrapped = ImGuiRaii.TextWrapPos(-1);
                ImGui.TextUnformatted(text);
            }
            else
            {
                item.Action.Activation = item.Action.Button.Submit(item.Size.X);
                if (item.Action.Activation.Clicked)
                    clicked = index;
            }
        }
        ImGui.SetCursorScreenPos(origin);
        ImGui.Dummy(size);
        return clicked;
    }

    private static bool Covered(ReadOnlySpan<Entry> above, Vector2 mouse)
    {
        foreach (ref readonly var item in above)
        {
            var p = mouse - item.Position;
            if (item.Text is null && p.X >= 0 && p.Y >= 0 && p.X < item.Size.X && p.Y < item.Size.Y)
                return true;
        }
        return false;
    }
}
