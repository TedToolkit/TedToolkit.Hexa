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
value first and returns on equality. Otherwise release the old reference,
reuse a matching value or take a free entry, and queue one material edit.
Removing a subtree releases each occurrence. Clear the map reference when
the last owner leaves. Never mutate a value still used by another node.
Reclaim entries so a continuously changing color cannot grow a history.
Rendering borrows the current value by readonly reference and snapshots
it into the existing command. Independent panel cursors and culled nodes
therefore do not extend the lifetime of an internal lookup key.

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
growing. A continuously edited finish releases its old value first.
Batch edits can temporarily need both old and new finishes. For example,
replacing one shared finish with 256 new ones can peak at 257 live values.
The capacity doubles at that boundary. At 100,000 reserved slots, a
32,769th simultaneous custom value would push the next table above the
direct-array budget, so the scene converts once. The conversion can hold
both arrays temporarily. Returning to fewer finishes keeps the current
storage until capacity grows or the scene is released.

## Update cost

Windows x64, .NET 11 Release. Three paired runs alternated order using
the same workload with the old and new rendering assemblies. Each cell
is the median of the three run medians in nanoseconds per frame. Each run
warms for at least 300 ms and times nine batches of 1,024 frames. One
visible part is assigned a material, the scene is submitted to a recording
target and the result is read back. GPU work and presentation are excluded.

| Assignment | Two finishes, before → now | 256 finishes | All unique |
| --- | ---: | ---: | ---: |
| Repeat the current value | 31 → 34 ns | 33 → 32 ns | 31 → 33 ns |
| Switch between two finishes | 71 → 81 ns | 71 → 90 ns | 70 → 76 ns |
| Animate roughness every frame | 71 → 84 ns | 73 → 114 ns | 68 → 72 ns |

Sharing trades some edit time for lower memory. The largest measured
increase was 41 ns per frame with 256 finishes and a changing roughness.
The measured loops allocated **0 B** on the calling thread. A repeated
assignment visited zero commands. A change visited one, with zero world
updates and no new panel snapshot. These timings cover one edited part
per frame. They do not predict a full-assembly repaint.

CI checks retained arrays, allocations, command counts and pose updates.
The [storage and lifetime checks](../../tests/TedToolkit.Hexa.Rendering.Checks/MaterialChecks.cs)
also cover delayed panel replay, equal-looking but distinct image objects,
free-list reuse, a full palette and the return to sharing after growth.
