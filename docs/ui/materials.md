# Automatic material sharing

## Contract

```csharp
var scene = new Scene(capacity: 100_000);
var steel = Material.Metal(new Vector3(0.7f, 0.75f, 0.8f));
var left = scene.Add(bolt).Material(steel);
var right = scene.Add(bolt).Material(steel);

left.Material = Material.Paint(Vector3.UnitX);
left.Material = right.Material;
```

Keep the same value API and generation-checked node handles. There is no
public material key, registration step or new resource to dispose.
A getter returns a snapshot. Changing one occurrence only queues that
occurrence in the panel journal. Two handles for the same occurrence still
observe the same edits. Direct mesh calls and spans keep their existing
value semantics.

## Storage and lifetime

The previous scene stored a 32-byte material on every node, including
groups. Factor this field out of the slot. The initial white simple
surface is implicit. A scene with only defaults needs no material arrays.
The first override creates a scene-local lookup. Share by exact color,
metallic, roughness, shading mode and map reference identity. Do not merge
distinct image objects even if they contain identical pixels. Validation
and texture disposal remain the device owner's responsibility.

Count references to each live value. A setter compares against the current
value first and returns on equality. Find the destination before changing
ownership. Reuse a matching entry even when the old one has a single owner.
If there is no match, edit an exclusive entry in place and relink it only
when its hash bucket changes. A shared entry instead loses one reference
and the edited node takes another entry. White needs no entry. The hash
only selects a bucket. Full equality decides whether to share.

Two integers on the store remember the last live key and its bucket.
Consecutive writes of the same finish can verify it directly. Editing
that exclusive key again can reuse its previous bucket. Dropping the
last owner invalidates the hint. Growth rehashes all live entries and
the insertion records the new bucket. The hint holds no object references.

Nearby floating-point values often have identical low bits. The palette
combines physical factors, discards the sign contribution of negative zero
and uses the high bits of a Fibonacci hash to select a bucket. Simple
tints use float equality-compatible component hashes, including for NaN.
Texture identity still participates in lookup. No public hash or equality
contract changes.
Removing a subtree releases each occurrence. Clear the map reference when
the last owner leaves. Never mutate a value still used by another node.
Reclaim entries so a continuously changing color cannot grow a history.
Rendering borrows the current value by readonly reference and snapshots
it into the existing command. Independent panel cursors and culled nodes
therefore do not extend the lifetime of an internal lookup key.

The bounded journal advances a wrapping write position. Each panel reads
relative to it, avoiding two integer divisions per changed occurrence.
A panel exactly one journal length behind can replay all entries. A panel
further behind refreshes its snapshot. Growth resets the write position
and invalidates earlier history.

The scene tracks the last geometry change as a single sequence number.
If a panel has already seen that change, its culling view is unchanged
and its journal cursor is valid, it can replay surface edits directly.
It skips culled slots and validates new maps before updating visible
commands. A later visibility change reads the current material. Mesh,
pose and visibility edits take precedence over a pending surface edit.
A panel that missed any of those changes uses normal scene replay.

The retained command span is writable only inside the renderer. Its
owner updates the 32-byte material through a reference to the command,
avoiding a copy of the matrix, mesh and node. `MeshDraw` is no longer a
`readonly` record struct. Its public properties remain init-only and
copies obtained earlier keep their original values.

Select storage by retained payload. When a growing palette would cost
more than one value per reserved slot, switch to a direct array. This
bounds the all-unique case and removes hashing from further edits.
Reconsider sharing when scene capacity grows. Keep the high-water
capacity between edits. Initial allocation, a new peak in distinct values
and representation changes are growth events. Repeated edits within
warmed capacity must allocate zero managed bytes.

## Checks

Compare reserved 100,000-part scenes with default, shared, alternating,
many repeated and unique materials. Include the palette and all lookup
arrays in `Scene.StorageBytes`. Exercise independent edits, repeated
values, removal, slot reuse, two views, culling, maps, missed journal
history and a new color every frame. Check command counts, world updates,
GPU instance transfers, memory and steady allocations separately. Compare
Release timing with the inline build on the same machine.

## Measurements

```powershell
dotnet run --project benchmarks/TedToolkit.Hexa.Rendering.Benchmark -c Release -- --materials
dotnet run --project benchmarks/TedToolkit.Hexa.Rendering.Benchmark -c Release -- --material-cost
dotnet run --project benchmarks/TedToolkit.Hexa.Rendering.Benchmark -c Release -- --material-batch
dotnet run --project tests/TedToolkit.Hexa.Rendering.Checks -c Release
```

The [benchmark](../../benchmarks/TedToolkit.Hexa.Rendering.Benchmark/Materials.cs)
uses 100,000 translation-only placements of a shared triangle. Capacity
is reserved. The scene and shared BVH used 17.554 MiB with inline materials
at `e5a7db5`. Of that, 3,200,032 bytes belonged to material values,
including the implicit root. The base slot is now 72 bytes on x64.

| Custom materials | Material array payload | Scene + BVH payload | Managed heap with one panel |
| ---: | ---: | ---: | ---: |
| 0 (white) | 0 B | 14.502 MiB | 14.92 MiB |
| 1 | 400,044 B | 14.883 MiB | 15.30 MiB |
| 2 | 400,084 B | 14.884 MiB | 15.30 MiB |
| 256 | 411,268 B | 14.894 MiB | 15.31 MiB |
| 100,000 | 3,200,032 B | 17.554 MiB | 17.97 MiB |

One shared finish saves **87.5% of the material payload** and **15.2%
of the combined scene and index**. The last column uses the separate
[managed heap probe](culling.md#where-the-memory-goes) with 192 visible
parts. The payload columns exclude object headers, mesh data, textures,
panel snapshots and GPU resources. Each GPU instance still carries its
own factors. A change within the same mesh and map batch updates one
128-byte record. Changing maps can also move an instance between batches.

Each nonempty palette uses a four-byte lookup per reserved position.
One 40-byte entry holds a material, a use count and a link. Up to eight
entries use linear search. Larger tables also reserve four bytes per
bucket and verify equality after hashing. Free entries are reused before
growing. An exclusive finish can animate without reserving another entry.
Batch edits can temporarily need both old and new finishes. For example,
replacing one shared finish with 256 new ones can peak at 257 live values.
The capacity doubles at that boundary. At 100,000 reserved slots, a
32,769th simultaneous custom value would push the next table above the
direct-array budget, so the scene converts once. The conversion can hold
both arrays temporarily. Returning to fewer finishes keeps the current
storage until capacity grows or the scene is released.

## Update cost

The original 7 ns inline and 23 ns shared figures included construction,
assignment and readback. A single inline value lived directly on the node.
The shared path checks a node key, looks for an equal value, maintains
ownership and may move an exclusive entry between buckets. A getter
follows the key again. An unchanged value still returns immediately.

The following tables use the same Release benchmark executable with
three rendering assemblies on Windows x64, .NET 11. The seven runs
per version alternated between forward and reverse order. Each workload warms for
at least 300 ms, then times nine samples. Each cell shows the median of the seven
run medians. Each measured loop allocated **0 B on the calling thread**.
Submission uses a CPU recording target and includes readback checks.
It excludes GPU execution, presentation and initial capacity growth.

### One part

Run `--material-cost` for 1,024 iterations per sample. The main workload
has 100,000 parts, 256 initial finishes and 192 visible parts.
The write probes coalesce repeated edits to the same node until resolved.

| Work per iteration | Inline `e5a7db5` | Shared `042e75d` | Current |
| --- | ---: | ---: | ---: |
| Create, write and read back | 8 ns | 24 ns | **19 ns** |
| Create, write, resolve the journal and read back | 14 ns | 29 ns | 26 ns |
| Repeat unchanged material and submit | 37 ns | 36 ns | 35 ns |
| Switch two existing finishes and submit | 73 ns | 55 ns | 51 ns |
| Animate roughness and submit | 78 ns | 65 ns | **57 ns** |

The same write probe on a three-part scene forced into direct storage
took 11 ns in both shared implementations. With a single live entry in
a small linear palette it took 12 ns previously and 13 ns now. A hashed
palette still costs more than either. These probes change the storage
mode and working set, so their differences are estimates. The rows
are independent measurements. The isolated shared write is still
slower than inline. Submission benefits from replaying just the material
field through a reference, without testing bounds or copying a 120-byte
command.

### Many parts

Run `--material-batch`. For comparisons against older assemblies only,
`--material-batch --compare` skips the current storage and zero-bounds
requirements. All versions must still produce the expected command
counts, visibility and readback without growing storage, allocating,
taking extra snapshots or updating world transforms.

The [batch benchmark](../../benchmarks/TedToolkit.Hexa.Rendering.Benchmark/MaterialBatches.cs)
holds 4,096 of 100,000 parts in view with 256 starting finishes. Each sample
contains 65,536 edits. Every frame updates the stated number of parts and
submits once. Recolor alternates between two existing finishes. Animate
gives each edited part a distinct roughness. Split/merge alternates those
individual finishes with a common one. Scattered shuffles both the visible
handles and initial roughness phases with a fixed seed. This simulates
irregular edits within the visible block. The 4,096 visible slots are
contiguous in the scene. Times below are **microseconds per submitted frame**.

| Edited parts | Pattern | Inline | Previous shared | Current | Time saved vs previous |
| ---: | --- | ---: | ---: | ---: | ---: |
| 128 | Recolor | 5.36 | 4.21 | 2.42 | 42.5% |
| 128 | Animate | 5.30 | 4.70 | 3.67 | 21.8% |
| 128 | Split/merge | 5.12 | 3.99 | 3.16 | 20.8% |
| 128 | Scattered | 6.40 | 4.88 | 4.22 | 13.7% |
| 1,024 | Recolor | 42.79 | 36.19 | 18.31 | 49.4% |
| 1,024 | Animate | 45.42 | 47.88 | 31.17 | 34.9% |
| 1,024 | Split/merge | 42.42 | 33.45 | 23.01 | 31.2% |
| 1,024 | Scattered | 50.65 | 47.16 | 43.63 | 7.5% |
| 4,096 | Recolor | 167.76 | 120.39 | 75.58 | 37.2% |
| 4,096 | Animate | 174.49 | 184.42 | 113.24 | 38.6% |
| 4,096 | Split/merge | 163.78 | 134.59 | 96.12 | 28.6% |
| 4,096 | Scattered | 191.65 | 204.78 | 173.81 | 15.1% |

Consecutive equal writes benefit most from the live-entry hint. Shuffled
edits have less locality and still need independent bucket lookups.
For 4,096 distinct animations the palette can reach 4,352 live finishes.
Its 8,192-entry capacity and 100,001 keys occupy **760,452 bytes**.
The direct array would take 3,200,032 bytes. The hint adds two integers
per store and the journal cursor adds one integer per scene. There are
no new per-node fields or arrays. The retained payload numbers exclude
object headers and scalar fields.

CI runs both `--materials` and `--material-batch` with deterministic work,
storage and allocation checks. The [material tests](../../tests/TedToolkit.Hexa.Rendering.Checks/MaterialChecks.cs)
also cover signed zero, hint invalidation, free-slot reuse, mixed edits,
map retirement, journal wrap and delayed panels. In a separate
[GPU check](../../tests/TedToolkit.Hexa.Rendering.Checks/GpuChecks.cs)
on Windows D3D12 and Vulkan, 1,024 consecutive instances shared 128
animated finishes for 1,024 warmed frames. Each frame encoded 1,024
records, uploaded a single 128 KiB range and issued one draw call with
0 B of managed allocations on the calling thread. This assumes the same
mesh and maps. Changing texture batches can require additional transfers.
