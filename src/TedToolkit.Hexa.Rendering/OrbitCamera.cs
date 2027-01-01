using System.Numerics;

namespace TedToolkit.Hexa.Rendering;

/// <summary>Right-handed Y-up camera. Angles are in radians.</summary>
public struct OrbitCamera
{
    private const float MinDistance = 0.001f, MaxDistance = 1_000_000;
    private static readonly float HalfSlope = MathF.Tan(MathF.PI / 8);
    /// <summary>Center of rotation.</summary>
    public Vector3 Target;
    /// <summary>Horizontal angle from the positive Z axis.</summary>
    public float Yaw;
    /// <summary>Vertical angle above the horizon.</summary>
    public float Pitch;
    /// <summary>Distance to the target.</summary>
    public float Distance;
    /// <summary>Use a parallel projection at the same apparent target scale.</summary>
    public bool Orthographic;

    /// <summary>Start outside a unit-sized part.</summary>
    public OrbitCamera() => Distance = 4;

    /// <summary>Update orientation and logarithmic zoom while avoiding the poles.</summary>
    public void Orbit(Vector2 radians, float zoom)
    {
        const float pitchLimit = MathF.PI / 2 - 0.001f;
        Yaw += radians.X;
        Pitch = Math.Clamp(Pitch + radians.Y, -pitchLimit, pitchLimit);
        Distance = Math.Clamp(Distance * MathF.Exp(-zoom), MinDistance, MaxDistance);
    }

    /// <summary>Move the image by a pixel delta at target depth. Use the same units for delta and extent.</summary>
    public void Pan(Vector2 delta, Vector2 extent)
    {
        if (extent.X <= 0 || extent.Y <= 0 || !float.IsFinite(extent.X + extent.Y))
            throw new ArgumentOutOfRangeException(nameof(extent));
        var offset = new Vector3(-delta.X, delta.Y, 0) * (2 * Distance * HalfSlope / MathF.Min(extent.X, extent.Y));
        var target = Target + Vector3.Transform(offset, Orientation);
        if (!float.IsFinite(target.LengthSquared())) throw new ArgumentOutOfRangeException(nameof(delta));
        Target = target;
    }

    private readonly Quaternion Orientation => Quaternion.CreateFromYawPitchRoll(Yaw, -Pitch, 0);

    /// <summary>Frame all shown geometry or the selected subtree, keeping orientation and projection.
    /// Return false without moving for empty, retired, foreign or unrepresentable selections.</summary>
    public bool Fit(Scene scene, float aspect, SceneNode? selected = null)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (!float.IsFinite(aspect) || aspect <= 0) throw new ArgumentOutOfRangeException(nameof(aspect));
        if (selected is { } node && (!node.IsAlive || node.Owner != scene)) return false;
        return FitBounds(scene.FramingBounds(selected?.Index ?? 0), aspect);
    }

    /// <summary>Frame the union of selected occurrences and their shown descendants.</summary>
    public bool FitSelection(SceneSelection selection, float aspect)
    {
        ArgumentNullException.ThrowIfNull(selection);
        if (!float.IsFinite(aspect) || aspect <= 0) throw new ArgumentOutOfRangeException(nameof(aspect));
        selection.Prune();
        var box = Bounds.Empty;
        for (int i = 0; i < selection.Count; i++)
            box = box.Union(selection.Scene.FramingBounds(selection[i].Index));
        return FitBounds(box, aspect);
    }

    private bool FitBounds(Bounds box, float aspect)
    {
        if (box.Min.X > box.Max.X) return false;
        var center = (box.Min + box.Max) * 0.5f;
        var half = (box.Max - box.Min) * 0.5f;
        if (!float.IsFinite(center.LengthSquared() + half.LengthSquared())) return false;
        var inverse = Quaternion.Conjugate(Orientation);
        float vertical = HalfSlope / MathF.Min(1, aspect);
        float horizontal = vertical * aspect;
        float distance = MinDistance;
        for (int i = 0; i < 8; i++)
        {
            var offset = new Vector3((i & 1) == 0 ? half.X : -half.X,
                (i & 2) == 0 ? half.Y : -half.Y, (i & 4) == 0 ? half.Z : -half.Z);
            var p = Vector3.Transform(offset, inverse);
            // Allow 10% padding in both axes and keep even a depth-only box behind the near plane.
            float projected = 1.1f * MathF.Max(MathF.Abs(p.X) / horizontal, MathF.Abs(p.Y) / vertical);
            distance = MathF.Max(distance, MathF.Max(p.Z * 1.1f, projected + (Orthographic ? 0 : p.Z)));
        }
        if (!float.IsFinite(distance) || distance > MaxDistance) return false;
        var next = this;
        next.Target = center;
        next.Distance = distance;
        if (!float.IsFinite(next.Project(aspect).GetDeterminant())) return false;
        this = next;
        return true;
    }

    /// <summary>Compute the row-vector view-projection matrix with depth in [0, 1].</summary>
    public readonly Matrix4x4 Project(float aspect)
    {
        var direction = Vector3.Transform(Vector3.UnitZ, Orientation);
        var view = Matrix4x4.CreateLookAt(Target + direction * Distance, Target, Vector3.UnitY);
        // Anchor the field of view to the shorter dimension when a panel becomes narrow.
        var slope = 2 * HalfSlope / MathF.Min(1, aspect);
        var height = Distance * slope;
        var near = Distance / 100;
        var far = Distance * 100;
        return view * (Orthographic
            ? Matrix4x4.CreateOrthographic(height * aspect, height, near, far)
            : Matrix4x4.CreatePerspective(near * slope * aspect, near * slope, near, far));
    }
}

public sealed partial class Scene
{
    // Cache only the last requested root. Aspect, projection and camera angles
    // change the fit calculation, but leave this world-space box intact.
    private int _framedRoot;
    private long _framedVersion = -1, _framedEpoch;
    private Bounds _framedBox;

    internal Bounds FramingBounds(int root)
    {
        Resolve();
        long epoch = ResourceEpoch.Current;
        if (_framedVersion == GeometryVersion && _framedRoot == root && _framedEpoch == epoch)
            return _framedBox;
        var box = Bounds.Empty;
        for (int i = root == 0 ? First : root; i != 0; i = Next(i, _parts[i].Shown, root))
            if (_parts[i].Shown && _parts[i].Mesh is { HasBounds: true, IsDisposed: false } mesh)
                box = box.Union(WorldBounds(i, mesh.Box));
        (_framedRoot, _framedVersion, _framedEpoch, _framedBox) = (root, GeometryVersion, epoch, box);
        return box;
    }
}
