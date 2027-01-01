using System.Numerics;
using System.Runtime.InteropServices;

namespace TedToolkit.Hexa.Rendering;

// Retiring an asset invalidates validation shortcuts, including on dormant panels.
internal static class ResourceEpoch
{
    private static long _current;
    internal static long Current => Volatile.Read(ref _current);
    internal static void Retire() => Interlocked.Increment(ref _current);
}

/// <summary>Interleaved object-space position and normal. Split vertices at hard edges.</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct Vertex(Vector3 Position, Vector3 Normal);

/// <summary>Immutable geometry on one device. Create it once per revision, outside the draw loop.</summary>
public abstract class Mesh : IDisposable
{
    private Bounds _box = Bounds.Empty;
    internal Vector3 Center { get; private set; }

    private void SetBox(in Bounds box)
    {
        _box = box;
        Center = (box.Min + box.Max) * 0.5f;
    }

    internal ref readonly Bounds Box => ref _box;
    internal bool HasBounds => _box.Min.X <= _box.Max.X;

    /// <summary>Supply local bounds for geometry without a CPU triangle index.</summary>
    protected void SetBounds(ReadOnlySpan<Vertex> vertices)
    {
        var box = Bounds.Empty;
        foreach (ref readonly var vertex in vertices)
            box = box.Union(new Bounds(vertex.Position, vertex.Position));
        SetBox(box);
    }

    internal TriangleIndex? PickData { get; private set; }

    /// <summary>CPU array payload retained for triangle picking, shared by all occurrences.</summary>
    public long PickBytes => PickData?.Bytes ?? 0;

    /// <summary>Whether the surface carries a UV channel.</summary>
    public bool HasUV { get; protected init; }

    /// <summary>Build one local acceleration structure shared by every occurrence.</summary>
    protected void EnablePicking(ReadOnlySpan<Vertex> vertices, ReadOnlySpan<uint> indices)
    {
        PickData = new TriangleIndex(vertices, indices);
        SetBox(PickData.Box);
    }

    internal object Owner { get; }

    /// <summary>True after the device buffers have been retired.</summary>
    public bool IsDisposed { get; private set; }

    /// <summary>Pass the backend-private ownership token shared by the device's render targets.</summary>
    protected Mesh(object owner) => Owner = owner ?? throw new ArgumentNullException(nameof(owner));

    /// <summary>Validate the triangle list before allocating any device buffers.</summary>
    public static void Validate(ReadOnlySpan<Vertex> vertices, ReadOnlySpan<uint> indices)
    {
        if (vertices.IsEmpty || indices.IsEmpty || indices.Length % 3 != 0)
            throw new ArgumentException("Expected vertices and complete indexed triangles.");
        foreach (ref readonly var v in vertices)
        {
            if (!float.IsFinite(v.Position.LengthSquared()) ||
                !float.IsFinite(v.Normal.LengthSquared()) || v.Normal.LengthSquared() == 0)
                throw new ArgumentException("Expected finite positions and nonzero normals.", nameof(vertices));
        }
        foreach (var index in indices)
            if (index >= vertices.Length) throw new ArgumentOutOfRangeException(nameof(indices));
    }

    /// <summary>Release native buffers once.</summary>
    public void Dispose()
    {
        if (IsDisposed) return;
        IsDisposed = true;
        ResourceEpoch.Retire();
        PickData = null;
        Release();
        GC.SuppressFinalize(this);
    }

    /// <summary>Release backend resources.</summary>
    protected abstract void Release();
}

/// <summary>One occurrence of an uploaded mesh in a frame.</summary>
public record struct MeshDraw(Mesh Mesh, Matrix4x4 Transform, Material Material)
{
    /// <summary>Borrowed immutable geometry.</summary>
    public Mesh Mesh { get; init; } = Mesh;
    private Matrix4x4 _transform = Transform;
    /// <summary>Resolved object-to-world transform.</summary>
    public Matrix4x4 Transform { readonly get => _transform; init => _transform = value; }

    internal bool Move(Vector3 position)
    {
        if (_transform.Translation == position) return false;
        _transform.Translation = position;
        return true;
    }

    internal bool SetTransform(in Matrix4x4 transform)
    {
        if (_transform == transform) return false;
        _transform = transform;
        return true;
    }

    private Material _material = Material;

    /// <summary>Snapshot of the occurrence's surface.</summary>
    public Material Material { readonly get => _material; init => _material = value; }

    // Only the owner of the retained command span edits this field. All public
    // properties remain init-only. Avoid copying the matrix and node on a repaint.
    internal readonly bool HasMaterial(in Material value) => _material.Same(value);
    internal void SetMaterial(in Material value) => _material = value;

    /// <summary>Optional persistent identity. Anonymous draws leave this empty.</summary>
    public SceneNode Node { get; internal init; }
}
