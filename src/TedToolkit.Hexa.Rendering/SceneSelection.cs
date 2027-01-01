using System.Numerics;

namespace TedToolkit.Hexa.Rendering;

/// <summary>How a click or rectangle changes selection membership.</summary>
public enum SelectionMode
{
    /// <summary>Clear the previous set first.</summary>
    Replace,
    /// <summary>Include new occurrences.</summary>
    Add,
    /// <summary>Invert membership of each hit.</summary>
    Toggle,
}

/// <summary>Ordered selection for one scene. The last added occurrence is primary.</summary>
public sealed class SceneSelection
{
    private readonly List<SceneNode> _nodes = new();
    private readonly HashSet<SceneNode> _members = new();
    private long _membership = -1, _picking, _epoch;

    /// <summary>Keep one selection per scene.</summary>
    public SceneSelection(Scene scene) => Scene = scene ?? throw new ArgumentNullException(nameof(scene));
    /// <summary>Scene queried by clicks and rectangles.</summary>
    public Scene Scene { get; }
    /// <summary>Number of selected occurrences.</summary>
    public int Count => _nodes.Count;
    /// <summary>Selected occurrence in insertion order.</summary>
    public SceneNode this[int index] => _nodes[index];
    /// <summary>Target for single-object tools.</summary>
    public SceneNode? Primary => Count == 0 ? null : _nodes[^1];
    /// <summary>Changes on membership edits.</summary>
    public long Revision { get; private set; }
    /// <summary>Test occurrence identity, including its generation.</summary>
    public bool Contains(SceneNode node) => _members.Contains(node);

    /// <summary>Clear all selected occurrences, retaining storage.</summary>
    public void Clear()
    {
        if (Count == 0) return;
        _nodes.Clear();
        _members.Clear();
        Revision++;
    }

    /// <summary>Remove retired, hidden and disabled occurrences before using the set outside a viewport.</summary>
    public void Prune()
    {
        // Poses and materials cannot remove a member. Other views may already
        // have resolved the edits, so compare revisions rather than dirty flags.
        long epoch = ResourceEpoch.Current;
        if (_membership == Scene.Membership && _picking == Scene.PickingRevision && _epoch == epoch) return;
        (_membership, _picking, _epoch) = (Scene.Membership, Scene.PickingRevision, epoch);
        int kept = 0;
        for (int i = 0; i < Count; i++)
        {
            var node = _nodes[i];
            if (Selectable(node))
            {
                if (i != kept) _nodes[kept] = node;
                kept++;
            }
            else _members.Remove(node);
        }
        if (kept == Count) return;
        _nodes.RemoveRange(kept, Count - kept);
        Revision++;
    }

    private bool Selectable(SceneNode node) => node.Owner == Scene && node.IsAlive && node.IsVisible &&
        node.Picking == PickMode.Select && node.Mesh is not { IsDisposed: true };

    /// <summary>Apply a tree or click result. A null replacement clears the selection.</summary>
    public void Select(SceneNode? node, SelectionMode mode = SelectionMode.Replace)
    {
        if (node is { } candidate && !Selectable(candidate)) return;
        if (mode == SelectionMode.Replace) Clear();
        if (node is { } hit)
        {
            Include(hit, mode);
            if (_members.Count != Count) _nodes.Remove(hit);
        }
    }

    internal void Include(SceneNode node, SelectionMode mode)
    {
        if (_members.Add(node)) _nodes.Add(node);
        else if (mode == SelectionMode.Toggle) _members.Remove(node);
        else return;
        Revision++;
    }

    /// <summary>Select shown mesh boxes crossing a rectangle in normalized top-left panel coordinates.
    /// This conservative volume test includes occluded parts. It does not read the depth buffer.</summary>
    public void Rectangle(in Matrix4x4 camera, Vector2 start, Vector2 end, SelectionMode mode = SelectionMode.Replace)
    {
        var low = Vector2.Max(Vector2.Zero, Vector2.Min(start, end));
        var high = Vector2.Min(Vector2.One, Vector2.Max(start, end));
        var span = high - low;
        if (!(span.X > 0 && span.Y > 0)) return;
        var center = (low + high - Vector2.One) * new Vector2(1, -1);
        var crop = Matrix4x4.CreateTranslation(-center.X, -center.Y, 0) *
            Matrix4x4.CreateScale(1 / span.X, 1 / span.Y, 1);
        if (mode == SelectionMode.Replace) Clear();
        else Prune();
        Scene.SelectBox(new Frustum(camera * crop), this, mode);
        // Each occurrence is visited once. Compact survivors once instead of
        // shifting the tail of the list after every individual removal.
        if (_members.Count == Count) return;
        int kept = 0;
        for (int i = 0; i < Count && kept < _members.Count; i++)
        {
            var node = _nodes[i];
            if (!_members.Contains(node)) continue;
            if (kept != i) _nodes[kept] = node;
            kept++;
        }
        _nodes.RemoveRange(kept, Count - kept);
    }

    /// <summary>Projected world box of a selected mesh, in normalized top-left coordinates.</summary>
    public bool TryGetRectangle(int index, in Matrix4x4 camera, out Vector2 min, out Vector2 max)
    {
        min = Vector2.One;
        max = Vector2.Zero;
        var node = _nodes[index];
        if (!Selectable(node) || node.Mesh is not { HasBounds: true } mesh) return false;
        var box = Scene.WorldBounds(node.Index, mesh.Box);
        if (new Frustum(camera).Classify(box) == Frustum.Relation.Outside) return false;
        for (int i = 0; i < 8; i++)
        {
            var corner = new Vector4((i & 1) == 0 ? box.Min.X : box.Max.X,
                (i & 2) == 0 ? box.Min.Y : box.Max.Y, (i & 4) == 0 ? box.Min.Z : box.Max.Z, 1);
            var p = Vector4.Transform(corner, camera);
            if (!(p.W > 0)) return false;
            var uv = new Vector2(p.X, -p.Y) * (0.5f / p.W) + new Vector2(0.5f);
            min = Vector2.Min(min, uv);
            max = Vector2.Max(max, uv);
        }
        return true;
    }
}

public sealed partial class Scene
{
    internal long PickingRevision { get; private set; }
    private int[] _boxOrder = [];
    private long _orderedMembership = -1;

    internal void SetPicking(int index, PickMode mode)
    {
        if (_parts[index].Picking == mode) return;
        _parts[index].Picking = mode;
        PickingRevision++;
    }

    internal void SelectBox(in Frustum volume, SceneSelection selection, SelectionMode mode)
    {
        Resolve();
        if (ShownCount >= 1024 && TrySparseBox(volume, selection, mode)) return;
        for (int i = First; i != 0; i = Next(i, _parts[i].Shown))
        {
            ref readonly var part = ref _parts[i];
            if (!part.Shown || part.Picking != PickMode.Select ||
                part.Mesh is not { HasBounds: true, IsDisposed: false } mesh) continue;
            if (volume.Classify(WorldBounds(i, mesh.Box)) != Frustum.Relation.Outside)
                selection.Include(NodeAt(i), mode);
        }
    }

    // Preserve hierarchy order (and thus the primary) across BVH rebuilds.
    // For dense hits, fall back to the ordered walk before applying any changes.
    private bool TrySparseBox(in Frustum volume, SceneSelection selection, SelectionMode mode)
    {
        var tree = SpatialIndex();
        if (volume.Classify(tree.Root) == Frustum.Relation.Inside) return false;
        if (_orderedMembership != Membership)
        {
            if (_boxOrder.Length < Capacity) _boxOrder = new int[Capacity];
            int rank = 0;
            for (int i = First; i != 0; i = Next(i)) _boxOrder[i] = rank++;
            _orderedMembership = Membership;
        }
        Span<long> hits = stackalloc long[256];
        int count = 0, cursor = 0;
        while (true)
        {
            int i = tree.NextBox(ref cursor, volume);
            if (i < 0) break;
            if (_parts[i].Picking != PickMode.Select || _parts[i].Mesh is not { IsDisposed: false }) continue;
            if (count == hits.Length) return false;
            hits[count++] = ((long)_boxOrder[i] << 32) | (uint)i;
        }
        var ordered = hits[..count];
        ordered.Sort();
        foreach (long hit in ordered) selection.Include(NodeAt((int)hit), mode);
        return true;
    }
}

internal sealed partial class BoundsTree
{
    internal int NextBox(ref int cursor, in Frustum volume)
    {
        while (cursor < _count)
        {
            ref readonly var branch = ref _branches[cursor++];
            if (volume.Classify(branch.Box) == Frustum.Relation.Outside)
            {
                if (branch.Item < 0) cursor = branch.End;
            }
            else if (branch.Item >= 0) return branch.Item;
        }
        return -1;
    }
}
