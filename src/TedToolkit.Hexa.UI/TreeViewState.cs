namespace TedToolkit.Hexa.UI;

/// <summary>One single-line row in parent-first order. Root items have depth zero.</summary>
public readonly record struct TreeItem(int Key, string Label, int Depth = 0);

/// <summary>Application-owned tree snapshot, expansion and pending reveal for one view.</summary>
public sealed class TreeViewState
{
    private struct Node(TreeItem item, int parent)
    {
        internal readonly TreeItem Item = item;
        internal readonly int Parent = parent;
        internal bool Expanded;
        internal int Row;
    }

    private Node[] _nodes = [];
    private Dictionary<int, int> _indices = new();
    private int[] _rows = [];
    private int _count;
    private bool _dirty;
    private int? _reveal;

    /// <summary>Number of rows after collapse, before clipping.</summary>
    public int VisibleCount
    {
        get
        {
            if (_dirty) Rebuild();
            return _count;
        }
    }

    /// <summary>Number of rows submitted during the last draw, including navigation targets.</summary>
    public int SubmittedCount { get; internal set; }

    /// <summary>Copy a new snapshot after filtering or reordering. Surviving keys keep their expansion.</summary>
    public void SetItems(ReadOnlySpan<TreeItem> items)
    {
        var indices = new Dictionary<int, int>(items.Length);
        var nodes = new Node[items.Length];
        // Reuse the visible-row buffer as the ancestor stack during construction.
        var rows = new int[items.Length];
        for (var i = 0; i < items.Length; i++)
        {
            var item = items[i];
            if (item.Depth < 0 || item.Depth > (i == 0 ? 0 : items[i - 1].Depth + 1))
                throw new ArgumentException("Start at depth zero and do not skip a parent.", nameof(items));
            if (item.Label is null || item.Label.AsSpan().IndexOfAny('\r', '\n', '\0') >= 0)
                throw new ArgumentException("Supply a single-line label for each tree item.", nameof(items));
            if (!indices.TryAdd(item.Key, i))
                throw new ArgumentException($"Duplicate tree key {item.Key}.", nameof(items));
            nodes[i] = new Node(item, item.Depth == 0 ? -1 : rows[item.Depth - 1]);
            if (_indices.TryGetValue(item.Key, out int old)) nodes[i].Expanded = _nodes[old].Expanded;
            rows[item.Depth] = i;
        }

        _nodes = nodes;
        _indices = indices;
        _rows = rows;
        _dirty = true;
        if (_reveal is int key && !Reveal(key)) _reveal = null;
    }

    /// <summary>Whether the key is present in the snapshot, even below a collapsed ancestor.</summary>
    public bool Contains(int key) => _indices.ContainsKey(key);

    /// <summary>Read the expanded state of a group.</summary>
    public bool IsExpanded(int key) => _indices.TryGetValue(key, out var i) && HasChildren(i) && _nodes[i].Expanded;

    /// <summary>Change a group without editing selection. Returns false for missing keys and leaves.</summary>
    public bool SetExpanded(int key, bool expanded)
    {
        if (!_indices.TryGetValue(key, out int i) || !HasChildren(i)) return false;
        if (_nodes[i].Expanded != expanded)
        {
            _nodes[i].Expanded = expanded;
            _dirty = true;
        }
        return true;
    }

    /// <summary>Expand ancestors and request focus and scrolling on the next visible draw.
    /// Returns false for a missing key. Selection stays with the caller.</summary>
    public bool Reveal(int key)
    {
        if (!_indices.TryGetValue(key, out int i)) return false;
        for (int p = _nodes[i].Parent; p >= 0; p = _nodes[p].Parent)
            SetExpanded(_nodes[p].Item.Key, true);
        _reveal = key;
        return true;
    }

    private void Rebuild()
    {
        _count = 0;
        for (int i = 0; i < _nodes.Length; i++)
        {
            ref var node = ref _nodes[i];
            var parent = node.Parent;
            bool visible = parent < 0 || (_nodes[parent].Row >= 0 && _nodes[parent].Expanded);
            node.Row = visible ? _count : -1;
            if (visible) _rows[_count++] = i;
        }
        _dirty = false;
    }

    internal int TakeReveal()
    {
        if (_reveal is not int key) return -1;
        _reveal = null;
        return _nodes[_indices[key]].Row;
    }

    internal bool HasChildren(int index) => index + 1 < _nodes.Length && _nodes[index + 1].Parent == index;
    internal int IndexAt(int row) => _rows[row];
    internal TreeItem ItemAt(int index) => _nodes[index].Item;
    internal bool ExpandedAt(int index) => _nodes[index].Expanded;

    internal void Navigate(int index, bool right)
    {
        ref var node = ref _nodes[index];
        if (HasChildren(index) && node.Expanded != right)
            SetExpanded(node.Item.Key, right);
        else if (right && HasChildren(index))
            Reveal(_nodes[index + 1].Item.Key);
        else if (!right && node.Parent >= 0)
            Reveal(_nodes[node.Parent].Item.Key);
    }
}
