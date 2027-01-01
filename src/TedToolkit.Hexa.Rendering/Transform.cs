using System.Numerics;
using System.Runtime.CompilerServices;

namespace TedToolkit.Hexa.Rendering;

/// <summary>Local scale, rotation and translation. Angles are in radians.</summary>
public readonly record struct Transform(Vector3 Position, Quaternion Rotation, Vector3 Scale)
{
    /// <summary>Unit pose at the origin.</summary>
    public static Transform Identity => new(Vector3.Zero, Quaternion.Identity, Vector3.One);

    /// <summary>Add translation in parent coordinates.</summary>
    public Transform Translate(float x, float y, float z) => this with { Position = Position + new Vector3(x, y, z) };

    /// <summary>Append a rotation around a unit axis.</summary>
    public Transform Rotate(Vector3 axis, float radians) =>
        this with { Rotation = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(axis, radians) * Rotation) };

    /// <summary>Rotate around X.</summary>
    public Transform RotateX(float radians) => Rotate(Vector3.UnitX, radians);
    /// <summary>Rotate around Y.</summary>
    public Transform RotateY(float radians) => Rotate(Vector3.UnitY, radians);
    /// <summary>Rotate around Z.</summary>
    public Transform RotateZ(float radians) => Rotate(Vector3.UnitZ, radians);

    /// <summary>Compose for System.Numerics row vectors.</summary>
    public Matrix4x4 Matrix => Matrix4x4.CreateScale(Scale) * Matrix4x4.CreateFromQuaternion(Rotation)
        * Matrix4x4.CreateTranslation(Position);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Transform Validated()
    {
        var length = Rotation.LengthSquared();
        if (!(length > 0) || !float.IsFinite(length + Scale.LengthSquared() + Position.LengthSquared()))
            throw new ArgumentException("A pose requires finite channels and a nonzero quaternion.");
        return this with { Rotation = Quaternion.Normalize(Rotation) };
    }

    internal static Transform FromMatrix(in Matrix4x4 matrix)
    {
        if (!Matrix4x4.Decompose(matrix, out var scale, out var rotation, out var position))
            throw new InvalidOperationException("The new local matrix cannot be decomposed.");
        var pose = new Transform(position, rotation, scale).Validated();
        var check = pose.Matrix;
        for (var i = 0; i < 3; i++)
        for (var j = 0; j < 3; j++)
            if (MathF.Abs(matrix[i, j] - check[i, j]) > 1e-5f * MathF.Max(1, MathF.Abs(matrix[i, j])))
                throw new InvalidOperationException("Cannot preserve shear in a local pose.");
        return pose;
    }
}
