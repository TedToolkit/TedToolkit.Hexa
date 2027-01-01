using System.Numerics;
using System.Runtime.InteropServices;
using Hexa.NET.SDL3;
using static TedToolkit.Hexa.Rendering.SDL3.GpuDevice;

namespace TedToolkit.Hexa.Rendering.SDL3;

public sealed unsafe partial class GpuTarget
{
    // Match Scatter.hlsl and Scatter.metal. Batch offsets and selection
    // tokens fit exactly in float at the existing 2^24 instance limit.
    [StructLayout(LayoutKind.Sequential)]
    private readonly struct MaterialEdit(in Material surface, int token, int offset)
    {
        internal readonly Vector4 Color = new(surface.BaseColor, surface.IsPhysical ? 1 : 0);
        internal readonly Vector4 Factors = new(surface.Metallic, surface.Roughness, token, offset);
    }

    [StructLayout(LayoutKind.Sequential, Size = 16)]
    private struct EditWindow
    {
        internal uint First, Count;
        internal float Mapped;
    }

    private SDLGPUBufferPtr _editBuffer;
    private int _editCapacity;

    /// <summary>Reserved device bytes for compact material edits, excluding driver cycling.</summary>
    public long EditCapacityBytes => (long)_editCapacity * sizeof(MaterialEdit);

    private static bool Fragmented(Batch batch)
    {
        // One coalesced batch guarantees unique offsets. Preserve direct
        // copies for small runs and for complete instance replacements.
        var changes = CollectionsMarshal.AsSpan(batch.Changes);
        if (changes.Length < ScatterThreads || changes.Length == batch.Count) return false;
        if (batch.Unsorted) return true;
        int runs = 1;
        for (int i = 1; i < changes.Length; ++i)
            if (changes[i] != changes[i - 1] + 1 && ++runs >= ScatterThreads) return true;
        return false;
    }

    private void ReserveEdits(int count)
    {
        if (_editCapacity >= count) return;
        int capacity = Math.Max(count, _editCapacity * 2);
        var next = _device.CreateBuffer(SDLGPUBufferUsageFlags.ComputeStorageRead, checked(capacity * sizeof(MaterialEdit)));
        if (!_editBuffer.IsNull) SDL.ReleaseGPUBuffer(_device.Handle, _editBuffer);
        _editBuffer = next;
        _editCapacity = capacity;
    }

    private void PackEdits(ReadOnlySpan<MeshDraw> draws, MaterialEdit* output)
    {
        foreach (var batch in _pending)
        {
            if (!batch.Scatter) continue;
            foreach (int offset in batch.Changes)
            {
                int index = batch.Commands[offset];
                *output++ = new MaterialEdit(draws[index].Material, index + 1, offset);
            }
        }
    }

    private void ScatterEdits(SDLGPUCommandBufferPtr commands)
    {
        uint first = 0;
        foreach (var batch in _pending)
        {
            if (!batch.Scatter) continue;
            var dest = new SDLGPUStorageBufferReadWriteBinding { Buffer = batch.Buffer };
            var pass = SDL.BeginGPUComputePass(commands, null, 0, &dest, 1);
            if (pass.IsNull)
            {
                SDL.CancelGPUCommandBuffer(commands);
                Check(false);
            }
            SDL.BindGPUComputePipeline(pass, _device.ScatterPipeline);
            SDLGPUBuffer* input = _editBuffer;
            SDL.BindGPUComputeStorageBuffers(pass, 0, &input, 1);
            uint remaining = (uint)batch.Changes.Count;
            while (remaining != 0)
            {
                // Bound the X dimension to the portable dispatch limit.
                uint n = Math.Min(remaining, ushort.MaxValue * ScatterThreads);
                var window = new EditWindow { First = first, Count = n, Mapped = batch.Maps == _device.White ? 0 : 1 };
                SDL.PushGPUComputeUniformData(commands, 0, &window, (uint)sizeof(EditWindow));
                SDL.DispatchGPUCompute(pass, (n + ScatterThreads - 1) / ScatterThreads, 1, 1);
                UniformBytes += sizeof(EditWindow);
                first += n;
                remaining -= n;
            }
            SDL.EndGPUComputePass(pass);
        }
    }
}
