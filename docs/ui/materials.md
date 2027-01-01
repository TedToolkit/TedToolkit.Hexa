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

When an exclusive value changes, one vector load can prove the new
finish is absent and locate a vacant cell. This requires a free lane,
zero overflow and no matching tag in the home group. Only then can the
writer relocate the entry immediately. Otherwise it probes normally,
including equality checks before a possible merge.

### Node state and replay

Each node uses 64 bytes of [hierarchy data](poses.md#rotating-scenes)
and an 8-byte state on x64.
The state retains a 32-bit generation. Its second word holds the internal
28-bit palette key, two traversal flags and the two-bit edit priority.
Handle validation, material lookup and coalescing now touch the same
state entry. Scattered writes avoid a second random lookup in a parallel
key array. The application can keep writing in its own order. The next
capacity must fit both the key field and the direct-storage byte budget.

Removing a subtree releases each occurrence. Clear the map reference when
the last owner leaves. Never mutate a value still used by another node.
Reclaim entries so a continuously changing color cannot grow a history.
Rendering borrows the current value by readonly reference and snapshots
it into the existing command. Independent panel cursors and culled nodes
therefore do not extend the lifetime of an internal lookup key.

A pure material queue has one entry per changed slot. At 64 or more
entries the resolver clears the pending flags and copies the indices
directly to the journal in one or two spans, including across wraparound.
There is no sorting, range detection or per-frame scratch buffer.
Mixed geometry edits and removals follow the ordinary resolver. The
material setter still takes effect immediately.

The bounded journal advances a wrapping write position. Each panel reads
relative to it, avoiding two integer divisions per changed occurrence.
A panel exactly one journal length behind can replay all entries. A panel
further behind refreshes its snapshot. Growth resets the write position
and invalidates earlier history.

The scene tracks the last geometry change as a single sequence number.
If a panel has already seen that change, its culling view is unchanged
and its journal cursor is valid, it can replay surface edits directly.
For one bulk batch with at least as many changes as visible commands,
it walks those commands in draw order. It compares the actual value
before marking a transfer, since some edits can be outside the view.
For smaller batches or a panel behind by several batches it follows the
journal and skips culled slots. Both paths validate new maps before
updating commands. A later visibility change reads the current material. Mesh,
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
dotnet run --project benchmarks/TedToolkit.Hexa.Rendering.Benchmark -c Release -- --material-spread
dotnet run --project benchmarks/TedToolkit.Hexa.Rendering.Benchmark -c Release -- --material-spread-all
dotnet run --project benchmarks/TedToolkit.Hexa.Rendering.Benchmark -c Release -- --material-spread-profile
dotnet run --project tests/TedToolkit.Hexa.Rendering.Checks -c Release
```

The [benchmark](../../benchmarks/TedToolkit.Hexa.Rendering.Benchmark/Materials.cs)
uses 100,000 translation-only placements of a shared triangle. Capacity
is reserved. The scene and shared BVH used 17.554 MiB with inline materials
at `e5a7db5`. Of that, 3,200,032 bytes belonged to material values,
including the implicit root. The two node arrays together still use 72 bytes per slot on x64.

| Custom materials | Extra material arrays at `bc09119` | Now | Current scene + BVH |
| ---: | ---: | ---: | ---: |
| 0 (white) | 0 B | 0 B | 14.502 MiB |
| 1 | 400,044 B | 40 B | 14.502 MiB |
| 2 | 400,084 B | 80 B | 14.502 MiB |
| 256 | 412,292 B | 12,288 B | 14.514 MiB |
| 100,000 | 3,200,032 B | 3,200,032 B | 17.554 MiB |

Packing the key into existing node state saves **400,004 bytes** in
each indexed scene at this capacity. These figures measure array payloads. They
exclude object headers, mesh data, textures, panel snapshots and GPU
resources. Each GPU instance still carries its own factors. An isolated edit updates one 128-byte record. Large scattered
material batches upload 32 bytes per edit. Changing maps can also move
an instance between batches.

Each reserved finish has a 32-byte value and eight bytes of metadata.
Up to eight entries use linear search. Larger palettes use two additional
four-byte index words per reserved finish. Separate arrays add a fixed header cost. Free entries are reused before growing.
An exclusive finish can animate without reserving another entry.
Batch edits can temporarily need both old and new finishes. For example,
replacing one shared finish with 256 new ones can peak at 257 live values.
The capacity doubles at that boundary. At 100,000 reserved slots, a
65,537th simultaneous custom value would push the next table above the
direct-array budget, so the scene converts once. The conversion can hold
both arrays temporarily. Returning to fewer finishes keeps the current
storage until capacity grows or the scene is released.

## Update cost

### Changing the selection every frame

Run `--material-changing` on the CPU recording target, or prepend the
SDL driver for an offscreen run.

```powershell
$bench = 'benchmarks/TedToolkit.Hexa.Rendering.Benchmark'
dotnet run --project $bench -c Release -- --material-changing
dotnet run --project $bench -c Release -- direct3d12 --material-changing
dotnet run --project $bench -c Release -- vulkan --material-changing
```

Each of 32 precomputed frames selects a fresh 4,096-element sample
without replacement from 100,000 retained commands. Adjacent samples
can overlap. They cycle after 32 frames. Both orders use the same seed
(1234), selected parts and per-part colors. The assignment rotates
through 256 shared finishes by part index and frame number. Even a part
selected just once per cycle changes on its next visit. Random sampling
and ordering run outside the timer. The workload uses one triangle per
part, one mesh, one map group, one indexed draw and an 800 × 480 target.

Previously the SDL backend sorted offsets and copied adjacent records
together. For sorted indices this still left **3,931.84 copies per frame**
on average. A single copy pass can contain thousands of copy commands.
Each changed part required a matrix inverse and a full 128-byte instance
record, despite only material values changing.

The [compact path](../../src/TedToolkit.Hexa.Rendering.SDL3/Scatter.cs)
sends two float4 values per part. They carry color, shading mode, metal
and roughness factors, the selection token and the batch-local offset.
A single storage-buffer upload serves all eligible batches. Each batch
gets a compute pass with its own output buffer and a 16-byte uniform
containing the edit range and map flag. Each thread replaces only the last
two instance attributes, leaving transforms and normals intact. The
[compute bindings](https://wiki.libsdl.org/SDL3/SDL_CreateGPUComputePipeline)
and [buffer flags](https://wiki.libsdl.org/SDL3/SDL_GPUBufferUsageFlags)
follow SDL's conventions. DXIL and SPIR-V were tested on Windows.
The matching Metal source is packaged but has not been run on macOS.

Only a single coalesced material batch qualifies for the material path.
[Independent leaf pose edits](poses.md) have their own compact formats. Each destination is
unique. Changed command order, mixed geometry edits, map migration, rebuilds
and delayed multi-batch replay use ordinary records. A partial group
with at least 64 edits uses scatter if unordered or split into at least
64 runs. Small and complete groups keep direct copies. A mixed frame
can contain both paths. For this workload the extra device buffer holds
128 KiB plus driver-managed cycling. It grows on demand and reuses
capacity. There is no second CPU instance array.

The GPU checks compare pixels to a fresh upload, including selection
outlines, mapped and unmapped groups, a partial thread group, mixed
transfers and a swap after changing map groups. CI runs the CPU mode
and validates every retained value across journal wrap. The optional GPU
benchmark checks one 128 KiB upload and 4,096 encoded edits per frame.
The `--compare` option after the GPU workload relaxes the compact upload
budget for the previous renderer.

#### Timings and upload cost

The same Release benchmark executable ran against `8802c6d` and the new
renderer on Windows x64, .NET 11, with affinity mask `0xFFFC`. Three
processes per version and backend alternated launch order. Each order
warmed for 256 frames and measured 11 samples of 32 frames. Reported
times are medians of process medians. The CPU recorder uses no GPU.
Submit measures through the last submission. Completed includes one
`WaitIdle` per 32 frames. Both are averages per frame, so they measure
throughput and exclude presentation. Redraw alternates the background
to force the same geometry and composite passes with no instance writes.

| Shuffled selection | Old submit | New submit | Old completed | New completed | New redraw |
| --- | ---: | ---: | ---: | ---: | ---: |
| D3D12 | 4.099 ms | 0.781 ms | 14.384 ms | 1.076 ms | 0.995 ms |
| Vulkan | 3.463 ms | 0.855 ms | 11.368 ms | 1.060 ms | 0.906 ms |

Both drivers went from **512 KiB to 128 KiB** of instance data, from
**3,931.84 copies to one** on average, and kept one copy pass per frame.
One dispatch writes the 4,096 destinations. The extra uniform is 16
bytes. All measured update loops allocated **0 B** on the calling thread.
The completed time above redraw was about 81 µs on D3D12 and 154 µs
on Vulkan. This difference includes CPU writes, replay, driver calls,
copy and compute, with CPU/GPU overlap and run-to-run noise. There are
no device timestamp queries isolating DMA. Results depend on hardware,
driver, geometry, material grouping and desktop load.

The CPU recorder measured 365.91 µs in ascending order and 363.66 µs
shuffled. The corresponding old times were 369.56 and 384.12 µs.
The new shuffled process medians varied from 240 to 366 µs. One run
had a 19.5% order penalty. These samples do not establish a consistent
CPU speedup or a per-run limit. Rotating the selected slots changes the
working set each frame. The fixed-subset measurements below also use a
different material distribution, so their timings are not directly
comparable.

### Dispersed edits across 100,000 slots

For each case, sample 4,096 unique positions without replacement
(seed 1234). The ascending control visits those same positions in slot
order. The selected set is fixed during timing. The local view places
them on a 64 × 64 grid in the frustum. The full view disables culling
so all 100,000 commands remain in the panel. Both update 4,096 commands.

OrderOnly shuffles handles once and keeps the ordered stream of values.
ValuesOnly changes the starting phases in ascending slot order. Scattered
does both. Reshuffled uses 16 precomputed permutations of handle and
phase pairs, one per frame in a sample. It preserves the exact roughness
of each part in Animate. Pair traversal has a different input layout.
Random generation and scene setup are outside the timer.

Windows x64, Intel Core i7-14700HX, .NET 11 Release, affinity `0xFFFC`.
The same benchmark DLL ran with each renderer in alternating order,
seven processes per version and view. Each process alternated case order
for 31 samples of 16 frames after warmup. Results are medians of process
medians, in microseconds per frame for writes, CPU submission and a
readback check. Each gap uses its own renderer's Animate median.
`--material-spread-profile` adds write-loop timestamps and is excluded
from these results. All measured frames allocated **0 B** on the calling
thread, with one initial snapshot and no further world or bounds work.

| Retained | Pattern | `bc09119` | Now | Old gap | New gap |
| ---: | --- | ---: | ---: | ---: | ---: |
| 4,096 | Animate | 76.81 | 73.18 | — | — |
| 4,096 | OrderOnly | 88.74 | 75.88 | +15.5% | +3.7% |
| 4,096 | ValuesOnly | 80.21 | 69.34 | +4.4% | −5.3% |
| 4,096 | Scattered | 91.59 | 72.83 | +19.3% | −0.5% |
| 4,096 | Reshuffled | 89.99 | 69.71 | +17.2% | −4.7% |
| 100,000 | Animate | 83.39 | 78.39 | — | — |
| 100,000 | OrderOnly | 94.45 | 83.48 | +13.3% | +6.5% |
| 100,000 | ValuesOnly | 86.88 | 77.13 | +4.2% | −1.6% |
| 100,000 | Scattered | 94.77 | 82.44 | +13.6% | +5.2% |
| 100,000 | Reshuffled | 92.49 | 78.62 | +10.9% | +0.3% |

The full-view OrderOnly penalty ranged from **3.2% to 13.0%** within
individual processes. Its median paired penalty was 7.4%. Scattered
ranged from 0.6% to 9.3%. The 10% target applies to typical performance.
Small negative gaps depend on inputs, code generation and host noise.
GPU transfers for scattered instances and presentation are outside this
CPU test. Tests separately change the selected subset every frame
and verify all 100,000 retained values across journal wraparound.

### Contiguous controls

Three additional alternating runs of `--material-batch` and
`--material-cost` compared the same two assemblies. With 4,096 contiguous
parts the mixed frame improved from 71.87 to 70.04 µs. Shared recoloring
fell from 62.54 to 59.88 µs. Ordered animation rose from 68.11 to 70.64 µs
(+3.7%) and split/merge from 71.72 to 75.65 µs (+5.5%). The 1,024-part
mixed frame fell from 17.58 to 15.49 µs. Single-part write and readback
held at 12 ns, animation plus submission fell from 46 to 44 ns and
repeating an unchanged finish plus submission rose from 30 to 31 ns.

### Contiguous baseline at `bc09119`

At `b20b5eb`, updating 4,096 roughness values in shuffled order took
173.81 µs versus 113.24 µs in order. The **53.5%** difference combined two
changes. The handles were shuffled and the material phases were drawn
from a shuffled set. The second change affects hash collisions and
temporary sharing. Some new finishes are still in use by parts awaiting
their turn. A first write can join an existing entry and a later one can
split from it. The timings below separate those input changes.

The comparison uses the same benchmark executable with `b20b5eb` and the
`bc09119` rendering assembly. Each test uses 100,000 placements on Windows
x64, .NET 11 Release, Intel Core i7-14700HX. Seven processes per version
alternate launch order. Both use processor affinity mask `0xFFFC` to
reduce variation across cores. Each historical cell reports the median of the seven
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

#### Isolating write order and values

Use `--material-batch` for the comparison. The two controls each keep one
variable fixed. OrderOnly shuffles handles while assigning the same stream
of roughness values. ValuesOnly leaves handles in order and uses shuffled
starting phases. Scattered applies both permutations. Each uses the same
seed (42). The 4,096 slots form one contiguous block. Timing excludes setup.
For a separate breakdown, `--material-locality` adds timestamps around
the assignment loop. Its timings include this instrumentation.

| Pattern | Previous frame | `bc09119` frame | Previous gap | `bc09119` gap |
| --- | ---: | ---: | ---: | ---: |
| Animate | 107.76 µs | 83.76 µs | 0.0% | 0.0% |
| OrderOnly | 120.41 µs | 88.34 µs | 11.7% | 5.5% |
| ValuesOnly | 164.64 µs | 85.36 µs | 52.8% | 1.9% |
| Scattered | 167.16 µs | 85.83 µs | 55.1% | 2.5% |

The original value distribution had more impact than handle order.
For the mixed case the new path saves **48.7%** against the old one.
The gap is **2.5%** using the ratio of frame medians. Taking each
process's mixed penalty first gives a median of 2.6% and a
range of -1.1% to 8.2%. The 10% goal applies to typical timings.
Absolute times vary with processor placement, runtime optimization and host load.

#### Many parts

Recolor switches between two shared finishes. Animate gives each edited
node a distinct roughness. Split/merge alternates those finishes with a
shared one. For smaller batches Scattered edits a shuffled subset of the
visible slots. Each cell shows **microseconds per frame** from
`b20b5eb` to `bc09119`. One frame submits once after all edits.

| Edits per frame | Recolor | Animate | Split/merge | Scattered |
| ---: | ---: | ---: | ---: | ---: |
| 128 | 2.24 → 1.92 | 3.33 → 2.38 | 2.85 → 2.27 | 3.59 → 2.43 |
| 1,024 | 18.05 → 16.03 | 29.63 → 19.05 | 21.48 → 18.41 | 43.20 → 20.03 |
| 4,096 | 72.64 → 66.44 | 107.76 → 83.76 | 90.91 → 78.68 | 167.16 → 85.83 |

A palette with 256 background finishes and 4,096 distinct animations
reserves 8,192 entries. The array payload fell from 793,220 bytes at
`bc09119` to **393,216 bytes** with the packed key. A direct array would
take 3,200,032 bytes. The table can still grow on a new peak.

#### One part at `bc09119`

For `--material-cost`, the 100,000-part scene has 192 visible parts and
256 starting finishes. The probe uses nine samples of 1,024 iterations
per case after warmup. Write and readback include material construction.
These rows measure independent workloads.

| Work per iteration | Previous | `bc09119` |
| --- | ---: | ---: |
| Write and read back | 20 ns | 15 ns |
| Write, resolve and read back | 26 ns | 21 ns |
| Repeat and submit | 36 ns | 37 ns |
| Switch two existing finishes and submit | 54 ns | 58 ns |
| Animate roughness and submit | 60 ns | 51 ns |

A single switch and a no-op cost 4 ns and 1 ns more respectively in this
historical comparison.

### Regression checks

CI runs `--materials`, `--material-batch`, `--material-changing`
and both spread views with work,
storage and allocation checks. The [material tests](../../tests/TedToolkit.Hexa.Rendering.Checks/MaterialChecks.cs)
also cover signed zero, hint invalidation, free-slot reuse, mixed edits,
map retirement, journal wrap, delayed panels, 32 colliding tints and
4,096 handles reshuffled every frame in both contiguous and dispersed
placements. They check every retained draw against independent expected
values and exercise equal-sized batches containing offscreen edits. CI repeats the checks with hardware
intrinsics disabled. In a separate
[GPU check](../../tests/TedToolkit.Hexa.Rendering.Checks/GpuChecks.cs)
on Windows D3D12 and Vulkan, 1,024 consecutive instances shared 128
animated finishes in shuffled order for 1,024 warmed frames. Each frame encoded 1,024
records, uploaded a single 128 KiB range and issued one draw call with
0 B of managed allocations on the calling thread. This assumes the same
mesh and maps. Changing texture batches can require additional transfers.
