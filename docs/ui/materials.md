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
Removing a subtree releases each occurrence. Clear the map reference when
the last owner leaves. Never mutate a value still used by another node.
Reclaim entries so a continuously changing color cannot grow a history.
Rendering borrows the current value by readonly reference and snapshots
it into the existing command. Independent panel cursors and culled nodes
therefore do not extend the lifetime of an internal lookup key.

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

The initial comparison measured **73 ns inline and 114 ns shared** for
one visible part changing roughness every frame. To isolate the regression,
run `--material-cost` on a 100,000-part scene with 256 initial finishes
and 192 visible parts. Use the same Release benchmark executable with
each rendering assembly. This mode keeps the correctness and allocation
checks while skipping storage budgets that differ between revisions.

Windows x64, .NET 11 Release. Alternate forward and reverse order across
15 runs per variant. Each run warms each workload for at least 300 ms,
then measures nine batches of 1,024 iterations. Each cell is the median
of the 15 run medians in nanoseconds. The intermediate build changes
journal replay but keeps the old palette and whole-command replacement.

| Work per iteration | Inline `e5a7db5` | Shared `fba89da` | Replay only | Current |
| --- | ---: | ---: | ---: | ---: |
| Create, write and read back, coalescing edits | 7 | 33 | 33 | 23 |
| Create, write, resolve the journal and read back | 13 | 39 | 39 | 28 |
| Repeat unchanged material and submit | 34 | 34 | 34 | 34 |
| Switch two existing finishes and submit | 69 | 89 | 66 | 52 |
| Animate roughness and submit | 70 | 116 | 92 | **61** |

The first two rows are independent probes, so their times do not add to
the submission rows. The last three include assignment, submission to a
CPU recording target, and readback checks. They exclude GPU execution and
presentation. The middle half of roughness run medians ranged from 69 to
76 ns inline, 111 to 119 ns with the first shared implementation and 59 to
65 ns now. The current median is **12.9% below inline** and **47.4% below
the initial shared implementation**. The 10% overhead goal applies to
this submitted frame. An isolated setter with readback still costs more
than inline storage. These results do not predict a full-assembly repaint.

The original shared path released and reinserted the sole animated
entry each frame, hashing the old finish once and the new one twice.
It also repeated a bounds test and rebuilt the command. Reusing the
visible position removed 24 ns in the intermediate comparison. Editing
exclusive entries, reusing bucket lookups and updating commands by
reference saved another 31 ns together. On this x64 Tier 1 JIT, replacing
the 120-byte command with a `with` expression emitted three managed
reference write helpers. Updating the material field emitted one.

The measured loops allocated **0 B** on the calling thread after warmup.
The first split from 256 to 257 live finishes can still grow the table.
CI uses `--materials` to check storage, allocations, command counts,
bounds visits, world updates and snapshots independently of machine speed.
A repeated assignment visits zero commands. A changed visible surface
visits one command and zero bounds with a stationary camera.
The [material checks](../../tests/TedToolkit.Hexa.Rendering.Checks/MaterialChecks.cs)
also exercise 128 simultaneous edits over 1,024 warmed frames, a full
palette, map validation, two panels at different journal positions,
mixed mesh and pose edits and reentry after culling.
