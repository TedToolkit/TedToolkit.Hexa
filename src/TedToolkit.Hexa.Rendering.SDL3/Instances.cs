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

    internal Instance(in MeshDraw draw, int token)
    {
        var m = draw.Transform;
        _x = new(m.M11, m.M21, m.M31, m.M41);
        _y = new(m.M12, m.M22, m.M32, m.M42);
        _z = new(m.M13, m.M23, m.M33, m.M43);
        if (!Matrix4x4.Invert(m, out var inv)) inv = Matrix4x4.Identity;
        _nx = new(inv.M11, inv.M12, inv.M13, 0);
        _ny = new(inv.M21, inv.M22, inv.M23, 0);
        _nz = new(inv.M31, inv.M32, inv.M33, 0);
        var surface = draw.Material;
        _color = new(surface.BaseColor, surface.IsPhysical ? 1 : 0);
        _factors = new(surface.Metallic, surface.Roughness, token, surface.Maps is null ? 0 : 1);
    }
}

public sealed unsafe partial class GpuTarget
{
    private sealed class Batch
    {
        internal GpuMesh Mesh = null!;
        internal GpuMaps Maps = null!;
        internal int Index, Count, BufferBytes;
        internal int[] Commands = [];
        internal SDLGPUBufferPtr Buffer;
        internal readonly List<int> Changes = new();
        internal bool Growing, Unsorted, Scatter;
    }

    private struct Location
    {
        public Batch? Batch;
        public int Offset;
    }

    private readonly record struct Range(Batch Batch, int First, int Count);

    private readonly Dictionary<(GpuMesh, GpuMaps), Batch> _groups = new();
    private readonly List<Batch> _batches = new();
    private readonly Stack<Batch> _spares = new();
    private readonly List<Batch> _pending = new();
    private readonly List<Range> _ranges = new();
    private Location[] _locations = [];
    private int _count, _capacity;
    private int _highlightCount;
    private bool _retry, _compact;
    private SDLGPUTransferBufferPtr _transfer;

    /// <summary>Reserved instance buffer bytes, including reusable empty batches.</summary>
    public long InstanceCapacityBytes { get; private set; }

    /// <summary>Reserved upload buffer bytes, excluding driver-managed cycling.</summary>
    public long TransferCapacityBytes => (long)_capacity * sizeof(Instance);

    /// <summary>Retained managed index and change arrays for instance submission.</summary>
    public long BatchStorageBytes
    {
        get
        {
            long bytes = (long)_locations.Length * System.Runtime.CompilerServices.Unsafe.SizeOf<Location>()
                + (long)_ranges.Capacity * System.Runtime.CompilerServices.Unsafe.SizeOf<Range>();
            foreach (var batch in _batches) bytes += ((long)batch.Commands.Length + batch.Changes.Capacity) * sizeof(int);
            foreach (var batch in _spares) bytes += ((long)batch.Commands.Length + batch.Changes.Capacity) * sizeof(int);
            return bytes;
        }
    }

    /// <summary>Indexed draws in the last geometry pass.</summary>
    public int DrawCalls => _batches.Count;
    /// <summary>Total submitted instance stream bytes.</summary>
    public long InstanceBytes { get; private set; }
    /// <summary>Total copy passes containing instance uploads.</summary>
    public long InstanceUploads { get; private set; }
    /// <summary>Total contiguous instance or edit ranges copied to the GPU.</summary>
    public long InstanceRanges { get; private set; }
    /// <summary>Total full instance records and compact edits packed into mapped transfer memory.</summary>
    public long InstancesEncoded { get; private set; }

    private void Prepare(ReadOnlySpan<MeshDraw> draws)
    {
        // All ordinals through 2^24 are exactly representable by the R32F attachment.
        if (draws.Length > 1 << 24) throw new ArgumentOutOfRangeException(nameof(draws));
        bool rebuild = _retry;
        _retry = true;
        _compact = BatchUpdate != UpdateKind.Full && !rebuild && _count == draws.Length;
        if (rebuild) FreeStream();
        if (_locations.Length < draws.Length) Array.Resize(ref _locations, Math.Max(draws.Length, _locations.Length * 2));
        while (_count > draws.Length) Remove(--_count);

        // A command may move more than once while a frame is being assembled.
        // Encode its final state just once, after all edits have been applied.
        if (rebuild)
        {
            for (int i = 0; i < draws.Length; i++) Assign(i, draws[i]);
        }
        else if (_compact && !MaterialBatchOnly)
        {
            // A pure pose replay preserves each mesh, map group and offset.
            foreach (int i in ChangedCommands)
            {
                ref readonly var location = ref _locations[i];
                Mark(location.Batch!, location.Offset);
            }
        }
        else
        {
            foreach (int i in ChangedCommands)
                if (i < draws.Length) Assign(i, draws[i]);
        }
        _count = draws.Length;
        Flush(draws);
        _retry = false;
    }

    private void Assign(int command, in MeshDraw draw)
    {
        var mesh = (GpuMesh)draw.Mesh;
        var maps = (GpuMaps?)draw.Material.Maps ?? _device.White;
        ref var location = ref _locations[command];
        var batch = location.Batch;
        if (batch is null || batch.Mesh != mesh || batch.Maps != maps)
        {
            _compact = false;
            if (batch is not null) Remove(command);
            if (!_groups.TryGetValue((mesh, maps), out batch))
            {
                if (!_spares.TryPop(out batch)) batch = new Batch();
                batch.Mesh = mesh;
                batch.Maps = maps;
                batch.Index = _batches.Count;
                _groups.Add((mesh, maps), batch);
                _batches.Add(batch);
                // Strict Less keeps the first fragment at equal depth. Draw ranges before
                // their original surfaces so nearer occluders still win without depth bias.
                if (mesh.Source is not null) SwapBatches(batch.Index, _highlightCount++);
            }
            if (batch.Count == batch.Commands.Length)
            {
                int size = Math.Max(4, checked(batch.Count * 2));
                Array.Resize(ref batch.Commands, size);
                batch.Growing = true;
            }
            location.Batch = batch;
            location.Offset = batch.Count++;
            batch.Commands[location.Offset] = command;
        }
        Mark(batch, location.Offset);
    }

    private void Mark(Batch batch, int offset)
    {
        if (batch.Changes.Count == 0) _pending.Add(batch);
        else if (batch.Changes[^1] > offset) batch.Unsorted = true;
        batch.Changes.Add(offset);
    }

    private void SwapBatches(int i, int j)
    {
        if (i == j) return;
        (_batches[i], _batches[j]) = (_batches[j], _batches[i]);
        _batches[i].Index = i;
        _batches[j].Index = j;
    }

    private void Remove(int command)
    {
        ref var location = ref _locations[command];
        var batch = location.Batch!;
        int last = --batch.Count;
        if (last != location.Offset)
        {
            int moved = batch.Commands[last];
            _locations[moved].Offset = location.Offset;
            batch.Commands[location.Offset] = moved;
            Mark(batch, location.Offset);
        }
        location = default;
        if (last != 0) return;
        _groups.Remove((batch.Mesh, batch.Maps));
        if (batch.Mesh.Source is not null) SwapBatches(batch.Index, --_highlightCount);
        var tail = _batches[^1];
        _batches[batch.Index] = tail;
        tail.Index = batch.Index;
        _batches.RemoveAt(_batches.Count - 1);
        batch.Mesh = null!;
        batch.Maps = null!;
        _spares.Push(batch);
    }

    private void Collect(Batch batch)
    {
        var changes = CollectionsMarshal.AsSpan(batch.Changes);
        if (batch.Count == 0) return;
        if (batch.Growing)
        {
            int size = checked(batch.Commands.Length * sizeof(Instance));
            var next = _device.CreateBuffer(SDLGPUBufferUsageFlags.Vertex | SDLGPUBufferUsageFlags.ComputeStorageWrite, size);
            InstanceCapacityBytes += size - batch.BufferBytes;
            batch.BufferBytes = size;
            if (!batch.Buffer.IsNull) SDL.ReleaseGPUBuffer(_device.Handle, batch.Buffer);
            batch.Buffer = next;
            batch.Growing = false;
            _ranges.Add(new(batch, 0, batch.Count));
            return;
        }
        // A compact replay visits each offset once. A complete update can
        // copy the command range directly even when writes arrived out of order.
        if (_compact && changes.Length == batch.Count)
        {
            _ranges.Add(new(batch, 0, batch.Count));
            return;
        }
        if (batch.Unsorted) changes.Sort();
        int start = 0;
        while (start < changes.Length && changes[start] < batch.Count)
        {
            int first = changes[start++], last = first;
            while (start < changes.Length && changes[start] <= last + 1 && changes[start] < batch.Count)
                last = changes[start++];
            _ranges.Add(new(batch, first, last - first + 1));
        }
    }

    private void Flush(ReadOnlySpan<MeshDraw> draws)
    {
        int edits = 0;
        foreach (var batch in _pending)
        {
            batch.Scatter = _compact && Fragmented(batch);
            if (batch.Scatter) edits += batch.Changes.Count;
            else Collect(batch);
        }
        if (_ranges.Count == 0 && edits == 0)
        {
            ClearPending();
            return;
        }
        int vectors = edits == 0 ? 0 : edits * EditStride;
        if (vectors > 0) ReserveEdits(vectors);
        int count = 0;
        foreach (var range in _ranges) count += range.Count;
        int perRecord = sizeof(Instance) / sizeof(Vector4);
        int required = count + (vectors + perRecord - 1) / perRecord;
        if (required > _capacity)
        {
            int capacity = Math.Max(required, _capacity * 2);
            var info = new SDLGPUTransferBufferCreateInfo
            {
                Size = checked((uint)capacity * (uint)sizeof(Instance)), Usage = SDLGPUTransferBufferUsage.Upload,
            };
            var next = SDL.CreateGPUTransferBuffer(_device.Handle, &info);
            Check(!next.IsNull);
            if (!_transfer.IsNull) SDL.ReleaseGPUTransferBuffer(_device.Handle, _transfer);
            _transfer = next;
            _capacity = capacity;
        }

        var mapped = SDL.MapGPUTransferBuffer(_device.Handle, _transfer, true);
        Check(mapped != null);
        int offset = 0;
        foreach (var range in _ranges)
        {
            // The retained commands are the source of truth. Never read write-combined memory.
            foreach (int index in range.Batch.Commands.AsSpan(range.First, range.Count))
                ((Instance*)mapped)[offset++] = new Instance(draws[index], index + 1);
        }
        if (edits > 0) PackEdits(draws, (Vector4*)((Instance*)mapped + count));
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
        foreach (var range in _ranges)
        {
            var dest = new SDLGPUBufferRegion
            {
                Buffer = range.Batch.Buffer, Offset = (uint)range.First * (uint)sizeof(Instance),
                Size = (uint)range.Count * (uint)sizeof(Instance),
            };
            SDL.UploadToGPUBuffer(pass, &source, &dest, range.Count == range.Batch.Count);
            source.Offset += dest.Size;
        }
        if (edits > 0)
        {
            var dest = new SDLGPUBufferRegion { Buffer = _editBuffer, Size = (uint)(vectors * sizeof(Vector4)) };
            SDL.UploadToGPUBuffer(pass, &source, &dest, true);
            source.Offset += dest.Size;
        }
        SDL.EndGPUCopyPass(pass);
        if (edits > 0) ScatterEdits(commands);
        Check(SDL.SubmitGPUCommandBuffer(commands));
        InstancesEncoded += count + edits;
        InstanceUploads++;
        InstanceRanges += _ranges.Count + (edits > 0 ? 1 : 0);
        InstanceBytes += source.Offset;
        ClearPending();
    }

    private void ClearPending()
    {
        foreach (var batch in _pending)
        {
            batch.Changes.Clear();
            batch.Unsorted = false;
        }
        _pending.Clear();
        _ranges.Clear();
    }

    private void FreeStream()
    {
        foreach (var batch in _batches) ReleaseBuffer(batch);
        foreach (var batch in _spares) ReleaseBuffer(batch);
        _batches.Clear();
        _highlightCount = 0;
        _groups.Clear();
        _spares.Clear();
        _pending.Clear();
        _ranges.Clear();
        _locations = [];
        if (!_transfer.IsNull) SDL.ReleaseGPUTransferBuffer(_device.Handle, _transfer);
        if (!_editBuffer.IsNull) SDL.ReleaseGPUBuffer(_device.Handle, _editBuffer);
        _editBuffer = default;
        _editCapacity = 0;
        _transfer = default;
        InstanceCapacityBytes = 0;
        _count = _capacity = 0;
    }

    private void ReleaseBuffer(Batch batch)
    {
        if (!batch.Buffer.IsNull) SDL.ReleaseGPUBuffer(_device.Handle, batch.Buffer);
    }
}
