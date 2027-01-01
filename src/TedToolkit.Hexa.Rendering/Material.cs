using System.Numerics;
using System.Runtime.CompilerServices;

namespace TedToolkit.Hexa.Rendering;

/// <summary>Opaque, linear RGB surface parameters. Assign per instance without touching its mesh.</summary>
public readonly record struct Material
{
    /// <summary>Linear base reflectance for a material, or display tint for simple shading.</summary>
    public Vector3 BaseColor { get; }
    /// <summary>Zero for a dielectric, one for a conductor.</summary>
    public float Metallic { get; }
    /// <summary>Perceptual roughness from polished to matte.</summary>
    public float Roughness { get; }
    /// <summary>Apply the metallic-roughness model when true.</summary>
    public bool IsPhysical { get; }

    /// <summary>Create a linear RGB metallic-roughness material.</summary>
    public Material(Vector3 baseColor, float metallic, float roughness)
    {
        if (!(metallic >= 0 && metallic <= 1)) throw new ArgumentOutOfRangeException(nameof(metallic));
        if (!(roughness >= 0 && roughness <= 1)) throw new ArgumentOutOfRangeException(nameof(roughness));
        if (Vector3.Clamp(baseColor, Vector3.Zero, Vector3.One) != baseColor)
            throw new ArgumentOutOfRangeException(nameof(baseColor));
        BaseColor = baseColor;
        Metallic = metallic;
        Roughness = roughness;
        IsPhysical = true;
    }

    /// <summary>Optional images shared across occurrences.</summary>
    public MaterialMaps? Maps { get; private init; }

    /// <summary>Compare factors by value and device resources by identity.</summary>
    public bool Equals(Material other) => Same(other);

    internal bool Same(in Material other) => ReferenceEquals(Maps, other.Maps) &&
        IsPhysical == other.IsPhysical && BaseColor.Equals(other.BaseColor) &&
        Metallic.Equals(other.Metallic) && Roughness.Equals(other.Roughness);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(BaseColor, Metallic, Roughness, IsPhysical,
        Maps is null ? 0 : RuntimeHelpers.GetHashCode(Maps));

    /// <summary>Bind immutable maps. Meshes using this surface require a UV channel.</summary>
    public Material WithMaps(MaterialMaps? maps) => this with { Maps = maps };

    /// <summary>Simple shaded tint for technical inspection.</summary>
    public static Material Simple(Vector4 tint) => new(tint);

    internal Material(Vector4 tint) => BaseColor = new(tint.X, tint.Y, tint.Z);

    /// <summary>Opaque conductor with a colored reflection.</summary>
    public static Material Metal(Vector3 color, float roughness = 0.3f) => new(color, 1, roughness);

    /// <summary>Opaque non-metallic paint with a neutral reflection.</summary>
    public static Material Paint(Vector3 color, float roughness = 0.45f) => new(color, 0, roughness);
}

/// <summary>Optional key light, environment gain and exposure multiplier.</summary>
public readonly record struct Lighting(Light Key, float EnvironmentIntensity, float Exposure)
{
    /// <summary>Optional prefiltered environment. Omit for procedural studio lighting.</summary>
    public EnvironmentMap? EnvironmentMap { get; init; }

    /// <summary>High side light with broad studio reflections.</summary>
    public static Lighting Studio { get; } = new(Light.Directional(new(-0.45f, 0.85f, 0.65f), Vector3.One, 2.6f), 0.9f, 1);

    /// <summary>Lower contrast lighting for surface inspection.</summary>
    public static Lighting Soft { get; } = new(Light.Directional(new(0.7f, 1, -0.3f), Vector3.One, 1.2f), 1.2f, 1);

    /// <summary>Environment only. Add your own lights to the frame or scene.</summary>
    public static Lighting Custom { get; } = new(default, 0.8f, 1);
}
