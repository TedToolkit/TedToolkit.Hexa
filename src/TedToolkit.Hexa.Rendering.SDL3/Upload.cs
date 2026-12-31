using System.Runtime.InteropServices;
using Hexa.NET.SDL3;

namespace TedToolkit.Hexa.Rendering.SDL3;

internal sealed class GpuMesh(GpuDevice device) : Mesh(device.MeshOwner)
{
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
    /// <summary>Copy a triangle list once. Both input spans can be reused when this returns.</summary>
    public Mesh CreateMesh(ReadOnlySpan<Vertex> vertices, ReadOnlySpan<uint> indices)
    {
        EnsureAlive();
        Mesh.Validate(vertices, indices);
        var positions = MemoryMarshal.AsBytes(vertices);
        var elements = MemoryMarshal.AsBytes(indices);
        var size = checked(positions.Length + elements.Length);
        var transferInfo = new SDLGPUTransferBufferCreateInfo
        {
            Usage = SDLGPUTransferBufferUsage.Upload, Size = (uint)size,
        };
        var mesh = new GpuMesh(this) { Count = (uint)indices.Length };
        var staging = SDL.CreateGPUTransferBuffer(Handle, &transferInfo);
        Check(!staging.IsNull);
        try
        {
            var mapped = SDL.MapGPUTransferBuffer(Handle, staging, false);
            Check(mapped != null);
            var bytes = new Span<byte>(mapped, size);
            positions.CopyTo(bytes);
            elements.CopyTo(bytes[positions.Length..]);
            SDL.UnmapGPUTransferBuffer(Handle, staging);

            mesh.Vertices = CreateBuffer(SDLGPUBufferUsageFlags.Vertex, positions.Length);
            mesh.Indices = CreateBuffer(SDLGPUBufferUsageFlags.Index, elements.Length);

            var commands = SDL.AcquireGPUCommandBuffer(Handle);
            Check(!commands.IsNull);
            var pass = SDL.BeginGPUCopyPass(commands);
            if (pass.IsNull)
            {
                SDL.CancelGPUCommandBuffer(commands);
                Check(false);
            }
            Upload(pass, staging, mesh.Vertices, 0, positions.Length);
            Upload(pass, staging, mesh.Indices, positions.Length, elements.Length);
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

    private SDLGPUBufferPtr CreateBuffer(SDLGPUBufferUsageFlags usage, int size)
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
