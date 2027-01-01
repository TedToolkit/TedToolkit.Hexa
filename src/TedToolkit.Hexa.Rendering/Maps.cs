namespace TedToolkit.Hexa.Rendering;

/// <summary>A device-owned set of immutable sampled images.</summary>
public abstract class ImageSet : IDisposable
{
    private readonly object _owner;

    /// <summary>Use the device's private token.</summary>
    protected ImageSet(object owner) => _owner = owner;

    /// <summary>Whether all images have been retired.</summary>
    public bool IsDisposed { get; private set; }

    internal void Validate(object owner)
    {
        if (IsDisposed) throw new ObjectDisposedException(GetType().Name);
        if (_owner != owner) throw new ArgumentException("Images belong to another device.");
    }

    /// <summary>Release all images on the render thread.</summary>
    public void Dispose()
    {
        if (IsDisposed) return;
        IsDisposed = true;
        ResourceEpoch.Retire();
        Release();
        GC.SuppressFinalize(this);
    }

    /// <summary>Release native textures.</summary>
    protected abstract void Release();
}

/// <summary>Base color, tangent normal and packed occlusion, roughness, metalness maps.</summary>
public abstract class MaterialMaps : ImageSet
{
    /// <inheritdoc/>
    protected MaterialMaps(object owner) : base(owner) { }
}

/// <summary>Diffuse and specular cubemaps with their matching BRDF table.</summary>
public abstract class EnvironmentMap : ImageSet
{
    /// <inheritdoc/>
    protected EnvironmentMap(object owner) : base(owner) { }
}
