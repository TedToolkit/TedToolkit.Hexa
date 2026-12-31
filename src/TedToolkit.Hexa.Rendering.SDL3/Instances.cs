using System.Numerics;
using System.Runtime.InteropServices;
using Hexa.NET.SDL3;
using static TedToolkit.Hexa.Rendering.SDL3.GpuDevice;

namespace TedToolkit.Hexa.Rendering.SDL3;

// Eight float4 attributes. Transforms are affine, with translation in W.
[StructLayout(LayoutKind.Sequential)]
internal readonly struct Instance
{
    private readonly Vector4 _x, _y, _z, _nx, _ny, _nz, _color, _factors;

    public Instance(in MeshDraw draw, int token)
    {
        var m = draw.Transform;
        _x = new(m.M11, m.M21, m.M31, m.M41);
        _y = new(m.M12, m.M22, m.M32, m.M42);
        _z = new(m.M13, m.M23, m.M33, m.M43);
        if (!Matrix4x4.Invert(m, out var inv)) inv = Matrix4x4.Identity;
        _nx = new(inv.M11, inv.M12, inv.M13, 0);
        _ny = new(inv.M21, inv.M22, inv.M23, 0);
        _nz = new(inv.M31, inv.M32, inv.M33, 0);
        var surface = draw.Surface;
        _color = new(surface.BaseColor, surface.IsPhysical ? 1 : 0);
        _factors = new(surface.Metallic, surface.Roughness, token, surface.Maps is null ? 0 : 1);
    }
}

public sealed unsafe partial class GpuTarget
{
    private struct Batch
    {
        internal GpuMesh Mesh;
        internal GpuMaps Maps;
        internal int Start, Count;
    }

    private readonly Dictionary<(Mesh, MaterialMaps?), int> _groups = new();
    private readonly List<Batch> _batches = new();
    private int[] _batchIndices = [];
    private Instance[] _instances = [];
    private int _valid;
    private SDLGPUBufferPtr _buffer;
    private SDLGPUTransferBufferPtr _transfer;

    /// <summary>Indexed draws in the last geometry pass.</summary>
    public int DrawCalls => _batches.Count;
    /// <summary>Total submitted instance stream bytes.</summary>
    public long InstanceBytes { get; private set; }
    /// <summary>Total instance stream updates.</summary>
    public long InstanceUploads { get; private set; }

    private void Prepare(ReadOnlySpan<MeshDraw> draws)
    {
        // The float token attachment can exactly represent all integers up to 2^24.
        if (draws.Length > 1 << 24) throw new ArgumentOutOfRangeException(nameof(draws));
        _groups.Clear();
        _batches.Clear();
        if (_instances.Length < draws.Length) Grow(draws.Length);
        for (int i = 0; i < draws.Length; ++i)
        {
            ref readonly var draw = ref draws[i];
            var key = (draw.Mesh, draw.Surface.Maps);
            if (!_groups.TryGetValue(key, out int group))
            {
                _groups.Add(key, group = _batches.Count);
                _batches.Add(new Batch { Mesh = (GpuMesh)key.Mesh, Maps = (GpuMaps?)key.Maps ?? _device.White });
            }
            CollectionsMarshal.AsSpan(_batches)[group].Count++;
            _batchIndices[i] = group;
        }

        int offset = 0;
        var batches = CollectionsMarshal.AsSpan(_batches);
        foreach (ref var batch in batches)
        {
            batch.Start = offset;
            offset += batch.Count;
            batch.Count = 0;
        }
        int first = draws.Length, last = -1;
        for (int i = 0; i < draws.Length; ++i)
        {
            ref var batch = ref batches[_batchIndices[i]];
            int index = batch.Start + batch.Count++;
            var next = new Instance(in draws[i], i + 1);
            ref var current = ref _instances[index];
            if (index < _valid && MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref current, 1))
                .SequenceEqual(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref next, 1)))) continue;
            current = next;
            first = Math.Min(index, first);
            last = Math.Max(index, last);
        }
        if (last >= first)
        {
            _valid = 0;
            UploadRange(first, last - first + 1, first == 0 && last + 1 == draws.Length);
        }
        _valid = draws.Length;
    }

    private void Grow(int count)
    {
        int capacity = Math.Max(count, Math.Max(16, _instances.Length * 2));
        int size = checked(capacity * sizeof(Instance));
        FreeStream();
        _valid = 0;
        _buffer = _device.CreateBuffer(SDLGPUBufferUsageFlags.Vertex, size);
        var info = new SDLGPUTransferBufferCreateInfo { Size = (uint)size, Usage = SDLGPUTransferBufferUsage.Upload };
        _transfer = SDL.CreateGPUTransferBuffer(_device.Handle, &info);
        Check(!_transfer.IsNull);
        _batchIndices = new int[capacity];
        _instances = new Instance[capacity];
    }

    private void UploadRange(int start, int count, bool full)
    {
        var mapped = SDL.MapGPUTransferBuffer(_device.Handle, _transfer, true);
        Check(mapped != null);
        _instances.AsSpan(start, count).CopyTo(new Span<Instance>(mapped, count));
        SDL.UnmapGPUTransferBuffer(_device.Handle, _transfer);
        var commands = SDL.AcquireGPUCommandBuffer(_device.Handle);
        Check(!commands.IsNull);
        var pass = SDL.BeginGPUCopyPass(commands);
        if (pass.IsNull)
        {
            SDL.CancelGPUCommandBuffer(commands);
            Check(false);
        }
        var source = new SDLGPUTransferBufferLocation { TransferBuffer = _transfer };
        var dest = new SDLGPUBufferRegion
        {
            Buffer = _buffer, Offset = (uint)(start * sizeof(Instance)), Size = (uint)(count * sizeof(Instance)),
        };
        // Cycling a partial destination could discard the unchanged instances.
        SDL.UploadToGPUBuffer(pass, &source, &dest, full);
        SDL.EndGPUCopyPass(pass);
        Check(SDL.SubmitGPUCommandBuffer(commands));
        InstanceUploads++;
        InstanceBytes += dest.Size;
    }

    private void FreeStream()
    {
        if (!_buffer.IsNull) SDL.ReleaseGPUBuffer(_device.Handle, _buffer);
        if (!_transfer.IsNull) SDL.ReleaseGPUTransferBuffer(_device.Handle, _transfer);
        _buffer = default;
        _transfer = default;
    }
}
