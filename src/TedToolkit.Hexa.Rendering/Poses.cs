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
    // A batch of position, visibility and material edits leaves all linear maps intact.
    private bool _basisDirty;
    private long PoseBytes => (long)_pages.Length * IntPtr.Size +
        (long)_basisCapacity * Unsafe.SizeOf<Basis>();

    private static int PageCount(int slots) => (slots - 1) / PageSize + 1;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ref Basis EnsureBasis(int index)
    {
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

    private ref readonly Basis Axes(int index) => ref _pages[index / PageSize]![index % PageSize];

    internal Transform Local(int index)
    {
        ref readonly var node = ref _slots[index];
        if (!node.LocalBasis) return new(node.Position, Quaternion.Identity, Vector3.One);
        ref readonly var basis = ref Axes(index);
        return new(node.Position, basis.Rotation, basis.Scale);
    }

    internal void SetPosition(int index, Vector3 position)
    {
        ref var node = ref _slots[index];
        if (node.Position == position) return;
        if (!float.IsFinite(position.LengthSquared()))
            throw new ArgumentException("A position must be finite.", nameof(position));
        node.Position = position;
        Queue(index, Edit.Pose, leafPose: node.First == 0);
    }

    internal void SetPose(int index, in Transform value)
    {
        ref var node = ref _slots[index];
        if (node.Position != value.Position)
            StoreLocal(index, value.Validated());
        else
        {
            var current = Local(index);
            if (current == value) return;
            var next = value.Validated();
            if (current == next) return;
            StoreLocal(index, next);
        }
        Queue(index, Edit.Pose, leafPose: node.First == 0);
    }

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

    internal Matrix4x4 World(int index)
    {
        ref readonly var node = ref _slots[index];
        var p = node.WorldPosition;
        if (!node.WorldBasis) return Matrix4x4.CreateTranslation(p);
        ref readonly var b = ref Axes(index);
        return new(b.X.X, b.X.Y, b.X.Z, 0, b.Y.X, b.Y.Y, b.Y.Z, 0,
            b.Z.X, b.Z.Y, b.Z.Z, 0, p.X, p.Y, p.Z, 1);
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
}
