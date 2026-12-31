using System.Numerics;
using System.Runtime.InteropServices;

namespace TedToolkit.Hexa.Rendering;

/// <summary>Optional reusable group of render data. The device retains ownership of the mesh buffers.</summary>
public sealed partial class Scene
{
    /// <summary>Draw order. Repeated entries can reference the same mesh.</summary>
    public List<MeshDraw> Objects { get; } = new();

    /// <summary>Panel-wide lights, in addition to any preset key.</summary>
    public List<Light> Lights { get; } = new();
}

/// <summary>Two packed float4 values, shared by the CPU and GPU.</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct Light
{
    /// <summary>XYZ is direction toward the light (W=0) or world position (W=1).</summary>
    public Vector4 Source { get; }

    /// <summary>Linear RGB scaled by intensity, followed by inverse squared range.</summary>
    public Vector4 Radiance { get; }

    private Light(Vector4 source, Vector3 color, float intensity, float attenuation)
    {
        if (!(intensity >= 0) || !float.IsFinite(intensity)) throw new ArgumentOutOfRangeException(nameof(intensity));
        var power = color * intensity;
        if (!float.IsFinite(power.LengthSquared()) || Vector3.Abs(color) != color)
            throw new ArgumentOutOfRangeException(nameof(color));
        Source = source;
        Radiance = new(power, attenuation);
    }

    /// <summary>Create a distant light. Direction is measured toward the source.</summary>
    public static Light Directional(Vector3 direction, Vector3 color, float intensity)
    {
        var length = direction.Length();
        if (!(length > 0) || !float.IsFinite(length)) throw new ArgumentOutOfRangeException(nameof(direction));
        return new(new Vector4(direction / length, 0), color, intensity, 0);
    }

    /// <summary>Create a local emitter with a finite radius of influence.</summary>
    public static Light Point(Vector3 position, Vector3 color, float intensity, float range)
    {
        if (!float.IsFinite(position.LengthSquared())) throw new ArgumentOutOfRangeException(nameof(position));
        var inverse = 1 / (range * range);
        if (!(range > 0 && inverse > 0) || !float.IsFinite(inverse)) throw new ArgumentOutOfRangeException(nameof(range));
        return new(new Vector4(position, 1), color, intensity, inverse);
    }
}
