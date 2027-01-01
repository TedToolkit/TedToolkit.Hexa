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

## Dense transform batches

A full pose write normally changes the position. The setter validates the
new pose directly in that case. If the position matches, the setter checks
both the incoming and normalized pose for equality to avoid invalidation.
A position-only write continues to bypass rotation and scale.

Sparse scenes keep optional pages of 128 basis records. When these pages
already cover at least seven eighths of reserved slots, the next eligible
batch with a linear change copies them into one contiguous array. At
100,000 parts the array holds 100,001 records of 64 bytes including the
root, or 6.10 MiB. It replaces the old pages. Both can be live during the
one-time copy. This avoids a page lookup per random read or write. The
array subsequently grows with scene capacity. Warm through the transition
before testing steady-state allocation.

After coalescing and ordering edits, four eligible siblings occupy four
`Vector4` lanes. The kernel gathers quaternion components and scale axes,
computes all nine scaled rotation coefficients, then stores three basis
rows per slot. This keeps the persistent layout suitable for individual
property writes. Siblings can share the implicit root or any translated
parent. Mixed parents, inherited linear transforms, identity locals,
short tails, sparse storage and disabled hardware acceleration use the
ordinary composition path. All paths update bounds and the edit journal.

The frustum stores its four side planes by coefficient so a single
`Vector128<float>` comparison can test a box against all four. Near and
far keep the depth convention of the camera. Both paths use the same
scale-dependent cancellation allowance. Tests compare world matrices
with scalar composition, including mirrored and singular scales,
translated parents, inherited shear, tail lengths, growth and slot reuse.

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

### CPU recorder at `cf11710`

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
The complete shuffled frame improved by 43.5%. Both full transform
cases exceeded a 10% order penalty in this run. Timings vary with desktop load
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

## Comparing dense pose updates

Run from the repository root in PowerShell 7.2 or later with an older
Release output directory. The comparison script copies the new benchmark
into a scratch directory under `artifacts/` and replaces only the two
renderer DLLs there. Both versions execute the same harness. Supply a new
output path for each run. Omit `-Affinity` for the platform default.

```powershell
$bench = 'benchmarks/TedToolkit.Hexa.Rendering.Benchmark'
git worktree add --detach ../Hexa-pose-reference cf11710
dotnet build "../Hexa-pose-reference/$bench" -c Release
dotnet build $bench -c Release
$old = "../Hexa-pose-reference/$bench/bin/Release/net11.0"
./benchmarks/compare-poses.ps1 -BaselineDirectory $old -BaselineRevision cf11710 -Output ./artifacts/pose-wide.csv -Affinity 0xFFFC -Rounds 5
./benchmarks/compare-poses.ps1 -BaselineDirectory $old -BaselineRevision cf11710 -Output ./artifacts/pose-pinned.csv -Affinity 0xC0 -Rounds 7
```

The `separate` protocol measures ordered edits first, then shuffled
edits on a fresh scene. This reproduces the original benchmark layout.
The `paired` protocol alternates 32-frame blocks on one warmed scene.
Each order leads half of the 16 pairs and sees all eight blocks of the
256-step animation twice. Both orders use the same precomputed
selections and per-part values. Warmup is at least 1,024 frames and
750 ms. Each process reports a median per order. Each round reverses
renderer launch order. Both protocols check steady managed allocations
on the calling thread and reject unexpected snapshots, command visits,
world-update counts, bounds tests and storage growth.

For a single paired run, append `--paired` to a CPU pose command above.
A world matrix read after the writes resolves queued transforms before
panel submission, so the cost of ordering and composition can be measured
separately. Replay includes remaining measurement overhead and the
visibility tests when enabled. Each column has its own median and the
components need not sum exactly to the total. The fixed camera keeps
every part in view and tests 4,096 changed bounds per frame. Boundary
crossings and camera motion are covered by correctness tests.

### Results in µs per frame

The following two tables compare `cf11710` against the change introducing
the SIMD files. Timings are medians across processes. "Ratio of medians"
is shuffled divided by ordered minus one, using the two displayed totals.
"Median paired gap" computes the same percentage **within each process**
before taking the median. This keeps the two orders together when system
load varies. Negative gaps can reflect noise. All measured updates
allocated 0 B on the calling thread.

**Original affinity** (`0xFFFC`, five processes per case, [raw data](../../benchmarks/results/rendering/pose-simd-wide.csv))

| Workload | Old ordered | Old shuffled | New ordered | New shuffled | Shuffled change | Ratio of medians | Median paired gap |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Position | 125.53 | 153.30 | 119.27 | 133.59 | -12.9% | +12.0% | +16.3% |
| Transform | 310.28 | 313.33 | 280.41 | 262.46 | -16.2% | -6.4% | +1.3% |
| Transform with frustum | 430.91 | 457.02 | 391.08 | 390.02 | -14.7% | -0.3% | +2.8% |

For full transforms, all five new paired gaps were below 10% with and
without the fixed frustum. They ranged from −7.9% to +6.0% without
culling and −1.1% to +3.4% with culling. The old renderer's paired
medians were already +5.0% and +2.0% in this run. The absolute times
show the effect of the code changes more clearly. Ordered times also
fell, by 9.6% and 9.2%. Position-only edits bypass the matrix kernel
and still showed a +16.3% median paired gap.

| Shuffled workload | Writes before → after | Resolve before → after | Replay before → after |
| --- | ---: | ---: | ---: |
| Transform | 108.43 → 90.39 | 89.62 → 65.72 | 121.60 → 106.03 |
| Transform with frustum | 104.59 → 94.17 | 84.32 → 68.52 | 270.93 → 225.93 |

The original separate-scene protocol on the same affinity gave **+10.1%**
without culling (249.99 → 275.27 µs ordered to shuffled) and **+1.7%**
with culling (401.91 → 408.92 µs). Shuffled times improved by 4.2% and
15.6% over the reference in that protocol. This comparison missed the
10% goal in the first case.

**Two logical processors** (`0xC0`, seven processes per case, [raw data](../../benchmarks/results/rendering/pose-simd.csv))

| Workload | Old ordered | Old shuffled | New ordered | New shuffled | Shuffled change | Ratio of medians | Median paired gap |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Position | 568.71 | 557.41 | 407.83 | 474.57 | -14.9% | +16.4% | +14.3% |
| Transform | 883.01 | 920.78 | 932.95 | 907.73 | -1.4% | -2.7% | +5.7% |
| Transform with frustum | 1746.10 | 1828.45 | 1128.62 | 1713.11 | -6.3% | +51.8% | +7.4% |

This run experienced large swings in both versions, including the
position-only control. The largest paired frustum gap was +51.8% and
two of seven processes exceeded 10%. Both the individual results and
the aggregate ratio are included. Treat 10% as a performance target,
not a per-frame guarantee. CI guards allocations and work counts without
a wall-clock gate on shared machines.
