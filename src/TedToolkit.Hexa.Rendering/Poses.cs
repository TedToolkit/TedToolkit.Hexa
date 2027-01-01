using System.Numerics;
using System.Runtime.CompilerServices;

namespace TedToolkit.Hexa.Rendering;

public sealed partial class Scene
{
    // Pure translations need neither a quaternion nor a cached linear map.
    // Local and inherited bases are independent. A composed basis may include shear.
    private const int PageSize = 128;
    private struct Basis
    {
        internal Quaternion Rotation;
        internal Vector3 Scale;
        internal Vector3 X, Y, Z;

        internal readonly Vector3 Apply(Vector3 v) => X * v.X + Y * v.Y + Z * v.Z;
    }

    private Basis[]?[] _pages;
    private int _basisCapacity;
    private Basis[]? _dense;

    // Collapse frequently touched pages once they already cover most of the
    // reserved slots. Do this between batches, never while a basis is borrowed.
    private void CompactPages()
    {
        // At 7/8 coverage, at most one eighth of the resulting slab is new capacity.
        const int CoverageDivisor = 8;
        if (_dense is not null || _basisCapacity < _slots.Length - _slots.Length / CoverageDivisor) return;
        var dense = new Basis[_slots.Length];
        for (int i = 0; i < _pages.Length; ++i)
            _pages[i]?.CopyTo(dense, i * PageSize);
        _pages = [];
        _dense = dense;
        _basisCapacity = dense.Length;
    }

    private void GrowBases()
    {
        if (_dense is null) Array.Resize(ref _pages, PageCount(_slots.Length));
        else
        {
            Array.Resize(ref _dense, _slots.Length);
            _basisCapacity = _slots.Length;
        }
    }

    // A batch of position, visibility and material edits leaves all linear maps intact.
    private bool _basisDirty;
    private long PoseBytes => (long)_pages.Length * IntPtr.Size +
        (long)_basisCapacity * Unsafe.SizeOf<Basis>();

    private static int PageCount(int slots) => (slots - 1) / PageSize + 1;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ref Basis EnsureBasis(int index)
    {
        if (_dense is { } dense) return ref dense[index];
        var page = _pages[index / PageSize];
        if (page is null || index % PageSize >= page.Length)
            page = GrowPage(index / PageSize);
        return ref page[index % PageSize];
    }

    private Basis[] GrowPage(int pageIndex)
    {
        // Small scenes and the tail page only need the slots already reserved.
        int length = Math.Min(PageSize, _slots.Length - pageIndex * PageSize);
        ref var page = ref _pages[pageIndex];
        _basisCapacity += length - (page?.Length ?? 0);
        Array.Resize(ref page, length);
        return page;
    }

    private ref readonly Basis Axes(int index) =>
        ref (_dense is { } dense ? ref dense[index] : ref _pages[index / PageSize]![index % PageSize]);

    internal Transform Local(int index)
    {
        ref readonly var node = ref _slots[index];
        if (!node.LocalBasis) return new(node.Position, Quaternion.Identity, Vector3.One);
        ref readonly var basis = ref Axes(index);
        return new(node.Position, basis.Rotation, basis.Scale);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void SetPosition(int index, uint generation, Vector3 position)
    {
        ref var node = ref _slots[index];
        ref var state = ref _states[index];
        bool same = node.Position == position;
        if (state.Generation != generation) throw new InvalidOperationException("Retired scene node.");
        if (same) return;
        if (!float.IsFinite(position.LengthSquared()))
            throw new ArgumentException("A position must be finite.", nameof(position));
        node.Position = position;
        QueuePose(index, ref state, node.First);
    }

    // Pose is the highest edit priority. The first write owns the list entry.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void QueuePose(int index, ref NodeState state, int firstChild)
    {
        if (firstChild != 0) _hasOtherEdits = true;
        if (state.PendingEdit == Edit.None) _pending.Add(index);
        state.PendingEdit = Edit.Pose;
        _pendingGeometry = true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void SetPose(int index, in Transform value)
    {
        ref var node = ref _slots[index];
        if (node.Position == value.Position)
        {
            SetOrientation(index, value);
            return;
        }
        StoreLocal(index, value.Validated());
        QueuePose(index, ref _states[index], node.First);
    }

    private void SetOrientation(int index, in Transform value)
    {
        var current = Local(index);
        if (current == value) return;
        var next = value.Validated();
        if (current == next) return;
        StoreLocal(index, next);
        QueuePose(index, ref _states[index], _slots[index].First);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void StoreLocal(int index, in Transform value)
    {
        ref var node = ref _slots[index];
        _basisDirty = true;
        node.Position = value.Position;
        node.LocalBasis = value.Rotation != Quaternion.Identity || value.Scale != Vector3.One;
        if (!node.LocalBasis) return;
        ref var basis = ref EnsureBasis(index);
        basis.Rotation = value.Rotation;
        basis.Scale = value.Scale;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Matrix4x4 World(int index)
    {
        ref readonly var node = ref _slots[index];
        var p = node.WorldPosition;
        if (!node.WorldBasis) return Matrix4x4.CreateTranslation(p);
        ref readonly var b = ref Axes(index);
        return new(b.X.X, b.X.Y, b.X.Z, 0, b.Y.X, b.Y.Y, b.Y.Z, 0,
            b.Z.X, b.Z.Y, b.Z.Z, 0, p.X, p.Y, p.Z, 1);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Vector3 WorldCenter(int index, Vector3 local)
    {
        ref readonly var node = ref _slots[index];
        if (local == Vector3.Zero) return node.WorldPosition;
        return (node.WorldBasis ? Axes(index).Apply(local) : local) + node.WorldPosition;
    }

    internal Bounds WorldBounds(int index, in Bounds box)
    {
        ref readonly var node = ref _slots[index];
        if (!node.WorldBasis) return new(box.Min + node.WorldPosition, box.Max + node.WorldPosition);
        ref readonly var b = ref Axes(index);
        var center = b.Apply((box.Max + box.Min) * 0.5f) + node.WorldPosition;
        var e = (box.Max - box.Min) * 0.5f;
        var extent = Vector3.Abs(b.X) * e.X + Vector3.Abs(b.Y) * e.Y + Vector3.Abs(b.Z) * e.Z;
        return new(center - extent, center + extent);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Compose(int index, ref Slot node, in Slot parent)
    {
        var offset = parent.WorldBasis ? Axes(node.Parent).Apply(node.Position) : node.Position;
        node.WorldPosition = offset + parent.WorldPosition;
        if (!_basisDirty) return;
        node.WorldBasis = node.LocalBasis || parent.WorldBasis;
        if (!node.WorldBasis) return;

        ref var basis = ref EnsureBasis(index);
        if (!node.LocalBasis)
        {
            ref readonly var inherited = ref Axes(node.Parent);
            basis.X = inherited.X;
            basis.Y = inherited.Y;
            basis.Z = inherited.Z;
            return;
        }

        var m = Matrix4x4.CreateFromQuaternion(basis.Rotation);
        var x = new Vector3(m.M11, m.M12, m.M13) * basis.Scale.X;
        var y = new Vector3(m.M21, m.M22, m.M23) * basis.Scale.Y;
        var z = new Vector3(m.M31, m.M32, m.M33) * basis.Scale.Z;
        if (parent.WorldBasis)
        {
            ref readonly var inherited = ref Axes(node.Parent);
            x = inherited.Apply(x);
            y = inherited.Apply(y);
            z = inherited.Apply(z);
        }
        basis.X = x;
        basis.Y = y;
        basis.Z = z;
    }

    // No edited node has children, so each parent is already resolved.
    private void ComposeLeaves(ReadOnlySpan<int> slots)
    {
        if (!_basisDirty)
        {
            foreach (int index in slots)
            {
                ref var node = ref _slots[index];
                if (node.Parent == 0) node.WorldPosition = node.Position;
                else Compose(index, ref node, _slots[node.Parent]);
                FinishPose(index);
            }
            return;
        }
        CompactPages();
        var dense = Vector.IsHardwareAccelerated ? _dense : null;
        int i = 0;
        while (i < slots.Length)
        {
            if (dense is not null && i <= slots.Length - 4 &&
                ComposeFour(dense, slots[i], slots[i + 1], slots[i + 2], slots[i + 3]))
            {
                FinishPose(slots[i]);
                FinishPose(slots[i + 1]);
                FinishPose(slots[i + 2]);
                FinishPose(slots[i + 3]);
                i += 4;
                continue;
            }

            int index = slots[i++];
            ref var node = ref _slots[index];
            Compose(index, ref node, _slots[node.Parent]);
            FinishPose(index);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void FinishPose(int index)
    {
        _states[index].PendingEdit = Edit.None;
        MarkBounds(index);
    }

    // One independent transform per SIMD lane. Siblings of a translation-only
    // parent need no second linear map. Mixed groups fall back independently.
    private bool ComposeFour(Basis[] dense, int a, int b, int c, int d)
    {
        ref var na = ref _slots[a];
        ref var nb = ref _slots[b];
        ref var nc = ref _slots[c];
        ref var nd = ref _slots[d];
        if (!(na.LocalBasis & nb.LocalBasis & nc.LocalBasis & nd.LocalBasis) ||
            na.Parent != nb.Parent || na.Parent != nc.Parent || na.Parent != nd.Parent) return false;
        ref readonly var parent = ref _slots[na.Parent];
        if (parent.WorldBasis) return false;

        na.WorldPosition = na.Position + parent.WorldPosition;
        nb.WorldPosition = nb.Position + parent.WorldPosition;
        nc.WorldPosition = nc.Position + parent.WorldPosition;
        nd.WorldPosition = nd.Position + parent.WorldPosition;
        na.WorldBasis = nb.WorldBasis = nc.WorldBasis = nd.WorldBasis = true;

        ref var first = ref dense[a];
        ref var second = ref dense[b];
        ref var third = ref dense[c];
        ref var fourth = ref dense[d];
        var x = new Vector4(first.Rotation.X, second.Rotation.X, third.Rotation.X, fourth.Rotation.X);
        var y = new Vector4(first.Rotation.Y, second.Rotation.Y, third.Rotation.Y, fourth.Rotation.Y);
        var z = new Vector4(first.Rotation.Z, second.Rotation.Z, third.Rotation.Z, fourth.Rotation.Z);
        var w = new Vector4(first.Rotation.W, second.Rotation.W, third.Rotation.W, fourth.Rotation.W);
        var sx = new Vector4(first.Scale.X, second.Scale.X, third.Scale.X, fourth.Scale.X);
        var sy = new Vector4(first.Scale.Y, second.Scale.Y, third.Scale.Y, fourth.Scale.Y);
        var sz = new Vector4(first.Scale.Z, second.Scale.Z, third.Scale.Z, fourth.Scale.Z);
        var xx = x * x;
        var yy = y * y;
        var zz = z * z;
        var xy = x * y;
        var yz = y * z;
        var xz = x * z;
        var wx = w * x;
        var wy = w * y;
        var wz = w * z;
        StoreRows((Vector4.One - 2 * (yy + zz)) * sx, 2 * (xy + wz) * sx, 2 * (xz - wy) * sx,
            out first.X, out second.X, out third.X, out fourth.X);
        StoreRows(2 * (xy - wz) * sy, (Vector4.One - 2 * (zz + xx)) * sy, 2 * (yz + wx) * sy,
            out first.Y, out second.Y, out third.Y, out fourth.Y);
        StoreRows(2 * (xz + wy) * sz, 2 * (yz - wx) * sz, (Vector4.One - 2 * (xx + yy)) * sz,
            out first.Z, out second.Z, out third.Z, out fourth.Z);
        return true;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static void StoreRows(Vector4 x, Vector4 y, Vector4 z, out Vector3 a, out Vector3 b, out Vector3 c, out Vector3 d)
        {
            a = new(x.X, y.X, z.X);
            b = new(x.Y, y.Y, z.Y);
            c = new(x.Z, y.Z, z.Z);
            d = new(x.W, y.W, z.W);
        }
    }
}
