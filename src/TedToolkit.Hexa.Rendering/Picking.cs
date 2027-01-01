using System.Numerics;
using System.Runtime.InteropServices;

namespace TedToolkit.Hexa.Rendering;

/// <summary>Nearest triangle hit on the rendered mesh, in world coordinates.</summary>
public readonly record struct PickHit(SceneNode Node, int Triangle, Vector3 Position, Vector3 Normal, float Distance);

internal readonly record struct Bounds(Vector3 Min, Vector3 Max)
{
    public static Bounds Empty => new(new(float.PositiveInfinity), new(float.NegativeInfinity));
    public Bounds Union(in Bounds b) => new(Vector3.Min(Min, b.Min), Vector3.Max(Max, b.Max));
    public bool Hits(Vector3 origin, Vector3 direction, float far)
    {
        float near = 0;
        return Clip(Min.X, Max.X, origin.X, direction.X, ref near, ref far)
            && Clip(Min.Y, Max.Y, origin.Y, direction.Y, ref near, ref far)
            && Clip(Min.Z, Max.Z, origin.Z, direction.Z, ref near, ref far);
    }

    private static bool Clip(float min, float max, float origin, float direction, ref float near, ref float far)
    {
        if (min > max) return false;
        if (direction == 0) return origin >= min && origin <= max;
        var a = (min - origin) / direction;
        var b = (max - origin) / direction;
        near = MathF.Max(near, MathF.Min(a, b));
        far = MathF.Min(far, MathF.Max(a, b));
        return near <= far;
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
    private int _count;
    internal int Capacity => _items.Length;
    private readonly Branch[] _branches;
    private Bounds[] _boxes;
    private readonly int[] _items;
    internal long Bytes => (long)_branches.Length * System.Runtime.CompilerServices.Unsafe.SizeOf<Branch>()
        + (long)_boxes.Length * System.Runtime.CompilerServices.Unsafe.SizeOf<Bounds>() +
        (long)_items.Length * sizeof(int);

    internal void Freeze()
    {
        _boxes = [];
    }

    internal BoundsTree(int size, bool triangles = false)
    {
        _triangles = triangles;
        int leaves = triangles ? (int)BitOperations.RoundUpToPowerOf2(
            (uint)((size + TrianglesPerLeaf - 1) / TrianglesPerLeaf)) : size;
        _branches = new Branch[checked(leaves * 2)];
        _boxes = triangles ? new Bounds[size] : [];
        _items = new int[size];
    }

    internal Bounds Root => _count == 0 ? Bounds.Empty : _branches[0].Box;
    private ref Bounds Input(int item)
    {
        if (_triangles) return ref _boxes[item];
        return ref _branches[item].Box;
    }

    internal void Set(int item, Bounds box) => Input(item) = box;

    internal void Build(int length)
    {
        _count = 0;
        int size = 0;
        for (int i = 0; i < length; i++)
            if (Input(i) != Bounds.Empty) _items[size++] = i;
        if (size == 0) return;
        Partition(0, size);
        if (_triangles) return;
        Array.Fill(_items, -1);
        Emit(0, size, 0);
    }

    private void Partition(int first, int count)
    {
        if (!_triangles && count == 1)
        {
            int item = _items[first];
            _branches[Capacity + first] = new Branch { Item = item, Box = Input(item) };
            return;
        }

        var box = Input(_items[first]);
        for (int i = 1; i < count; i++) box = box.Union(Input(_items[first + i]));
        int index = _count;
        if (_triangles)
        {
            _count++;
            if (count <= TrianglesPerLeaf)
            {
                _branches[index] = new Branch { Box = box, Item = first, End = count };
                return;
            }
        }
        var span = box.Max - box.Min;
        int axis = span.X > span.Y ? 0 : 1;
        if (span.Z > span[axis]) axis = 2;
        // This subtree's output is still unwritten. Each branch can hold
        // eight float keys, enough even for a full triangle leaf. Finish
        // sorting before either child starts writing to that storage.
        int scratch = _triangles ? index : Capacity + first;
        var keys = MemoryMarshal.Cast<Branch, float>(_branches.AsSpan(scratch))[..count];
        var items = _items.AsSpan(first, count);
        for (int i = 0; i < count; i++)
        {
            ref readonly var bounds = ref Input(items[i]);
            keys[i] = bounds.Min[axis] + bounds.Max[axis];
        }
        keys.Sort(items);
        int mid = count / 2;
        Partition(first, mid);
        Partition(first + mid, count - mid);
        if (_triangles) _branches[index] = new Branch { Box = box, Item = -1, End = _count };
    }

    // At most Capacity - 1 internal branches precede any staged leaf. The
    // preorder write cursor therefore always stays behind the unread leaves.
    private void Emit(int first, int count, int parent)
    {
        int index = _count++;
        ref var branch = ref _branches[index];
        if (count == 1)
        {
            branch = _branches[Capacity + first];
            branch.End = parent;
            _items[branch.Item] = index;
            return;
        }
        int mid = count / 2;
        Emit(first, mid, index);
        int right = _count;
        Emit(first + mid, count - mid, index);
        branch.Box = _branches[index + 1].Box.Union(_branches[right].Box);
        branch.Item = ~parent;
        branch.End = _count;
    }

    private Bounds Children(int index)
    {
        ref readonly var left = ref _branches[index + 1];
        int right = left.Item < 0 ? left.End : index + 2;
        return left.Box.Union(_branches[right].Box);
    }

    internal ref readonly Bounds Leaf(int item) => ref _branches[_items[item]].Box;

    internal void Move(int item, in Bounds box, bool updateParents)
    {
        int index = _items[item];
        if (index < 0) return;
        _branches[index].Box = box;
        if (!updateParents) return;
        // A scene leaf stores its parent in End. Inner nodes encode it in Item.
        while (index > 0)
        {
            ref readonly var child = ref _branches[index];
            index = child.Item < 0 ? ~child.Item : child.End;
            ref var parent = ref _branches[index];
            var next = Children(index);
            if (parent.Box == next) break;
            parent.Box = next;
        }
    }

    internal void Refit()
    {
        for (int i = _count - 1; i >= 0; --i)
            if (_branches[i].Item < 0) _branches[i].Box = Children(i);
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
            if (b.Box.Hits(o, d, far))
            {
                if (b.Item >= 0) return b.Item;
            }
            else if (b.Item < 0) cursor = b.End;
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

    // Picking and camera traversal may already have refitted this leaf during
    // this frame. A panel can also draw before either query runs.
    internal bool Intersects(int index, in Bounds local, in Frustum frustum)
    {
        var relation = !_structureDirty && !_states[index].Queued && _index is not null
            ? frustum.Classify(_index.Leaf(index))
            : frustum.Classify(WorldBounds(index, local));
        return relation != Frustum.Relation.Outside;
    }

    private void MarkBounds(int index)
    {
        ref var node = ref _slots[index];
        if (_index is null || _structureDirty || _states[index].Queued || node.Mesh?.HasBounds != true) return;
        _states[index].Queued = true;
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
                _states[i].Queued = false;
                _index.Set(i, node.Mesh is { HasBounds: true } data ? WorldBounds(i, data.Box) : Bounds.Empty);
            }
            _index.Build(_end);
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
                _states[i].Queued = false;
                _pendingBounds = node.Pending;
                var box = node.Shown && node.Mesh is { HasBounds: true } data ? WorldBounds(i, data.Box) : Bounds.Empty;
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
            if (!node.Shown || node.Picking == PickMode.Ignore || node.Mesh?.PickData is not { } mesh) continue;
            Vector3 normal;
            int triangle;
            if (!node.WorldBasis)
            {
                triangle = mesh.Hit(origin - node.WorldPosition, direction, ref distance, out normal);
            }
            else
            {
                var world = World(i);
                if (!Matrix4x4.Invert(world, out var inverse)) continue;
                // Keep the transformed direction unnormalized to preserve world distance.
                triangle = mesh.Hit(Vector3.Transform(origin, inverse),
                    Vector3.TransformNormal(direction, inverse), ref distance, out normal);
                if (triangle < 0) continue;
                normal = Vector3.TransformNormal(normal, Matrix4x4.Transpose(inverse));
                if (world.GetDeterminant() < 0) normal = -normal;
            }
            if (triangle < 0) continue;
            if (node.Picking == PickMode.Occlude) { best = null; continue; }
            normal = Vector3.Normalize(normal);
            best = new PickHit(NodeAt(i), triangle,
                origin + direction * distance, normal, distance);
        }
    }
}
