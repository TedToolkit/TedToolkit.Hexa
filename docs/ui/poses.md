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

For batches with linear changes, at least 256 edits and at most one
64-bit word per changed slot, a reusable bitset orders scattered slots
before composition and replay. Pure translations retain input order.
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

## Command replay and visibility

The previous 58% was 225.93 µs of a 390.02 µs CPU frame with a fixed
frustum. That timer starts after the world matrices have been resolved.
It includes command lookup and updates, mesh eligibility, world bounds,
plane tests, the rest of panel submission and timing overhead. All
4,096 changed occurrences were still visible. In that run replay with
culling disabled took 106.03 µs. Subtracting these two medians is only
an estimate of the extra work. Neither timer measures GPU execution.

### How a changed command is found

A snapshot checks whether the visible commands have consecutive scene
slots in draw order. In that case the panel remembers the first slot
and subtracts it from each changed slot. It keeps the ordinary location
table valid. Adding or removing a visible occurrence, moving a command
into a vacated position or repacking a selection invalidates the shortcut.
A replay refreshes its borrowed command span after a visibility transition
because a newly visible mesh may have grown the list. Final equality
checks still suppress uploads for edits that cancel each other out.

### Why translations used to pay for order

The previous 16.3% was the median within-process gap across five runs.
Scattered writes touch many cache lines. The old implementation also
cleared, filled and traversed a bitset to order large shuffled batches.
Ordered input skipped that work. In the previous run the resolve phase
alone took 23.63 µs shuffled versus 17.73 µs ordered.

Translation-only leaf updates now keep input order. A root occurrence
can copy its local position directly to the world position. Children
still use their parent's basis and translation. No basis rows have to
be gathered for the four-lane kernel. The GPU can scatter unique offsets
in any order. When a compact update covers the whole instance group, the
backend copies one complete range without sorting the offsets. A repeated
write, a stale panel and a batch with membership changes retain the usual
coalescing and validation rules.

### Accepting a visible box early

Each mesh retains its local box center. For a previously visible
occurrence in a pose batch, the panel transforms the center, or uses
the world position directly when the local center is zero. If the
point lies inside all six planes, the box intersects the frustum.
Otherwise the full conservative box test runs. This fallback is
essential for boxes straddling a plane. Previously hidden occurrences
skip the point test. Camera movement still uses the shared spatial
index. No extra per-node visibility history is required.

The checks cover an off-center box moving outside while its pivot stays
inside, an intersecting box with its center outside, swapped commands,
a newly populated empty buffer, and a shuffled full GPU transfer.
The paired benchmark additionally checks the expected visible count,
command count, bounds tests, world updates, snapshots, storage and
steady calling-thread allocations on every measured block.

### Reproduction

Build the same benchmark in a detached worktree at `4733cb1` and in
the current checkout. The comparison uses Windows x64, .NET 11 Release,
an Intel Core i7-14700HX and affinity `0xFFFC`. Both runs use the paired
protocol above and alternate the launch order of the renderers. Each
process replays 32 selections of 4,096 unique parts from 100,000. Camera
motion, presentation and GPU work are outside this CPU benchmark.

```powershell
$bench = 'benchmarks/TedToolkit.Hexa.Rendering.Benchmark'
git worktree add --detach ../Hexa-replay-reference 4733cb1
dotnet build "../Hexa-replay-reference/$bench" -c Release
dotnet build $bench -c Release
$old = "../Hexa-replay-reference/$bench/bin/Release/net11.0"
./benchmarks/compare-poses.ps1 -BaselineDirectory $old -BaselineRevision 4733cb1 -Output ./artifacts/replay.csv -Affinity 0xFFFC -Rounds 5 -Replay
dotnet run --project $bench -c Release --no-build -- --transform-partial --paired
$profile = 'benchmarks/TedToolkit.Hexa.Rendering.Visibility.Benchmark'
dotnet build $profile -c Release
dotnet run --project $profile -c Release --no-build > ./artifacts/visibility.csv
```

The offset fixture shifts the mesh and compensates in the camera. In
the partial case the camera sees half the grid and the benchmark checks
the exact count for each selection. The hidden case rejects every part.
These controls change the cost of lookup, culling and writes. They do
not measure an isolated plane test.

### Isolating visibility work

The [visibility benchmark](../../benchmarks/TedToolkit.Hexa.Rendering.Visibility.Benchmark/Program.cs)
compiles the renderer sources into a diagnostic executable to exercise
internal operations without adding public APIs. It visits 32 sorted
selections from a static set of 100,000 rotated, nonuniformly scaled
occurrences, all centered and visible. It rotates the order of the four
loops after warmup and checks counts and calling-thread allocations.

| Standalone loop | Median µs per 4,096 |
| --- | ---: |
| Generate world boxes into a buffer | 51.97 |
| Classify precomputed boxes | 36.56 |
| Generate and classify in one traversal | 137.93 |
| Check transformed centers | 24.71 |

The [15 samples per loop](../../benchmarks/results/rendering/visibility.csv)
include different memory access patterns, stores and JIT code paths.
The first two rows cannot be added to predict the third. The center
loop measures the favorable case. It excludes the full test for an
outside center and the cost of updating commands. End-to-end comparisons
below include both where applicable.

### Ten matched rounds against `4733cb1`

The desktop showed large timing changes across processes. We kept the
[first five rounds](../../benchmarks/results/rendering/replay.csv) and
[all five repeats](../../benchmarks/results/rendering/replay-repeat.csv).
Run `./benchmarks/summarize-replay.ps1 | Format-Table` to reproduce the
percentages. For each workload match processes by file and round. Divide
the shuffled candidate time by the shuffled reference time, subtract
one, then take the median of the ten ratios. Compute the replay share
and shuffled-versus-ordered gap within each process first. All warmed
samples reported **0 B** of managed allocation on the calling thread.

| Workload | Total change | Resolve change | Replay change | Replay share before → after | Order gap before → after |
| --- | ---: | ---: | ---: | ---: | ---: |
| Position | −15.1% | −56.3% | −5.7% | 39.9% → 44.9% | 2.4% → 4.8% |
| Position with frustum | −17.8% | −52.8% | −29.3% | 60.1% → 55.1% | 9.7% → 11.3% |
| Transform | +3.1% | +3.5% | −2.7% | 40.1% → 38.1% | 1.7% → 4.1% |
| Transform with frustum | −32.4% | −11.9% | −46.8% | 56.7% → 44.3% | 6.9% → 8.7% |
| Offset mesh | −25.1% | −1.5% | −41.5% | 56.7% → 45.7% | 2.8% → 5.5% |
| Half visible | −12.4% | +3.4% | −30.3% | 48.3% → 39.6% | 5.9% → 5.8% |
| All hidden | 0.0% | +4.4% | +0.4% | 31.2% → 34.1% | −3.3% → −7.5% |

The 16.3% historical position gap did not reproduce on the reference
build in this comparison. Removing translation ordering reduced the
absolute cost of the shuffled resolve. The measured order gap grew
on the new build and exceeded 10% with culling. Random memory accesses
remain, and ordered calls also benefit from the faster paths.
Full transforms without culling were 3.1% slower overall despite a small
replay improvement. These wall-time comparisons cannot establish a speed
guarantee. The CI checks enforce work counts and allocations.

For context, the following are **independently aggregated** median
shuffled times in µs per frame and median within-process order gaps.
The columns can move in opposite directions between runs. Taking a
ratio of two table medians gives different weights to slow processes
than taking the median of matched ratios.

**First five rounds**

| 4,096 updates | Replay before → after | Total before → after | Order gap before → after |
| --- | ---: | ---: | ---: |
| position-changing | 193.57 → 167.83 | 539.82 → 463.43 | 10.5% → 7.2% |
| position-culled | 266.87 → 217.04 | 464.11 → 412.12 | 11.3% → 11.4% |
| transform-changing | 228.22 → 350.30 | 644.79 → 1041.89 | 7.1% → 6.1% |
| transform-culled | 459.68 → 318.56 | 821.54 → 797.61 | 3.4% → 10.6% |
| transform-offset | 349.03 → 200.25 | 621.00 → 462.74 | 3.7% → 6.2% |
| transform-partial | 419.35 → 319.64 | 895.62 → 898.91 | 13.5% → 12.8% |
| transform-hidden | 120.65 → 236.88 | 497.44 → 909.54 | 12.8% → 9.6% |

**Repeat**

| 4,096 updates | Replay before → after | Total before → after | Order gap before → after |
| --- | ---: | ---: | ---: |
| position-changing | 55.89 → 74.17 | 126.60 → 153.24 | 1.1% → 1.1% |
| position-culled | 163.25 → 120.47 | 271.58 → 206.56 | 9.6% → 8.2% |
| transform-changing | 120.61 → 106.39 | 294.41 → 269.86 | 1.7% → 3.8% |
| transform-culled | 299.21 → 165.51 | 527.38 → 361.42 | 7.8% → 5.7% |
| transform-offset | 280.98 → 165.86 | 484.73 → 348.36 | 1.9% → 4.9% |
| transform-partial | 171.00 → 114.44 | 342.70 → 266.57 | 4.2% → 0.2% |
| transform-hidden | 73.50 → 72.10 | 202.81 → 207.66 | -9.1% → -10.5% |

## Motion batches

At `eee7cd7` the renderer split the x64 hierarchy record into a 40-byte slot for
motion and a parallel 24-byte record for the mesh, sibling links, last
child and picking mode. A batch of leaf edits needs the parent and first
child, local and world positions, bounds queue link and flags. It no
longer pulls mesh references into that array. At 100,000 slots the
motion array drops from about 6.10 to 3.81 MiB. The sum of the two
payloads stays at 64 bytes per slot, plus the existing 8-byte state.
There is one extra array header per scene. Both arrays grow together
and removal clears the mesh reference before a slot can be reused.

The panel borrows one or two spans from the circular journal for the
latest pose batch. With an identity panel transform and consecutive
visible commands it can address the command directly. For fixed culling
the shortcut also requires bounded meshes centered at the local origin.
A retained part whose world position lies inside all planes stays visible.
Replacing a mesh rechecks this assumption. The first uncertain position
resumes the general path **at that edit**, including the full box test
when necessary. Hiding or inserting an object disables direct addressing.
The wrapped span then uses the updated locations. No prefix is processed
twice. Camera motion, lagging panels, group changes and mixed edits keep
their existing paths. The public setters and upload formats are unchanged.

### Single scene

The [nine rounds](../../benchmarks/results/rendering/motion.csv) use the
same Windows x64 machine, .NET 11 Release and affinity mask as the previous
replay benchmark. Each process warms one 100,000-part scene and cycles
through the same 32 seeded subsets of 4,096 parts. Each block runs all
32 frames. Both traversal orders see the same animation phases. The
frustum is fixed and all parts remain visible. This measures CPU submission
including setters, world resolution and command replay, excluding GPU work.
Every measured block checks for zero calling-thread allocation, unchanged
storage, one snapshot, expected world updates, command visits and bounds tests.

| Shuffled workload vs `4e3f232` | Writes | Resolve | Replay | Total | Old → new order gap |
| --- | ---: | ---: | ---: | ---: | ---: |
| Position with frustum | −26.0% | −7.7% | −32.7% | −28.4% | +1.8% → +3.7% |
| Transform without frustum | −30.8% | −9.2% | −18.5% | −22.8% | −1.2% → −10.0% |

Each change is the median of the nine within-round ratios minus one.
The order gap uses shuffled / ordered within the same process. For context,
the candidate's independently aggregated ordered and shuffled medians
were 73.33 and 75.16 µs for Position, 175.51 and 163.07 µs for Transform.
Dividing these medians yields a different statistic. Two Position
rounds exceeded 10% (11.4% and 12.1%). The baseline itself moved from
11.3% in the previous report to 1.8% here. The stronger evidence is the
drop in shuffled time. These data do not establish an improvement in
the order gap relative to the baseline under every load.

### Checking the earlier Transform regression

In the previous ten separate-process rounds, Transform without culling
took 3.1% longer overall. Writes were 7.3% slower and resolution 3.5%
slower, while replay was 2.7% faster. The comparison cannot isolate
a cause for variation in the setters. It already rules out slower
command replay as the explanation for those aggregate results.

The [three-build control](../../benchmarks/results/rendering/transform-interleaved.csv)
loads the same benchmark assembly in three load contexts, each with
its own renderer and scene. Each process rotates through all six
execution orders across 48 measured blocks after warmup. For each
phase, match identical blocks across versions, take the median change
over the 24 shuffled blocks, then take the median over five processes.
Each block processes 32 frames. Three resident scenes change cache
pressure, so compare versions within this experiment only.

| Shuffled Transform, no culling | Writes | Resolve | Replay | Total |
| --- | ---: | ---: | ---: | ---: |
| `4733cb1` → `4e3f232` | +5.4% | −10.6% | −7.3% | −9.0% |
| `4e3f232` → current | −15.8% | +0.6% | −19.7% | −15.1% |
| `4733cb1` → current | −15.6% | −13.7% | −26.9% | −21.2% |

Only the slower writes persisted across both old-version comparisons.
The new layout improves that phase in both protocols. The small increase
in world resolution in this control is within the observed variability.

The [same control for Position with culling](../../benchmarks/results/rendering/position-interleaved.csv)
shows the limit of the single-scene result. The order gap fell from
16.8% to 12.8% under three-scene rotation. Here the gap divides each
process's median shuffled block by its median ordered block before
combining processes. Shuffled writes, resolve and replay took 24.2%,
19.2% and 27.2% less time respectively, reducing total time by 23.8%.
Ordered time also fell 23.7%. Random writes to positions and retained
commands still cost more in this larger working set. There are no
hardware counter measurements to attribute the difference to a
specific cache level. Both experiments retained all samples.

### Reproduce the motion comparison

Run in PowerShell 7.2+ from the candidate checkout. Use new output paths
for each run. The scripts keep the harness fixed and load the two
Rendering libraries from each reference build.

```powershell
$bench = "benchmarks/TedToolkit.Hexa.Rendering.Benchmark"
git worktree add --detach ../Hexa-older 4733cb1
git worktree add --detach ../Hexa-baseline 4e3f232
dotnet build "../Hexa-older/$bench" -c Release
dotnet build "../Hexa-baseline/$bench" -c Release
dotnet build $bench -c Release
$older = "../Hexa-older/$bench/bin/Release/net11.0"
$baseline = "../Hexa-baseline/$bench/bin/Release/net11.0"
$common = @{ BaselineDirectory = $baseline; Affinity = 0xFFFC }
./benchmarks/compare-poses.ps1 @common -BaselineRevision 4e3f232 -Rounds 9 -Focus -Output ./artifacts/motion.csv
./benchmarks/summarize-replay.ps1 -Path ./artifacts/motion.csv | Format-Table
foreach ($mode in 'transform-changing', 'position-culled') {
    $file = "./artifacts/$mode-interleaved.csv"
    ./benchmarks/compare-transform.ps1 @common -OlderDirectory $older -Workload $mode -Rounds 5 -Output $file
    ./benchmarks/summarize-transform.ps1 -Path $file | Format-Table
}
```

## Rotating scenes

### Where the time goes

The original stress case keeps three renderer builds in the same process
and rotates them after each block of 32 frames. A second case uses one
build, three independent scenes and three retained panels. It switches
panels **every frame**. Both use the same seed, 100,000 parts per scene,
4,096 edits per frame and a fixed camera with all parts visible. The second
case offsets the subset sequence by a third of a cycle per panel.
It runs 96 frames per block, 32 per panel. Neither case times sorting,
fixture construction or GPU work.

For the original protocol the median extra CPU time per shuffled frame
was as follows. Each entry is the median of within-process differences
between the two order medians. Columns are independent and need not add up.

| Version | Setter | World resolution | Command replay | Total |
| --- | ---: | ---: | ---: | ---: |
| `eee7cd7` | +13.66 µs | −1.02 µs | +10.47 µs | +20.56 µs |
| Current | +9.00 µs | −1.38 µs | +8.31 µs | **+14.61 µs** |

The setters have to read and update scattered slots. Replay also
loads the new world positions and compares the retained draw translations
before modifying them. Resolution immediately follows the writes to those
same slots. It showed no positive order penalty. These phase timings
are consistent with locality costs. They cannot identify a specific
cache level, TLB miss count or memory bandwidth limit.

### What changed

1. The motion record shrank from 40 to 32 bytes on x64. The first
   16 bytes hold a local position and first-child link. The other half
   holds the world position and parent link. Each nonnegative link uses
   its sign bit for one basis flag. Link changes preserve flags and basis
   changes preserve links. The bounds queue link and visibility flags
   now live with the mesh. The two records still total 64 bytes, with
   another 8 bytes for the generation, material key and edit state.
   For three 100,001-slot arrays the motion footprint falls from
   11.44 to 9.16 MiB. Total scene array payload is unchanged.
2. When commands are consecutive and the existing center test is safe,
   gather four world positions, test all four, then compare and update
   the retained translations. If any index or center needs more work,
   the scalar path starts at the beginning of that untouched group.
   It also handles tails and journal wrap. Tests cover each failing lane,
   net-zero edits, swapped commands, link changes and stale generations.
3. `Position` reads the slot and state together. A retired handle still
   throws even on a same-value write. The pose queue reuses the state
   reference and coalesces repeated writes without reading material data.
   A non-leaf or a mixed batch still requires ordinary hierarchy resolution.

Sorting the translation journal added work during resolution. Combining
the material state with pose data widened the array used for recoloring.
The selected design keeps the small material state and uses no extra
per-scene cache, prefetch instructions or public batch interface.

### Results and stopping point

These Windows x64 .NET 11 Release measurements used affinity `0xFFFC`.
The three-build files label `4e3f232` older, `eee7cd7` baseline and the
tested renderer candidate. Use the same matched block ratios and
within-process order ratios as the preceding comparison.

| Workload | Rounds | Shuffled writes | Resolution | Replay | Total | Baseline → candidate gap |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| [Position, layout and grouped replay only](../../benchmarks/results/rendering/rotation-layout.csv) | 9 | −0.3% | −8.7% | −7.5% | −3.6% | 11.2% → 11.7% |
| [Position, including setter](../../benchmarks/results/rendering/rotation-position.csv) | 9 | −12.4% | −11.1% | −9.5% | **−10.6%** | 14.2% → 10.9% |
| [Transform without culling](../../benchmarks/results/rendering/rotation-transform.csv) | 5 | −14.2% | +8.2% | −4.9% | **−5.3%** | −3.0% → −3.0% |
| [Every-frame rotation](../../benchmarks/results/rendering/rotation-frames.csv) | 7 | −21.4% | −0.6% | −14.5% | **−17.2%** | 16.8% → 19.6% |
| Single scene in the same file | 7 | −3.9% | −8.4% | +2.8% | −2.3% | −1.0% → −0.7% |

The last two rows use separate processes per build, ordered and shuffled
in the same process. Compare shuffled times within each round before
taking medians. Both multi-scene workloads improved shuffled time, but
neither met the 10% order target. The original protocol's ordered time
also fell 7.6%. Six of its nine candidate rounds exceeded 10%. The
every-frame test is more sensitive to order. Its independent medians
were 144.59 µs ordered and 174.56 µs shuffled. The 19.6% gap is the
median of seven paired ratios, not the ratio of those two medians.

During development an initial Transform control stopped on a 6,192-byte
allocation in block 40 before completing a round. The cause and renderer
version could not be determined from the old diagnostic. The harness now
identifies the failing version and block. The guard remains strict. All
completed final comparisons passed the allocation, storage and work checks.
The allocation check covers the measured thread after warmup.

At 60 Hz the original protocol's remaining 14.61 µs order cost is
about 0.09% of the 16.67 ms frame budget. Further memory-layout changes
should be justified by end-to-end profiling on real assemblies, especially
with multiple panels, camera motion and GPU uploads. These CPU results
alone do not predict frame rate.

### Reproduce scene rotation

Use PowerShell 7.2+ from the candidate checkout. Keep each output file
unique. For the layout-only comparison build `e71ffa3` in a separate
worktree and pass its benchmark output as `-CandidateDirectory` to
`compare-transform.ps1` for the Position workload.

```powershell
$bench = "benchmarks/TedToolkit.Hexa.Rendering.Benchmark"
git worktree add --detach ../Hexa-rotation-older 4e3f232
git worktree add --detach ../Hexa-rotation-base eee7cd7
dotnet build "../Hexa-rotation-older/$bench" -c Release
dotnet build "../Hexa-rotation-base/$bench" -c Release
dotnet build $bench -c Release
$older = "../Hexa-rotation-older/$bench/bin/Release/net11.0"
$baseline = "../Hexa-rotation-base/$bench/bin/Release/net11.0"
$common = @{ BaselineDirectory = $baseline; Affinity = 0xFFFC }
New-Item -ItemType Directory -Force ./artifacts | Out-Null
foreach ($mode in 'position-culled', 'transform-changing') {
    $rounds = if ($mode -eq 'position-culled') { 9 } else { 5 }
    $file = "./artifacts/rotation-$mode.csv"
    ./benchmarks/compare-transform.ps1 @common -OlderDirectory $older -Workload $mode -Rounds $rounds -Output $file
    ./benchmarks/summarize-transform.ps1 -Path $file | Format-Table
}
./benchmarks/compare-poses.ps1 @common -BaselineRevision eee7cd7 -Rounds 7 -Rotation -Output ./artifacts/rotation-frames.csv
./benchmarks/summarize-replay.ps1 -Path ./artifacts/rotation-frames.csv | Format-Table
```
