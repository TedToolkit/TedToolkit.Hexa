using System.Runtime.InteropServices;
using Hexa.NET.SDL3;

namespace TedToolkit.Hexa.Rendering.SDL3;

internal sealed class GpuMesh : Mesh
{
    private readonly GpuDevice device;
    private List<GpuMesh>? _highlights;
    internal readonly GpuMesh? Source;
    internal readonly uint FirstIndex;

    internal GpuMesh(GpuDevice device, ReadOnlySpan<Vertex> vertices, ReadOnlySpan<uint> indices,
        bool textured, bool pickable) : base(device.MeshOwner)
    {
        this.device = device;
        HasUV = textured;
        Count = (uint)indices.Length;
        if (pickable) EnablePicking(vertices, indices);
        else SetBounds(vertices);
    }
    internal SDLGPUBufferPtr Vertices, Indices;
    internal uint Count;

    internal GpuMesh(GpuMesh source, uint first, uint count) : base(source.OwnerToken)
    {
        device = source.device;
        Source = source;
        Vertices = source.Vertices;
        Indices = source.Indices;
        HasUV = source.HasUV;
        FirstIndex = first;
        Count = count;
        (source._highlights ??= new()).Add(this);
    }

    internal object OwnerToken => device.MeshOwner;

    protected override void Release()
    {
        if (Source is not null)
        {
            Source._highlights?.Remove(this);
            return;
        }
        if (_highlights is { } ranges)
        {
            // Detach before disposal so each child skips the search for itself.
            _highlights = null;
            foreach (var range in ranges) range.Dispose();
        }
        if (!Vertices.IsNull) SDL.ReleaseGPUBuffer(device.Handle, Vertices);
        if (!Indices.IsNull) SDL.ReleaseGPUBuffer(device.Handle, Indices);
        device.Untrack(this);
    }
}

public sealed unsafe partial class GpuDevice
{
    /// <summary>Borrow a contiguous triangle range for a depth-tested highlight. The source owns the
    /// buffers and retires all its ranges. Cache the result and submit it with the selected world pose.</summary>
    public Mesh CreateHighlight(Mesh source, int firstTriangle, int triangleCount)
    {
        EnsureAlive();
        if (source is not GpuMesh { Source: null } mesh || mesh.OwnerToken != MeshOwner)
            throw new ArgumentException("Expected an original mesh from this device.", nameof(source));
        if (mesh.IsDisposed) throw new ObjectDisposedException(nameof(source));
        if ((uint)firstTriangle >= mesh.Count / 3) throw new ArgumentOutOfRangeException(nameof(firstTriangle));
        if (triangleCount <= 0 || triangleCount > mesh.Count / 3 - firstTriangle)
            throw new ArgumentOutOfRangeException(nameof(triangleCount));
        return new GpuMesh(mesh, (uint)firstTriangle * 3, (uint)triangleCount * 3);
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct TexturedVertex(Vertex Vertex, System.Numerics.Vector2 UV);

    /// <summary>Copy a triangle list once. Both input spans can be reused when this returns.</summary>
    public Mesh CreateMesh(ReadOnlySpan<Vertex> vertices, ReadOnlySpan<uint> indices,
        ReadOnlySpan<System.Numerics.Vector2> uv = default, bool pickable = true)
    {
        EnsureAlive();
        Mesh.Validate(vertices, indices);
        if (!uv.IsEmpty && uv.Length != vertices.Length)
            throw new ArgumentException("Expected one UV per vertex.", nameof(uv));
        foreach (var coordinate in uv)
            if (!float.IsFinite(coordinate.LengthSquared())) throw new ArgumentException("Invalid UV.", nameof(uv));
        var positions = MemoryMarshal.AsBytes(vertices);
        var elements = MemoryMarshal.AsBytes(indices);
        var vertexBytes = checked(positions.Length + MemoryMarshal.AsBytes(uv).Length);
        var size = checked(vertexBytes + elements.Length);
        var transferInfo = new SDLGPUTransferBufferCreateInfo
        {
            Usage = SDLGPUTransferBufferUsage.Upload, Size = (uint)size,
        };
        var mesh = new GpuMesh(this, vertices, indices, !uv.IsEmpty, pickable);
        var staging = SDL.CreateGPUTransferBuffer(Handle, &transferInfo);
        Check(!staging.IsNull);
        try
        {
            var mapped = SDL.MapGPUTransferBuffer(Handle, staging, false);
            Check(mapped != null);
            var bytes = new Span<byte>(mapped, size);
            if (uv.IsEmpty) positions.CopyTo(bytes);
            else
            {
                var textured = MemoryMarshal.Cast<byte, TexturedVertex>(bytes[..vertexBytes]);
                for (int i = 0; i < vertices.Length; i++) textured[i] = new(vertices[i], uv[i]);
            }
            elements.CopyTo(bytes[vertexBytes..]);
            SDL.UnmapGPUTransferBuffer(Handle, staging);

            mesh.Vertices = CreateBuffer(SDLGPUBufferUsageFlags.Vertex, vertexBytes);
            mesh.Indices = CreateBuffer(SDLGPUBufferUsageFlags.Index, elements.Length);

            var commands = SDL.AcquireGPUCommandBuffer(Handle);
            Check(!commands.IsNull);
            var pass = SDL.BeginGPUCopyPass(commands);
            if (pass.IsNull)
            {
                SDL.CancelGPUCommandBuffer(commands);
                Check(false);
            }
            Upload(pass, staging, mesh.Vertices, 0, vertexBytes);
            Upload(pass, staging, mesh.Indices, vertexBytes, elements.Length);
            SDL.EndGPUCopyPass(pass);
            Check(SDL.SubmitGPUCommandBuffer(commands));
            _resources.Add(mesh);
            UploadCount++;
            UploadedBytes += size;
            return mesh;
        }
        catch
        {
            mesh.Dispose();
            throw;
        }
        finally { SDL.ReleaseGPUTransferBuffer(Handle, staging); }
    }

    internal SDLGPUBufferPtr CreateBuffer(SDLGPUBufferUsageFlags usage, int size)
    {
        var info = new SDLGPUBufferCreateInfo { Usage = (uint)usage, Size = (uint)size };
        var buffer = SDL.CreateGPUBuffer(Handle, &info);
        Check(!buffer.IsNull);
        return buffer;
    }

    private static void Upload(SDLGPUCopyPassPtr pass, SDLGPUTransferBufferPtr staging,
        SDLGPUBufferPtr buffer, int offset, int length)
    {
        var src = new SDLGPUTransferBufferLocation { TransferBuffer = staging, Offset = (uint)offset };
        var dst = new SDLGPUBufferRegion { Buffer = buffer, Size = (uint)length };
        SDL.UploadToGPUBuffer(pass, &src, &dst, false);
    }
}
