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

The inline implementation stored a 32-byte material on every node, including
groups. The palette removes that field. The initial white simple
surface is implicit. A scene with only defaults needs no material arrays.
The first override creates a scene-local lookup. Share by exact color,
metallic, roughness, shading mode and map reference identity. Do not merge
distinct image objects even if they contain identical pixels. Validation
and texture disposal remain the device owner's responsibility.

Each live value has a reference count. Repeated writes first compare
against the last live key's value. On a match, comparing the destination
and current keys detects a no-op without loading the old material. On a
miss, check the current value before searching for another matching entry.
Always resolve the destination before changing ownership.
If there is no match, reuse an exclusive key and replace its index entry.
A shared entry loses one reference and the edited node takes another
entry. White needs no entry. A hint remembers the last live key for
consecutive writes of the same finish. Releasing its last owner clears
the hint.

### Grouped lookup

The old hash table followed links through 40-byte entries. Shuffling the
values changed the distribution of collisions, so a failed lookup could
fetch several unrelated materials. The current index stores groups of
eight contiguous 32-bit words. Seven words hold a key and a hash tag.
The eighth counts live entries that probed beyond this group. A zero
count ends an unsuccessful search, even after earlier keys were removed.
The probe wraps at the end of the array.

A portable `Vector256<int>` comparison screens the tags together. The
renderer reads a candidate material only after a tag hit. Full equality,
including texture reference identity, decides whether to share. Physical
factors normalize signed zero in the hash. Simple tints use component
hashes that also handle NaN. No public hash or equality contract changes.

Each palette entry records a use count and the location of its index
cell. This costs four bytes more per indexed finish than the old linked
table. It avoids rehashing and searching for the old material when
removing or replacing a home entry, including after temporary sharing.
A spilled entry revisits preceding groups to decrement their counters.
Free entries reuse the count for the free list.

### Node state and replay

Each node uses a 64-byte hierarchy slot and an 8-byte entry in a separate
array for generation, pending edit and traversal flags on x64. Validating
a handle and coalescing a material write can now access the dense state
array without loading transforms and hierarchy links. The 4,096 visible
nodes in the locality benchmark span 32 KiB of state, down from 288 KiB
of interleaved records. These are array footprints. The benchmark does
not measure hardware cache misses. The application can keep writing
materials immediately, in its own order, without explicit keys.

Removing a subtree releases each occurrence. Clear the map reference when
the last owner leaves. Never mutate a value still used by another node.
Reclaim entries so a continuously changing color cannot grow a history.
Rendering borrows the current value by readonly reference and snapshots
it into the existing command. Independent panel cursors and culled nodes
therefore do not extend the lifetime of an internal lookup key.

For a material-only queue with at least eight vectors of slot numbers,
the resolver checks its minimum and maximum. Coalescing guarantees one
entry per slot. If the range length equals the count, the batch covers
every slot in that range. It can then clear state and write the journal
sequentially. A hole, a removal, a mesh edit or a pose edit takes the
ordinary path. The material setter still takes effect immediately.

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
dotnet run --project benchmarks/TedToolkit.Hexa.Rendering.Benchmark -c Release -- --material-locality
dotnet run --project tests/TedToolkit.Hexa.Rendering.Checks -c Release
```

The [benchmark](../../benchmarks/TedToolkit.Hexa.Rendering.Benchmark/Materials.cs)
uses 100,000 translation-only placements of a shared triangle. Capacity
is reserved. The scene and shared BVH used 17.554 MiB with inline materials
at `e5a7db5`. Of that, 3,200,032 bytes belonged to material values,
including the implicit root. The two node arrays together still use 72 bytes per slot on x64.

| Custom materials | Material array payload | Scene + BVH payload | Managed heap with one panel |
| ---: | ---: | ---: | ---: |
| 0 (white) | 0 B | 14.502 MiB | 14.92 MiB |
| 1 | 400,044 B | 14.883 MiB | 15.30 MiB |
| 2 | 400,084 B | 14.884 MiB | 15.30 MiB |
| 256 | 412,292 B | 14.895 MiB | 15.31 MiB |
| 100,000 | 3,200,032 B | 17.554 MiB | 17.97 MiB |

One shared finish saves **87.5% of the material payload** and **15.2%
of the combined scene and index**. The last column gives the earlier
[managed heap probe](culling.md#where-the-memory-goes) with 192 visible
parts. The payload columns exclude object headers, mesh data, textures,
panel snapshots and GPU resources. Each GPU instance still carries its
own factors. A change within the same mesh and map batch updates one
128-byte record. Changing maps can also move an instance between batches.

Each nonempty palette uses a four-byte lookup per reserved position.
Each reserved finish has a 32-byte value and eight bytes of metadata.
Up to eight entries use linear search. Larger palettes use two additional
four-byte index words per reserved finish. With 256 entries the new
index adds 1 KiB compared with the previous implementation. Separate
arrays add a fixed header cost. Free entries are reused before growing.
An exclusive finish can animate without reserving another entry.
Batch edits can temporarily need both old and new finishes. For example,
replacing one shared finish with 256 new ones can peak at 257 live values.
The capacity doubles at that boundary. At 100,000 reserved slots, a
32,769th simultaneous custom value would push the next table above the
direct-array budget, so the scene converts once. The conversion can hold
both arrays temporarily. Returning to fewer finishes keeps the current
storage until capacity grows or the scene is released.

## Update cost

At `b20b5eb`, updating 4,096 roughness values in shuffled order took
173.81 µs versus 113.24 µs in order. The **53.5%** difference combined two
changes. The handles were shuffled and the material phases were drawn
from a shuffled set. The second change affects hash collisions and
temporary sharing. Some new finishes are still in use by parts awaiting
their turn. A first write can join an existing entry and a later one can
split from it. The timings below separate those input changes.

### Method

The comparison uses the same benchmark executable with `b20b5eb` and the
current rendering assembly. Each test uses 100,000 placements on Windows
x64, .NET 11 Release, Intel Core i7-14700HX. Seven processes per version
alternate launch order. Both use processor affinity mask `0xFFFC` to
reduce variation across cores. Each cell reports the median of the seven
process medians. All timed loops allocated **0 B on the calling thread**
after warmup. Frame times include writes, a CPU recording target and
readback checks. They exclude startup, GPU execution and presentation.

The [batch benchmark](../../benchmarks/TedToolkit.Hexa.Rendering.Benchmark/MaterialBatches.cs)
keeps 4,096 of the 100,000 parts visible and starts each case with the
same 256 finishes. Each case owns an independent scene and panel. After
warming the group for 300 ms per case on average, it alternates forward
and reverse order for 31 samples. Each sample has 65,536 edits. This
keeps the workloads close in time and avoids inheriting another case's
free list or tables. The setup memory of these separate scenes is outside
the timed region.

### Isolating write order and values

Use `--material-batch` for the comparison. The two controls each keep one
variable fixed. OrderOnly shuffles handles while assigning the same stream
of roughness values. ValuesOnly leaves handles in order and uses shuffled
starting phases. Scattered applies both permutations. Each uses the same
seed (42). The 4,096 slots form one contiguous block. Timing excludes setup.
For a separate breakdown, `--material-locality` adds timestamps around
the assignment loop. Its timings include this instrumentation.

| Pattern | Previous frame | Current frame | Previous gap | Current gap |
| --- | ---: | ---: | ---: | ---: |
| Animate | 107.76 µs | 83.76 µs | 0.0% | 0.0% |
| OrderOnly | 120.41 µs | 88.34 µs | 11.7% | 5.5% |
| ValuesOnly | 164.64 µs | 85.36 µs | 52.8% | 1.9% |
| Scattered | 167.16 µs | 85.83 µs | 55.1% | 2.5% |

The original value distribution had more impact than handle order.
For the mixed case the new path saves **48.7%** against the old one.
The gap is **2.5%** using the ratio of frame medians. Taking each
process's mixed penalty first gives a median of 2.6% and a
range of -1.1% to 8.2%. The 10% goal is a comparison
of typical timings, with no per-run guarantee. Absolute times vary with
processor placement, runtime optimization and host load.

### Many parts

Recolor switches between two shared finishes. Animate gives each edited
node a distinct roughness. Split/merge alternates those finishes with a
shared one. For smaller batches Scattered edits a shuffled subset of the
visible slots. Each cell compares the previous and current **microseconds
per frame**. One frame submits once after all edits.

| Edits per frame | Recolor | Animate | Split/merge | Scattered |
| ---: | ---: | ---: | ---: | ---: |
| 128 | 2.24 → 1.92 | 3.33 → 2.38 | 2.85 → 2.27 | 3.59 → 2.43 |
| 1,024 | 18.05 → 16.03 | 29.63 → 19.05 | 21.48 → 18.41 | 43.20 → 20.03 |
| 4,096 | 72.64 → 66.44 | 107.76 → 83.76 | 90.91 → 78.68 | 167.16 → 85.83 |

A palette with 256 background finishes and 4,096 distinct animations
reserves 8,192 entries. It occupies **793,220 bytes** including all
100,001 keys, up 32 KiB from 760,452 bytes. A direct array would take
3,200,032 bytes. A separate three-run engineering comparison tested
doubling the number of index cells. The mixed median was 112.71 µs
versus 105.59 µs with the cell location stored per entry. The latter was
selected for speed. The table capacity can still grow on a new peak.

### One part

For `--material-cost`, the 100,000-part scene has 192 visible parts and
256 starting finishes. The probe uses nine samples of 1,024 iterations
per case after warmup. Write and readback include material construction.
These rows measure independent workloads.

| Work per iteration | Previous | Current |
| --- | ---: | ---: |
| Write and read back | 20 ns | 15 ns |
| Write, resolve and read back | 26 ns | 21 ns |
| Repeat and submit | 36 ns | 37 ns |
| Switch two existing finishes and submit | 54 ns | 58 ns |
| Animate roughness and submit | 60 ns | 51 ns |

A single switch and a no-op cost 4 ns and 1 ns more respectively in this
comparison. The bulk design favors total time across many edits.

CI runs both `--materials` and `--material-batch` with deterministic work,
storage and allocation checks. The [material tests](../../tests/TedToolkit.Hexa.Rendering.Checks/MaterialChecks.cs)
also cover signed zero, hint invalidation, free-slot reuse, mixed edits,
map retirement, journal wrap, delayed panels, 32 colliding tints and
4,096 handles reshuffled every frame. CI repeats the checks with hardware
intrinsics disabled. In a separate
[GPU check](../../tests/TedToolkit.Hexa.Rendering.Checks/GpuChecks.cs)
on Windows D3D12 and Vulkan, 1,024 consecutive instances shared 128
animated finishes in shuffled order for 1,024 warmed frames. Each frame encoded 1,024
records, uploaded a single 128 KiB range and issued one draw call with
0 B of managed allocations on the calling thread. This assumes the same
mesh and maps. Changing texture batches can require additional transfers.
