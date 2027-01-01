using System.Numerics;

using Hexa.NET.ImGui;
using TedToolkit.Hexa.Raii;

namespace TedToolkit.Hexa.UI;

/// <summary>Application-owned height index for one scrolling history, independent of the row renderer.</summary>
public sealed class VariableRowIndex
{
    private readonly float _estimate;
    private int[] _keys = [];
    private struct Entry
    {
        internal double Sum;
        internal float Height;
        internal uint Layout;
    }

    private Entry[] _entries = [];
    private uint _layout = 1;
    private Dictionary<int, int> _indices = new();
    private float _width, _font, _spacing, _offset;
    private bool _restore, _end, _active;

    /// <summary>Supply an estimated row height including vertical spacing.</summary>
    public VariableRowIndex(float estimatedHeight)
    {
        if (!float.IsFinite(estimatedHeight) || estimatedHeight < 1) throw new ArgumentOutOfRangeException(nameof(estimatedHeight));
        _estimate = estimatedHeight;
    }

    /// <summary>Number of entries in the snapshot.</summary>
    public int Count => _keys.Length;
    /// <summary>Key at the reading position, or null for an empty list.</summary>
    public int? AnchorKey { get; private set; }
    /// <summary>Rows visited in the latest enumeration including overscan.</summary>
    public int SubmittedCount { get; internal set; }

    /// <summary>Copy a new key order and keep measurements for surviving entries.</summary>
    public void SetItems(ReadOnlySpan<int> keys)
    {
        EnsureIdle();
        var indices = new Dictionary<int, int>(keys.Length);
        var entries = new Entry[keys.Length + 1];
        for (int i = 0; i < keys.Length; i++)
        {
            if (!indices.TryAdd(keys[i], i)) throw new ArgumentException("Row keys must be unique.", nameof(keys));
            entries[i + 1].Height = _indices.TryGetValue(keys[i], out int old) ? At(old + 1).Height : _estimate;
        }
        if (AnchorKey is int anchor && !indices.ContainsKey(anchor))
        {
            int old = _indices[anchor];
            AnchorKey = null;
            for (int i = old + 1; i < Count && AnchorKey is null; i++)
                if (indices.ContainsKey(_keys[i])) AnchorKey = _keys[i];
            for (int i = old - 1; i >= 0 && AnchorKey is null; i--)
                if (indices.ContainsKey(_keys[i])) AnchorKey = _keys[i];
            _offset = 0;
        }
        _keys = keys.ToArray();
        _indices = indices;
        _entries = entries;
        for (int i = 1; i <= Count; i++)
        {
            entries[i].Layout = _layout;
            entries[i].Sum += entries[i].Height;
            int parent = i + (i & -i);
            if (parent <= Count) entries[parent].Sum += entries[i].Sum;
        }
        _restore = true;
    }

    /// <summary>Invalidate a changed row. Optionally provide a known replacement height including spacing.</summary>
    public void Invalidate(int key, float? height = null)
    {
        EnsureIdle();
        float next = height ?? _estimate;
        if (!float.IsFinite(next) || next < 1) throw new ArgumentOutOfRangeException(nameof(height));
        int index = _indices[key];
        if (Measure(index, next) == 0) return;
        if (AnchorKey is int anchor && index < _indices[anchor]) _restore = true;
    }

    /// <summary>Jump to the latest entry on the next visible frame.</summary>
    public void ScrollToEnd() => _end = true;

    private void EnsureIdle()
    {
        if (_active) throw new InvalidOperationException("Finish the current row enumeration first.");
    }

    // A one-based Fenwick entry spans lowbit(i) rows. After a resize, initialize
    // only the entries touched by lookup and measurement in the new layout.
    private ref Entry At(int i)
    {
        ref var entry = ref _entries[i];
        if (entry.Layout != _layout)
        {
            entry.Layout = _layout;
            entry.Height = _estimate;
            entry.Sum = (double)_estimate * (i & -i);
        }
        return ref entry;
    }

    internal int Key(int row) => _keys[row];
    internal float Measure(int row, float height)
    {
        ref var entry = ref At(row + 1);
        double delta = (double)height - entry.Height;
        if (delta == 0) return 0;
        entry.Height = height;
        for (int i = row + 1; i <= Count; i += i & -i) At(i).Sum += delta;
        return (float)delta;
    }

    internal float Top(int row)
    {
        double sum = 0;
        for (int i = row; i > 0; i -= i & -i) sum += At(i).Sum;
        return (float)sum;
    }

    private int Find(float y)
    {
        int row = 0;
        double remaining = y;
        for (int bit = 1 << BitOperations.Log2((uint)Count); bit != 0; bit >>= 1)
        {
            int next = row + bit;
            if (next > Count) continue;
            double sum = At(next).Sum;
            if (sum <= remaining)
            {
                remaining -= sum;
                row = next;
            }
        }
        return Math.Min(row, Count - 1);
    }

    internal (int Anchor, bool Tail) Begin(bool follow, float scroll, float height)
    {
        EnsureIdle();
        SubmittedCount = 0;
        float width = ImGui.GetContentRegionAvail().X;
        float font = ImGui.GetFontSize();
        float spacing = ImGui.GetStyle().ItemSpacing.Y;
        if (width != _width || font != _font || spacing != _spacing)
        {
            (_width, _font, _spacing) = (width, font, spacing);
            if (unchecked(++_layout) == 0)
            {
                Array.Clear(_entries);
                _layout = 1;
            }
            _restore = true;
        }
        bool tail = _end || (follow && scroll >= ImGui.GetScrollMaxY() - 1);
        _end = false;
        int anchor;
        if (!tail && _restore && AnchorKey is int key) anchor = _indices[key];
        else
        {
            float y = tail ? MathF.Max(0, Top(Count) - height) : scroll;
            anchor = Find(y);
            _offset = y - Top(anchor);
        }
        AnchorKey = Key(anchor);
        _restore = false;
        _active = true;
        return (anchor, tail);
    }

    internal float AnchorPosition(int row) => Top(row) + Math.Clamp(_offset, 0, At(row + 1).Height - 1);
    internal void End() => _active = false;
}

public readonly ref partial struct Ui
{
    /// <summary>Enumerate measured rows in a dedicated scrolling child. Each row gets its stable ID.</summary>
    public VariableRows VariableRows(VariableRowIndex index, bool followEnd = false, int overscan = 2) =>
        new(index, followEnd, overscan);
}

/// <summary>Frame-local range over variable-height content.</summary>
public readonly ref struct VariableRows
{
    private readonly VariableRowIndex _index;
    private readonly bool _follow;
    private readonly int _overscan;

    internal VariableRows(VariableRowIndex index, bool follow, int overscan)
    {
        ArgumentNullException.ThrowIfNull(index);
        if (overscan < 0) throw new ArgumentOutOfRangeException(nameof(overscan));
        (_index, _follow, _overscan) = (index, follow, overscan);
    }

    /// <summary>Use foreach to balance the last item on early exit.</summary>
    public Enumerator GetEnumerator() => WindowScope.Hidden || _index is null ? default : new(_index, _follow, _overscan);

    /// <summary>Measures native cursor advancement and reserves the skipped prefix and suffix.</summary>
    public ref struct Enumerator
    {
        private VariableRowIndex? _index;
        private ImGuiRaii.IDDisposable0 _key;
        private readonly float _origin, _scroll;
        private float _bottom;
        private readonly int _anchor;
        private readonly bool _tail;
        private int _extra;
        private float _start;
        /// <summary>Index into the application's current row order.</summary>
        public int Current { get; private set; }

        internal Enumerator(VariableRowIndex index, bool follow, int overscan)
        {
            if (index.Count == 0) { index.SubmittedCount = 0; return; }
            _origin = ImGui.GetCursorPosY();
            _scroll = ImGui.GetScrollY();
            float height = MathF.Max(1, ImGui.GetWindowHeight() - _origin * 2);
            (_anchor, _tail) = index.Begin(follow, _scroll, height);
            _index = index;
            _bottom = _origin + index.AnchorPosition(_anchor) + height;
            _extra = overscan;
            Current = Math.Max(0, _anchor - overscan) - 1;
            _start = _origin + index.Top(Current + 1);
            ImGui.SetCursorPosY(_start);
        }

        /// <summary>Advance through visible rows and the requested overscan.</summary>
        public bool MoveNext()
        {
            if (_index is null) return false;
            FinishRow();
            // A cold estimate can undershoot the final rows on every frame of a resize.
            // Finish the predicted tail so its true bottom drives the next scroll target.
            if (Current + 1 >= _index.Count || (!_tail && _start >= _bottom && _extra-- <= 0))
            {
                Dispose();
                return false;
            }
            Current++;
            _key = ImGuiRaii.ID(_index.Key(Current));
            _index.SubmittedCount++;
            return true;
        }

        private void FinishRow()
        {
            if (!_key.Succeed) return;
            _key.Dispose();
            _key = default;
            float next = ImGui.GetCursorPosY();
            if (next <= _start)
            {
                next = _start + 1;
                ImGui.SetCursorPosY(next);
                ImGui.Dummy(Vector2.Zero);
                next = ImGui.GetCursorPosY();
            }
            float delta = _index!.Measure(Current, next - _start);
            if (Current < _anchor) _bottom += delta;
            _start = next;
        }

        /// <summary>Close the current row and preserve the reader's position.</summary>
        public void Dispose()
        {
            if (_index is null) return;
            FinishRow();
            var index = _index;
            _index = null;
            index.End();
            float total = index.Top(index.Count);
            if (Current + 1 < index.Count)
            {
                ImGui.SetCursorPosY(_origin + total - ImGui.GetStyle().ItemSpacing.Y);
                ImGui.Dummy(Vector2.Zero);
            }
            float target = _tail ? total : index.AnchorPosition(_anchor);
            if (MathF.Abs(target - _scroll) >= 0.5f) ImGui.SetScrollY(target);
        }
    }
}
