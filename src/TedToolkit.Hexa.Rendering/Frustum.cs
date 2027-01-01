using System.Numerics;
using System.Runtime.Intrinsics;
using System.Runtime.CompilerServices;

namespace TedToolkit.Hexa.Rendering;

// System.Numerics uses row vectors. Clip inequalities are -w <= x,y <= w and 0 <= z <= w.
internal readonly struct Frustum
{
    private readonly Vector4 _near, _far;
    // One lane per side plane. Keep the depth planes separate for 0 <= z <= w.
    private readonly Vector128<float> _x, _y, _z, _w;
    private const float Roundoff = 16 * 1.1920929e-7f;
    private readonly bool _enabled;

    internal Frustum(in Matrix4x4 clip)
    {
        var z = new Vector4(clip.M13, clip.M23, clip.M33, clip.M43);
        var w = new Vector4(clip.M14, clip.M24, clip.M34, clip.M44);
        _x = SidePlanes(clip.M11, clip.M12, clip.M14);
        _y = SidePlanes(clip.M21, clip.M22, clip.M24);
        _z = SidePlanes(clip.M31, clip.M32, clip.M34);
        _w = SidePlanes(clip.M41, clip.M42, clip.M44);
        _near = z;
        _far = w - z;
        _enabled = true;
    }

    private static Vector128<float> SidePlanes(float x, float y, float w) =>
        Vector128.Create(w + x, w - x, w + y, w - y);

    internal enum Relation : byte { Outside, Boundary, Inside }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool Contains(Vector3 point)
    {
        var sides = (_x * point.X + _y * point.Y) + (_z * point.Z + _w);
        var p = new Vector4(point, 1);
        return Vector128.GreaterThanOrEqualAll(sides, Vector128<float>.Zero) &&
            Vector4.Dot(_near, p) >= 0 && Vector4.Dot(_far, p) >= 0;
    }

    internal Relation Classify(in Bounds box)
    {
        if (!_enabled) return Relation.Inside;
        if (box.Min.X > box.Max.X) return Relation.Outside;
        var center = new Vector4((box.Min + box.Max) * 0.5f, 1);
        var extent = new Vector4((box.Max - box.Min) * 0.5f, 0);
        var x = _x * center.X;
        var y = _y * center.Y;
        var z = _z * center.Z;
        var distance = (x + y) + (z + _w);
        var radius = Vector128.Abs(_x) * extent.X + Vector128.Abs(_y) * extent.Y + Vector128.Abs(_z) * extent.Z;
        var magnitude = (Vector128.Abs(x) + Vector128.Abs(y)) + (Vector128.Abs(z) + Vector128.Abs(_w));
        var margin = (Vector128.Create(1f) + magnitude + radius) * Roundoff;
        if (Vector128.LessThanAny(distance + radius, -margin)) return Relation.Outside;
        bool inside = Vector128.GreaterThanAll(distance - radius, margin);
        if (Reject(_near, center, extent, ref inside) || Reject(_far, center, extent, ref inside))
            return Relation.Outside;
        return inside ? Relation.Inside : Relation.Boundary;
    }

    private static bool Reject(Vector4 plane, Vector4 center, Vector4 extent, ref bool inside)
    {
        var absolute = Vector4.Abs(plane);
        float distance = Vector4.Dot(plane, center);
        float radius = Vector4.Dot(absolute, extent);
        // Allow for cancellation at large coordinates and for the preceding world transform.
        float margin = Roundoff * (1 + Vector4.Dot(absolute, Vector4.Abs(center)) + radius);
        inside &= distance - radius > margin;
        return distance + radius < -margin;
    }
}

internal sealed partial class BoundsTree
{
    // Both frusta use today's bounds. The independent edit journal covers moving
    // leaves even when their current box has the same relation to both cameras.
    internal int NextChange(ref int cursor, in Frustum before, in Frustum after,
        ref int visited, ref int leaves, out bool visible)
    {
        while (cursor < _count)
        {
            ref readonly var branch = ref _branches[cursor++];
            visited++;
            var a = before.Classify(branch.Box);
            var b = after.Classify(branch.Box);
            if (branch.Item >= 0)
            {
                leaves++;
                visible = b != Frustum.Relation.Outside;
                if (visible != (a != Frustum.Relation.Outside)) return branch.Item;
            }
            else if (a == b && a != Frustum.Relation.Boundary)
                cursor = branch.End;
        }
        visible = false;
        return -1;
    }
}

public abstract partial class RenderTarget
{
    private Frustum _frustum;
    private Matrix4x4 _lastCamera;
    private bool _culling, _lastCulling;
    private int _visits, _leaves;

    /// <summary>Bounding volume tests on this frame, including internal BVH branches.</summary>
    public int BoundsVisited => _visits;
    /// <summary>Object boxes tested for culling on this frame.</summary>
    public int LeavesTested => _leaves;
    /// <summary>Tracked mesh commands submitted by this frame, before direct draws.</summary>
    public int VisibleParts { get; private set; }
    /// <summary>Shown occurrences rejected by this panel's camera.</summary>
    public int CulledParts { get; private set; }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool InView(Scene scene, int index, in Scene.Slot node, in Frustum frustum, bool retained = false)
    {
        if (!_culling || node.Mesh is not { HasBounds: true } mesh) return true;
        _visits++;
        _leaves++;
        // The box center in the frustum proves intersection. A point outside
        // it proves nothing. Hidden objects go directly to the full box test.
        return (retained && frustum.Contains(scene.WorldCenter(index, mesh.Center))) ||
            scene.Intersects(index, mesh.Box, frustum);
    }

    private void MoveCamera(Scene scene, in Frustum current)
    {
        var index = scene.SpatialIndex();
        int cursor = 0;
        while (true)
        {
            int slot = index.NextChange(ref cursor, _frustum, current, ref _visits, ref _leaves, out bool visible);
            if (slot < 0) return;
            if (visible != (_locations[slot] != 0) && scene.Data(slot).Shown)
                Apply(scene, slot, visible);
        }
    }
}
