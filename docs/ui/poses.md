# Changing transforms in large assemblies

Assign `node.Position` for translation alone. Use `node.Transform` for a
complete local pose. Keep the scene and handles across frames.

```csharp
static void Update(ReadOnlySpan<SceneNode> parts, ReadOnlySpan<Transform> poses)
{
    for (int i = 0; i < parts.Length; ++i)
    {
        var node = parts[i];
        node.Transform = poses[i];
    }
}
```

Submit the scene once after edits. Property reads see the latest local
values immediately. World queries, picking and rendering resolve pending
work. The CPU retains authoritative world transforms for all views.

## CPU work

The scene coalesces repeated writes to one slot. For 64 or more
independent leaf transforms, every parent is already resolved. Compose
each changed world pose once, mark the corresponding spatial leaf dirty
and copy the changed slot indices to the replay journal. No descendant
walk or membership recount is needed. Parent edits, removals and mixed
edits keep the general hierarchy path. The spatial index refits pending
bounds when a query or camera traversal needs it.

For at least 256 edits and at most one 64-bit word per changed slot,
a reusable bitset orders scattered slots before composition and replay.
An already ordered queue skips the bitset pass. A more sparse queue
uses its original order to bound work by the number of edits. For
100,000 reserved parts the bitset costs 12,504 bytes on first qualifying
use. `Scene.StorageBytes` counts it. Warm this capacity and the relevant
[pose pages](storage.md) before measuring steady allocations.

A panel caught up to the last pose batch can change just the affected
fields of its retained commands. A static frustum still tests each
changed occurrence. Crossing a visibility boundary, moving the camera,
repacking a selection, missing a batch or changing mesh or material
ownership can require ordinary command replay and full instance records.
An enclosing transform is composed before upload.

## GPU scatter

Each hardware instance has eight float4 attributes. The first three
hold world matrix columns with translation in W. The following three
hold inverse rows for normals. Color, shading factors and the selection
token occupy the final two attributes. A compact edit ends with an exact
batch-local offset in the last W lane. The uniform stride selects the
operation in [HLSL](../../src/TedToolkit.Hexa.Rendering.SDL3/Shaders/Scatter.hlsl)
and [Metal](../../src/TedToolkit.Hexa.Rendering.SDL3/Shaders/Scatter.metal).

| Edit | Transfer per changed instance | GPU work |
| --- | ---: | --- |
| Position | 16 B | Replace three translation lanes |
| Material | 32 B | Replace two material attributes |
| Transform | 64 B | Write the affine transform and compute the three inverse rows |
| Full instance | 128 B | Copy the complete record directly |

For a full transform the shader takes the cross products of the three
linear columns and divides by the signed determinant. This supports
mirrors and inherited shear. A zero determinant uses identity normal
rows, matching the CPU fallback. Unique offsets prevent competing
writes. Partial groups of at least 64 edits use scatter when their
offsets are unordered or split into at least 64 runs. Small groups and
complete replacements still use direct copies. Compact groups share a
single upload and each gets its own compute pass. The device edit buffer
grows on demand. The translation and transform workloads use 64 and
256 KiB respectively, excluding driver cycling.

## Reproduce

```powershell
$bench = 'benchmarks/TedToolkit.Hexa.Rendering.Benchmark'
dotnet build $bench -c Release
foreach ($mode in '--position-changing', '--transform-changing', '--transform-culled') {
    dotnet run --project $bench -c Release --no-build -- $mode
}
foreach ($driver in 'direct3d12', 'vulkan') {
    foreach ($mode in '--position-changing', '--transform-changing') {
        dotnet run --project $bench -c Release --no-build -- $driver $mode
    }
    dotnet run --project tests/TedToolkit.Hexa.Rendering.Checks -c Release -- --gpu $driver
}
```

[Benchmark source](../../benchmarks/TedToolkit.Hexa.Rendering.Benchmark/ChangingSelection.cs)
and [process measurements](../../benchmarks/results/rendering/poses.csv)
are in Git. The comparison uses the same benchmark harness against
`b75e9c2` and the candidate on Windows x64, .NET 11 Release,
Intel Core i7-14700HX, affinity mask `0xFFFC`. The CPU uses five
processes per renderer and workload, the GPU three. Values are medians
of process medians. The harness uses 32 precomputed selections of 4,096
distinct parts sampled without replacement from 100,000 slots, seed 1234.
The subset changes each frame, may overlap the previous subset and
repeats after 32 frames. Ordered and shuffled runs apply the same poses
to the same parts. Sampling, sorting and trigonometry are outside the timer.
Position changes depth. Transform also changes rotation about Z and
applies a nonuniform scale. All 100,000 commands remain visible.

### CPU recorder

Each process takes 11 samples of 32 frames per order after at least
256 frames and 750 ms of warmup. The table includes writes and scene
submission in µs per frame. The fixed-frustum case tests 4,096 bounds
per frame. It excludes camera motion and picking.

| Workload | Old ordered | Old shuffled | New ordered | New shuffled | Order penalty before → after |
| --- | ---: | ---: | ---: | ---: | ---: |
| Position | 226.19 | 292.47 | 100.51 | 104.92 | 29.3% → 4.4% |
| Transform | 422.29 | 512.50 | 256.80 | 289.61 | 21.4% → 12.8% |
| Transform with frustum | 585.88 | 767.86 | 422.65 | 479.24 | 31.1% → 13.4% |

The shuffled transform setter alone took 117.90 µs versus 142.50 µs.
The complete shuffled frame improved by 43.5%. The two full transform
cases still exceed a 10% order penalty. Timings vary with desktop load
and hardware. Per-run comparisons are available in the CSV.

### Offscreen rendering

Each GPU process warms 64 frames and measures seven samples of 32
frames per order. One mesh, one triangle per occurrence, one indexed
draw, 800 × 480 output, no culling. Times in ms include CPU writes,
submission, drawing, compositing and one GPU wait per sample. The redraw
control changes just the background to force both passes. This measures
throughput without presentation. There are no isolated GPU copy timers.

| Driver | Shuffled edit | Old completed | New completed | New redraw only |
| --- | --- | ---: | ---: | ---: |
| D3D12 | Position | 14.482 | 0.951 | 0.878 |
| D3D12 | Transform | 14.478 | 0.965 | 0.852 |
| Vulkan | Position | 9.593 | 0.839 | 0.776 |
| Vulkan | Transform | 9.858 | 0.930 | 0.812 |

The old path issued 3,931.84 copies per frame on average, totaling 512
KiB. The new path issues one copy in each case and adds one 16-byte
compute uniform. Steady updates allocated 0 B on the calling thread.
CI runs all three CPU workloads and checks world updates, command
counts, capacity and allocations. Local D3D12 and Vulkan tests compare
pixels with fresh uploads, including nonuniform and negative scales,
zero scale, selection and maps. Metal source is included but has not
been tested on macOS.
