using System.Runtime.InteropServices;
using Hexa.NET.SDL3;

namespace TedToolkit.Hexa.Rendering.SDL3;

internal sealed class GpuMesh : Mesh
{
    private readonly GpuDevice device;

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

    protected override void Release()
    {
        if (!Vertices.IsNull) SDL.ReleaseGPUBuffer(device.Handle, Vertices);
        if (!Indices.IsNull) SDL.ReleaseGPUBuffer(device.Handle, Indices);
        device.Untrack(this);
    }
}

public sealed unsafe partial class GpuDevice
{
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
