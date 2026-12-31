using System.Numerics;

namespace TedToolkit.Hexa.Rendering;

/// <summary>Right-handed Y-up camera. Angles are in radians.</summary>
public struct OrbitCamera
{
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
        Distance = Math.Clamp(Distance * MathF.Exp(-zoom), 0.001f, 1_000_000f);
    }

    /// <summary>Compute the row-vector view-projection matrix with depth in [0, 1].</summary>
    public readonly Matrix4x4 Project(float aspect)
    {
        const float field = MathF.PI / 4;
        var direction = Vector3.Transform(Vector3.UnitZ, Quaternion.CreateFromYawPitchRoll(Yaw, -Pitch, 0));
        var view = Matrix4x4.CreateLookAt(Target + direction * Distance, Target, Vector3.UnitY);
        // Anchor the field of view to the shorter dimension when a panel becomes narrow.
        var slope = 2 * MathF.Tan(field / 2) / MathF.Min(1, aspect);
        var height = Distance * slope;
        var near = Distance / 100;
        var far = Distance * 100;
        return view * (Orthographic
            ? Matrix4x4.CreateOrthographic(height * aspect, height, near, far)
            : Matrix4x4.CreatePerspective(near * slope * aspect, near * slope, near, far));
    }
}
