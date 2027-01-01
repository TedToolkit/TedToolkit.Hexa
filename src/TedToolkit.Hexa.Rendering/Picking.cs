using System.Numerics;

namespace TedToolkit.Hexa.Rendering;

/// <summary>Nearest triangle hit on the rendered mesh, in world coordinates.</summary>
public readonly record struct PickHit(SceneNode Node, int Triangle, Vector3 Position, Vector3 Normal, float Distance);

internal readonly record struct Bounds(Vector3 Min, Vector3 Max)
{
    public static Bounds Empty => new(new(float.PositiveInfinity), new(float.NegativeInfinity));
    public Bounds Union(in Bounds b) => new(Vector3.Min(Min, b.Min), Vector3.Max(Max, b.Max));
    public Bounds World(in Matrix4x4 m)
    {
        var center = Vector3.Transform((Max + Min) * 0.5f, m);
        var e = (Max - Min) * 0.5f;
        var extent = Vector3.Abs(new Vector3(m.M11, m.M12, m.M13)) * e.X
            + Vector3.Abs(new Vector3(m.M21, m.M22, m.M23)) * e.Y
            + Vector3.Abs(new Vector3(m.M31, m.M32, m.M33)) * e.Z;
        return new(center - extent, center + extent);
    }

    public bool Hits(Vector3 origin, Vector3 direction, float far)
    {
        float near = 0;
        for (var axis = 0; axis < 3; axis++)
        {
            if (Min[axis] > Max[axis]) return false;
            var d = direction[axis];
            if (d == 0)
            {
                if (origin[axis] < Min[axis] || origin[axis] > Max[axis]) return false;
                continue;
            }
            var a = (Min[axis] - origin[axis]) / d;
            var b = (Max[axis] - origin[axis]) / d;
            near = MathF.Max(near, MathF.Min(a, b));
            far = MathF.Min(far, MathF.Max(a, b));
            if (near > far) return false;
        }
        return true;
    }
}

// Preorder BVH with escape links for stackless, allocation-free traversal.
internal sealed partial class BoundsTree
{
    private struct Branch
    {
        public Bounds Box;
        public int End, Item;
    }

    private const int TrianglesPerLeaf = 8;
    private readonly bool _triangles;
    private int _axis, _count;
    private readonly Comparison<int> _compare;
    internal int Capacity => _boxes.Length;
    private readonly Branch[] _branches;
    private Bounds[] _boxes;
    private readonly int[] _items;
    private int[]? _parents;
    internal long Bytes => (long)_branches.Length * System.Runtime.CompilerServices.Unsafe.SizeOf<Branch>()
        + (long)_boxes.Length * System.Runtime.CompilerServices.Unsafe.SizeOf<Bounds>() +
        ((long)_items.Length + (_parents?.Length ?? 0)) * sizeof(int);

    internal void Freeze()
    {
        _boxes = [];
    }

    internal BoundsTree(int size, bool triangles = false)
    {
        _compare = Compare;
        _triangles = triangles;
        int leaves = triangles ? (int)BitOperations.RoundUpToPowerOf2(
            (uint)((size + TrianglesPerLeaf - 1) / TrianglesPerLeaf)) : size;
        _branches = new Branch[checked(leaves * 2)];
        _boxes = new Bounds[size];
        _items = new int[size];
    }

    internal Bounds Root => _count == 0 ? Bounds.Empty : _branches[0].Box;
    internal void Set(int item, Bounds box) => _boxes[item] = box;
    internal void Build(int length)
    {
        _count = 0;
        var size = 0;
        for (var i = 0; i < length; i++)
            if (_boxes[i] != Bounds.Empty) _items[size++] = i;
        if (size > 0) Build(0, size);
    }

    private int Compare(int x, int y)
    {
        ref readonly var a = ref _boxes[x];
        ref readonly var b = ref _boxes[y];
        return (a.Min[_axis] + a.Max[_axis]).CompareTo(b.Min[_axis] + b.Max[_axis]);
    }

    private void Build(int first, int count)
    {
        ref var branch = ref _branches[_count++];
        bool split = count > (_triangles ? TrianglesPerLeaf : 1);
        branch.Item = split ? -1 : _triangles ? first : _items[first];
        var box = _boxes[_items[first]];
        for (int i = 1; i < count; i++) box = box.Union(_boxes[_items[first + i]]);
        branch.Box = box;
        if (split)
        {
            var span = box.Max - box.Min;
            _axis = span.X > span.Y ? 0 : 1;
            if (span.Z > span[_axis]) _axis = 2;
            _items.AsSpan(first, count).Sort(_compare);
            var mid = count / 2;
            Build(first, mid);
            Build(first + mid, count - mid);
        }
        // Only immutable triangle leaves use End as a range length.
        branch.End = _triangles && !split ? count : _count;
    }

    // Only the movable scene tree needs back-links. Reuse the sort scratch space
    // as an item-to-leaf table once construction has finished.
    internal void Track()
    {
        _parents ??= new int[_branches.Length];
        Array.Fill(_items, -1);
        for (int i = 0; i < _count; ++i)
        {
            ref readonly var b = ref _branches[i];
            if (b.Item >= 0) _items[b.Item] = i;
            else
            {
                _parents[i + 1] = i;
                _parents[_branches[i + 1].End] = i;
            }
        }
    }

    internal void Move(int item, in Bounds box, bool updateParents)
    {
        int index = _items[item];
        if (index < 0) return;
        _boxes[item] = _branches[index].Box = box;
        while (updateParents && index > 0)
        {
            index = _parents![index];
            ref var parent = ref _branches[index];
            var next = _branches[index + 1].Box.Union(_branches[_branches[index + 1].End].Box);
            if (parent.Box == next) break;
            parent.Box = next;
        }
    }

    internal void Refit()
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            ref var b = ref _branches[i];
            b.Box = b.Item >= 0 ? _boxes[b.Item] :
                _branches[i + 1].Box.Union(_branches[_branches[i + 1].End].Box);
        }
    }

    internal ReadOnlySpan<int> NextTriangles(ref int cursor, Vector3 origin, Vector3 direction, float far)
    {
        while (cursor < _count)
        {
            ref readonly var b = ref _branches[cursor++];
            if (b.Item >= 0)
            {
                if (b.Box.Hits(origin, direction, far)) return _items.AsSpan(b.Item, b.End);
            }
            else if (!b.Box.Hits(origin, direction, far)) cursor = b.End;
        }
        return default;
    }

    internal int Next(ref int cursor, Vector3 o, Vector3 d, float far)
    {
        while (cursor < _count)
        {
            ref readonly var b = ref _branches[cursor++];
            if (!b.Box.Hits(o, d, far)) cursor = b.End;
            else if (b.Item >= 0) return b.Item;
        }
        return -1;
    }
}

internal sealed class TriangleIndex
{
    private readonly Vector3[] _points;
    private readonly uint[] _indices;
    private readonly BoundsTree _tree;
    internal Bounds Box => _tree.Root;
    internal long Bytes => _tree.Bytes + (long)_points.Length * 3 * sizeof(float) + (long)_indices.Length * sizeof(uint);

    internal TriangleIndex(ReadOnlySpan<Vertex> vertices, ReadOnlySpan<uint> indices)
    {
        _points = new Vector3[vertices.Length];
        for (var i = 0; i < vertices.Length; i++) _points[i] = vertices[i].Position;
        _indices = indices.ToArray();
        _tree = new BoundsTree(indices.Length / 3, triangles: true);
        for (int i = 0; i < indices.Length; i += 3)
        {
            var a = _points[indices[i]];
            var b = _points[indices[i + 1]];
            var c = _points[indices[i + 2]];
            _tree.Set(i / 3, new Bounds(Vector3.Min(a, Vector3.Min(b, c)), Vector3.Max(a, Vector3.Max(b, c))));
        }
        _tree.Build(indices.Length / 3);
        _tree.Freeze();
    }

    internal int Hit(Vector3 origin, Vector3 direction, ref float distance, out Vector3 normal)
    {
        var cursor = 0;
        var result = -1;
        normal = default;
        while (true)
        {
            var candidates = _tree.NextTriangles(ref cursor, origin, direction, distance);
            if (candidates.IsEmpty) return result;
            foreach (int t in candidates)
            {
                var a = _points[_indices[3 * t]];
                var ab = _points[_indices[3 * t + 1]] - a;
                var ac = _points[_indices[3 * t + 2]] - a;
                var p = Vector3.Cross(direction, ac);
                var det = Vector3.Dot(ab, p);
                if (det == 0) continue;
                var s = origin - a;
                var u = Vector3.Dot(s, p) / det;
                if (u < 0 || u > 1) continue;
                var q = Vector3.Cross(s, ab);
                var v = Vector3.Dot(direction, q) / det;
                if (v < 0 || u + v > 1) continue;
                var hit = Vector3.Dot(ac, q) / det;
                if (!(hit >= 0 && hit < distance)) continue;
                result = t;
                distance = hit;
                normal = Vector3.Cross(ab, ac);
            }
        }
    }
}

public sealed partial class Scene
{
    private BoundsTree? _index;
    private int _pendingBounds, _pendingCount;

    private void MarkBounds(int index)
    {
        ref var node = ref _slots[index];
        if (_index is null || _structureDirty || node.Queued || node.Mesh?.HasBounds != true) return;
        node.Queued = true;
        node.Pending = _pendingBounds;
        _pendingBounds = index;
        ++_pendingCount;
    }

    internal BoundsTree SpatialIndex()
    {
        if (_index is null || _structureDirty)
        {
            if (_index is null || _index.Capacity < _end) _index = new BoundsTree(_slots.Length);
            // Keep a leaf for hidden geometry so revealing it only requires a refit.
            for (int i = 0; i < _end; i++)
            {
                ref var node = ref _slots[i];
                node.Queued = false;
                _index.Set(i, node.Mesh is { HasBounds: true } data ? data.Box.World(node.World) : Bounds.Empty);
            }
            _index.Build(_end);
            _index.Track();
            // Partition hidden leaves by their actual positions, then exclude
            // them from the active bounds even on the first camera move.
            if (ShownCount < _end - 1)
            {
                bool hidden = false;
                for (int i = 1; i < _end; i++)
                {
                    if (_slots[i].Shown || _slots[i].Mesh?.HasBounds != true) continue;
                    _index.Move(i, Bounds.Empty, false);
                    hidden = true;
                }
                if (hidden) _index.Refit();
            }
            _structureDirty = false;
            _pendingBounds = _pendingCount = 0;
        }
        else if (_pendingCount > 0)
        {
            // For a moving assembly a single bottom-up pass costs less than
            // walking from every changed leaf to the root independently.
            bool bulk = _pendingCount > _end / (1 + BitOperations.Log2((uint)_end));
            while (_pendingBounds != 0)
            {
                int i = _pendingBounds;
                ref var node = ref _slots[i];
                node.Queued = false;
                _pendingBounds = node.Pending;
                var box = node.Shown && node.Mesh is { HasBounds: true } data ? data.Box.World(node.World) : Bounds.Empty;
                _index.Move(i, box, !bulk);
            }
            if (bulk) _index.Refit();
            _pendingCount = 0;
        }
        return _index;
    }

    /// <summary>Query tracked, visible triangles. Distances are measured from the supplied world origin.</summary>
    public PickHit? Pick(Vector3 origin, Vector3 direction, float distance = float.PositiveInfinity)
    {
        if (!float.IsFinite(origin.LengthSquared())) throw new ArgumentException("A ray requires a finite origin.", nameof(origin));
        if (!(distance >= 0)) throw new ArgumentOutOfRangeException(nameof(distance));
        if (!(direction.LengthSquared() > 0) || !float.IsFinite(direction.LengthSquared()))
            throw new ArgumentException("A ray requires a finite direction.", nameof(direction));
        Resolve();
        var index = SpatialIndex();
        direction = Vector3.Normalize(direction);
        var cursor = 0;
        PickHit? best = null;
        while (true)
        {
            var i = index.Next(ref cursor, origin, direction, distance);
            if (i < 0) return best;
            ref readonly var node = ref _slots[i];
            if (!node.Shown || node.Picking == PickMode.Ignore || node.Mesh?.PickData is not { } mesh ||
                !Matrix4x4.Invert(node.World, out var inverse)) continue;
            // Leave the inverse-transformed direction unnormalized to preserve world distance.
            var triangle = mesh.Hit(Vector3.Transform(origin, inverse),
                Vector3.TransformNormal(direction, inverse), ref distance, out var normal);
            if (triangle < 0) continue;
            if (node.Picking == PickMode.Occlude) { best = null; continue; }
            normal = Vector3.Normalize(Vector3.TransformNormal(normal, Matrix4x4.Transpose(inverse)));
            if (node.World.GetDeterminant() < 0) normal = -normal;
            best = new PickHit(new SceneNode(this, i, node.Generation), triangle,
                origin + direction * distance, normal, distance);
        }
    }
}
