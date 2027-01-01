using System.Numerics;
using System.Runtime.InteropServices;
using Hexa.NET.SDL3;
using static TedToolkit.Hexa.Rendering.SDL3.GpuDevice;

namespace TedToolkit.Hexa.Rendering.SDL3;

public sealed unsafe partial class GpuTarget
{
    // Match Scatter.hlsl and Scatter.metal. Batch offsets and selection
    // tokens fit exactly in float at the existing 2^24 instance limit.
    // The stride in float4s is also the shader's operation selector.
    private int EditStride => BatchUpdate switch
    {
        UpdateKind.Translation => 1,
        UpdateKind.Material => 2,
        UpdateKind.Transform => 4,
        _ => throw new InvalidOperationException("A full instance is not a compact edit."),
    };

    [StructLayout(LayoutKind.Sequential, Size = 16)]
    private struct EditWindow
    {
        internal uint First, Count;
        internal float Mapped;
        internal uint Stride;
    }

    private SDLGPUBufferPtr _editBuffer;
    private int _editCapacity;

    /// <summary>Reserved device bytes for compact instance edits, excluding driver cycling.</summary>
    public long EditCapacityBytes => (long)_editCapacity * sizeof(Vector4);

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
        var next = _device.CreateBuffer(SDLGPUBufferUsageFlags.ComputeStorageRead, checked(capacity * sizeof(Vector4)));
        if (!_editBuffer.IsNull) SDL.ReleaseGPUBuffer(_device.Handle, _editBuffer);
        _editBuffer = next;
        _editCapacity = capacity;
    }

    private void PackEdits(ReadOnlySpan<MeshDraw> draws, Vector4* output)
    {
        foreach (var batch in _pending)
        {
            if (!batch.Scatter) continue;
            foreach (int offset in batch.Changes)
            {
                int index = batch.Commands[offset];
                ref readonly var draw = ref draws[index];
                if (BatchUpdate == UpdateKind.Material)
                {
                    var surface = draw.Material;
                    *output++ = new(surface.BaseColor, surface.IsPhysical ? 1 : 0);
                    *output++ = new(surface.Metallic, surface.Roughness, index + 1, offset);
                }
                else
                {
                    var m = draw.Transform;
                    if (BatchUpdate == UpdateKind.Transform)
                    {
                        *output++ = new(m.M11, m.M21, m.M31, 0);
                        *output++ = new(m.M12, m.M22, m.M32, 0);
                        *output++ = new(m.M13, m.M23, m.M33, 0);
                    }
                    *output++ = new(m.Translation, offset);
                }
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
                var window = new EditWindow
                {
                    First = first, Count = n, Mapped = batch.Maps == _device.White ? 0 : 1, Stride = (uint)EditStride,
                };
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
