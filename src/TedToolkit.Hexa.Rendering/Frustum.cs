using System.Numerics;

namespace TedToolkit.Hexa.Rendering;

// System.Numerics uses row vectors. Clip inequalities are -w <= x,y <= w and 0 <= z <= w.
internal readonly struct Frustum
{
    private readonly Vector4 _left, _right, _bottom, _top, _near, _far;
    private readonly bool _enabled;

    internal Frustum(in Matrix4x4 clip)
    {
        var x = new Vector4(clip.M11, clip.M21, clip.M31, clip.M41);
        var y = new Vector4(clip.M12, clip.M22, clip.M32, clip.M42);
        var z = new Vector4(clip.M13, clip.M23, clip.M33, clip.M43);
        var w = new Vector4(clip.M14, clip.M24, clip.M34, clip.M44);
        _left = w + x;
        _right = w - x;
        _bottom = w + y;
        _top = w - y;
        _near = z;
        _far = w - z;
        _enabled = true;
    }

    internal enum Relation : byte { Outside, Boundary, Inside }

    internal Relation Classify(in Bounds box)
    {
        if (!_enabled) return Relation.Inside;
        if (box.Min.X > box.Max.X) return Relation.Outside;
        var center = new Vector4((box.Min + box.Max) * 0.5f, 1);
        var extent = new Vector4((box.Max - box.Min) * 0.5f, 0);
        bool inside = true;
        if (Reject(_left, center, extent, ref inside) || Reject(_right, center, extent, ref inside) ||
            Reject(_bottom, center, extent, ref inside) || Reject(_top, center, extent, ref inside) ||
            Reject(_near, center, extent, ref inside) || Reject(_far, center, extent, ref inside))
            return Relation.Outside;
        return inside ? Relation.Inside : Relation.Boundary;
    }

    private static bool Reject(Vector4 plane, Vector4 center, Vector4 extent, ref bool inside)
    {
        var absolute = Vector4.Abs(plane);
        float distance = Vector4.Dot(plane, center);
        float radius = Vector4.Dot(absolute, extent);
        // Allow for cancellation at large coordinates and for the preceding world transform.
        const float roundoff = 16 * 1.1920929e-7f;
        float margin = roundoff * (1 + Vector4.Dot(absolute, Vector4.Abs(center)) + radius);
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

    private bool InView(in Scene.Slot node, in Frustum frustum)
    {
        if (!_culling || node.Mesh is not { HasBounds: true } mesh) return true;
        _visits++;
        _leaves++;
        return frustum.Classify(mesh.Box.World(node.World)) != Frustum.Relation.Outside;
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
