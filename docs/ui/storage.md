# Scene storage

On x64 each slot has a [32-byte motion record and 32-byte part record](poses.md#rotating-scenes)
plus an [8-byte state](materials.md#node-state-and-replay). The extra array
header belongs to the scene. Shared and direct material storage are unchanged.
The figures below isolate the preceding pose and spatial-index changes.

## Budget before pose compression

At revision `fd978bc`, a reserved scene with 100,000 parts and a built
spatial index retains 29,600,292 bytes (28.23 MiB) of managed arrays on
x64. This excludes the mesh, per-panel commands and GPU buffers. Slot zero
is the implicit root. The pending list reserves only user slots.

| Array or field | Bytes per reserved slot | Reason |
| --- | ---: | --- |
| Local transform | 40 | Translation, quaternion, scale |
| World matrix | 64 | Cached composition including parent transforms |
| Material | 32 | Per-occurrence value including a map reference |
| Other node data | 48 | Mesh reference, generation, links, picking, flags and alignment |
| Edit queue and journal | 12 | One pending index and two replay entries |
| BVH nodes | 64 | Up to two 32-byte branches per slot |
| Build boxes | 24 | Also retained after moving each box into its leaf |
| Lookup and parents | 12 | Slot-to-leaf lookup and two parent indices |
| **Total** | **296** | **196 for scene data and 100 for the tree** |

## Design

Keep the public 16-byte handle, generation checks and all property and
Fluent calls. Applications do not choose a storage mode. See [automatic material sharing](materials.md) for the subsequent
change to the original inline material field.
Keep local and resolved translations inline. A translation-only path
adds two vectors and offsets the local bounds. Never decompose a world
matrix to store it. A rotated child under nonuniform scale can have shear.

Store local rotation and scale plus three full-precision world basis rows
in optional 64-byte records. Allocate these in pages of 128 slots when a
local or inherited basis first needs them. Local and world presence flags
are independent. Slot reuse clears both flags. Allocated storage stays available after
a pose returns to identity. At high page coverage the scene can switch to
[contiguous basis storage](poses.md#dense-transform-batches) for batch updates. Sparse rotations can touch many pages, so test
the fully populated case as well as the translation-only case. Count all
allocated pages and the page directory in `StorageBytes`. First use of
a new page is capacity growth. Warm the expected poses before timing.
Keep the full precision of every component and the same row-vector order.

The dynamic BVH uses its own branch storage as construction workspace.
Partition at the median on the longest axis. Compute each center key once
per level. Reuse the subtree’s unwritten output span for the sort keys.
A 32-byte branch can hold eight floats, enough even for the maximum
triangle leaf. Finish sorting before either child writes output. Stage sorted
leaves in the upper half and emit the preorder tree from the beginning.
With at most N-1 internal branches, output cannot reach an unread staged
leaf. A leaf advances by one, so its spare link can store its parent.
An internal node uses its negative item field for the parent and keeps
its escape link. A sparse edit walks those parent links. Bulk refit reads
leaf bounds in place. The immutable triangle tree keeps its range layout.
No shared pool, per-frame scratch buffers or temporary node objects.

## Verification

Run the same Release harness against the old and new rendering assemblies.
Report retained payloads, camera motion, sparse edits with picking and
moving groups with scale and rotation. Gate storage and work counts in CI.
Keep timings separate from deterministic checks. Verify exact handle
retirement, page transitions, hierarchy composition, negative scale,
visibility, material independence, multi-panel replay, culling and ray
hits. Steady frames must allocate zero managed bytes after warmup.

## Pose storage baseline at `e5a7db5`

Run the [density workload](../../benchmarks/TedToolkit.Hexa.Rendering.Benchmark/Density.cs)
and the camera workload in Release.

```powershell
dotnet run --project benchmarks/TedToolkit.Hexa.Rendering.Benchmark -c Release -- --density
dotnet run --project benchmarks/TedToolkit.Hexa.Rendering.Benchmark -c Release -- --assembly
```

The base slot at this revision was 104 bytes. Queue and journal entries still add
12 bytes per user slot. The directory costs one reference per 128 slots.
The last page grows only to the reserved tail. Each populated pose entry
adds 64 bytes. Branches and the slot lookup cost 68 bytes per position.
For 100,000 reserved user slots and one root, the measurements are as follows.

| Managed arrays, x64 | Before | Translation only | All pages populated |
| --- | ---: | ---: | ---: |
| Scene, journal, queue and pose storage | 19,600,192 B | 11,606,368 B | 18,006,432 B |
| Shared index | 10,000,100 B | 6,800,068 B | 6,800,068 B |
| **Combined** | **28.23 MiB** | **17.55 MiB** | **23.66 MiB** |
| Reduction | | **37.8%** | **16.2%** |

These are array payloads. Object headers, alignment and the application’s
own handles are extra. For example, retaining every returned `SceneNode`
in a separate 100,000-element array adds 1,600,000 bytes. A recording
panel with 192 submitted parts brought the translation-only managed heap
delta to 17.97 MiB in that revision. See [current panel costs](culling.md#where-the-memory-goes).

**Distribution matters.** In a separate 100,000-part probe, rotating the
first 782 placements used 17.61 MiB. Rotating every 128th placement
starting at the first touched all pages and used 23.66 MiB for the same
number of rotations. A rotating parent can activate a page for every
descendant. If import order is flexible, place related moving parts
together. No manual handles or sorting are required for correctness.
Deleting parts or returning to identity leaves allocated pages in place
until the scene can be collected.

## CPU comparison at `e5a7db5`

The portable workload uses a 400-column grid with 99,999 placements and
one group containing the first 256 parts. The dense case gives every
part a rotation and nonuniform scale. The camera covers 16 × 12 parts.
Each edit includes a ray query and a draw on a recording target. A group
edit resolves 257 transforms and visits 16 visible commands. The pick-only
case skips drawing. A rebuild detaches and reattaches one mesh and queries
the tree again, reusing capacity.


Windows x64, .NET 11 Release. The same benchmark executable loaded either
the rendering assembly from `fd978bc` or the current build. Five runs per
version alternated the order within each pair. The table shows the median
of those five results. Each run uses nine 1,024-frame batches after at
least 300 ms of warmup. Rebuilds use five samples after a warmup rebuild.
All measured edits and in-capacity rebuilds allocated **0 B** on the
rendering thread.

| Activity | Translation before | Translation now | Dense before | Dense now |
| --- | ---: | ---: | ---: | ---: |
| Rebuild and pick | 89.714 ms | 46.764 ms | 89.827 ms | 44.509 ms |
| Pick | 0.237 µs | 0.178 µs | 0.209 µs | 0.192 µs |
| Move one, pick and draw | 0.453 µs | 0.357 µs | 0.428 µs | 0.364 µs |
| Translate group, pick and draw | 19.561 µs | 11.972 µs | 20.086 µs | 14.866 µs |
| Rotate group, pick and draw | — | — | 20.933 µs | 18.281 µs |

Rotating a group activates inherited bases, so this case runs only on the
dense fixture. A translation-only edit batch reuses previously composed
basis rows. Drawing can borrow a refitted leaf bound from the index. If a
pose changed since the last refit, the renderer computes the current bound
directly. Both call orders are covered by the [storage checks](../../tests/TedToolkit.Hexa.Rendering.Checks/StorageChecks.cs).
Timings vary by host. CI checks storage, allocations, visible counts,
transform work, command visits and snapshot counts independently.
