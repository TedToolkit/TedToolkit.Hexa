# Frustum culling and large assemblies

## Contract

```csharp
// Once. Capacity is optional and counts groups as well as parts.
var scene = new Scene(capacity: 100_000);
var part = scene.Add(mesh).Position(1, 0, 0);

// Each frame
using var view = window.Viewport(panel).Culling(true).Draw();
view.Draw(scene);
if (view.Clicked()) selected = view.Pick(scene)?.Node;
if (selected is { IsAlive: true } node) view.Outline(node).Draw();
```

Culling defaults on for tracked scenes. Turn it off with `.Culling(false)`
or `Begin(..., culling: false)` for a reference render. Keep the main
scene first in the frame. Anonymous spans and direct mesh calls keep their
existing submission order. A panel owns visibility. Moving one camera must
never edit a node, reset its selection or affect another panel.

## Visibility changes

Share a world-space bounding volume hierarchy (BVH) across views and
picking. Mesh bounds are independent of optional triangle pick data.
Unknown bounds pass through. Use the current scope pose and the current
projection. System.Numerics row vectors and depth in [0,w] yield six
planes from the matrix columns. Reject an axis-aligned box only if it is
entirely outside one plane. Include touching geometry and use conservative
rounding at clip boundaries.

A full snapshot validates active resources and initializes the visible
command set. For a camera move, compare both the previous and the current
frustum against the same up-to-date tree. Skip entire branches inside
both or outside both using preorder escape links. Descend through uncertain
regions. Replay the scene edit journal against the new frustum, then
apply only the remaining camera membership changes. This also covers
simultaneous camera motion and pose changes. Camera-only motion with unchanged membership must encode
zero instances. Visibility changes reuse the existing dense commands,
batch slots and selection tokens. Idle frames do no traversal.
Only the leading scene gets incremental replay. Additional scenes still use
their own scope and frustum, but submit a fresh snapshot. The counters
exclude direct calls and count a part once per tracked submission.
`VisibleParts` includes conservative hits. There is no occlusion test.
Hidden parts count toward neither `VisibleParts` nor `CulledParts`.
`Scene.Pick` stays independent of any camera.

The typical camera cost follows intersected branches and changed leaves.
A camera teleport, overlapping bounds or a wall of objects crossing one
plane can still require linear work. Structural changes can rebuild the
shared tree. Changing the enclosing transform, switching the primary scene
toggling culling or losing journal history takes a fresh snapshot.

## Storage policy

Measure managed array payloads separately for the hierarchy, shared index,
mesh pick data, each target and the SDL submission path. Report native
instance and staging capacities separately. Count shared meshes once.
Compare automatic growth against explicit reservation. Avoid a second
persistent CPU copy of the GPU stream. Pack changed commands directly
into mapped staging after collecting dirty ranges. Group adjacent triangles
in compact mesh BVH leaves while retaining original triangle indices.

## Regression gates

Run portable Release checks in CI without a GPU. Compare visibility to
a separate corner projection reference, including clipping planes, two
panels, hidden and removed parts, selection, moving parents, scale,
perspective and orthographic projections. Enforce per-frame allocation,
traversal and command-work budgets on a deterministic large assembly.
Check memory budgets against actual struct sizes and array capacities.
Record timing as evidence, independent of shared runner load. Local GPU
checks compare pixels and transfer counters on D3D12 and Vulkan.

## Reproduction

Run the [Gallery](../../samples/TedToolkit.Hexa.UI.Gallery/ModelWindow.cs)
with `--viewport --assembly`. Rotate or zoom and toggle **Cull** to inspect
the same image and compare the counters. The field reuses one bolt mesh.
**Boxes** includes both internal branches and object bounds.
**Upload** counts instance data for the current frame, excluding uniforms.

![4,096 bolts in the Vulkan Gallery with 110 submitted and 3,986 rejected](assembly.png)

```powershell
dotnet run --project tests/TedToolkit.Hexa.Rendering.Checks -c Release
dotnet run --project benchmarks/TedToolkit.Hexa.Rendering.Benchmark -c Release -- --assembly
dotnet run --project benchmarks/TedToolkit.Hexa.Rendering.Benchmark -c Release -- --cpu
```

For GPU coverage, append `-- --gpu direct3d12` to the first command and
replace `--assembly` with `direct3d12` in the second. Substitute `vulkan`
for `direct3d12` to exercise the other backend. The
checks compare every RGB pixel in a 64 × 64 target with culling on and
off for two parts, a camera swap, an empty view and re-entry. The mesh
has no CPU pick data. The benchmark measures the larger assembly on fresh
GPU targets and checks upload limits on 1,024 alternating pans.

## Camera work

Windows x64, .NET 11 Release. The [portable benchmark](../../benchmarks/TedToolkit.Hexa.Rendering.Benchmark/AssemblyCost.cs)
places a shared triangle at each grid point in 400 columns. An orthographic
window spans 16 × 12 parts. The camera alternates between two positions.
The median of nine 1,024-frame batch means includes the allocation and
counter checks. Each case warms for at least 300 ms. Counts are per-frame
maxima. Timings exclude initial construction, GPU work and presentation.

| Parts | Horizontal pan in grid units | CPU µs/frame | Boxes | Object boxes | Commands visited |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 10,000 | 0 | 0.033 | 0 | 0 | 0 |
| 10,000 | 0.1 | 3.130 | 131 | 26 | 0 |
| 10,000 | 1 | 4.914 | 205 | 56 | 24 |
| 100,000 | 0 | 0.030 | 0 | 0 | 0 |
| 100,000 | 0.1 | 4.784 | 205 | 46 | 0 |
| 100,000 | 1 | 6.444 | 279 | 76 | 24 |

One column brings 12 objects in and takes 12 out. Both Windows drivers
uploaded at most 3,072 instance bytes per pan with one indexed draw.
Sub-cell movement kept the same set and uploaded zero instance bytes.
All measured loops allocated **0 B** of managed memory on the calling thread.

CI rejects any steady-frame allocation, extra snapshot, world recomputation,
incorrect part count, or idle traversal. For this grid, each pan is limited
to 2,048 boxes, 512 object boxes and 24 command visits. A sub-cell move
must leave commands alone. A fully enclosed or excluded assembly must
visit only the root during further small moves. The reserved scene and
index budgets are 85 and 69 bytes per slot respectively. The small
window permits a four-byte lookup per slot plus 40 KiB of panel arrays.
The [density check](storage.md) also covers dense poses and in-capacity rebuilds.
The separate `--cpu` check exercises unculled submissions and sparse edits.
Timings are local observations, independent of the pass criteria.

## Where the memory goes

All numbers below use 100,000 placements of **one** shared triangle
with the implicit white material. See [material costs](materials.md) for
custom surfaces.
A separate recording-target probe warmed up first, sampled
`GC.GetTotalMemory(true)` before creating the scene, after the first
pick built the spatial index, and after one draw with both objects kept
alive. The pre-change build (`4375665`) used **53.00 MiB**. The same
measurement with the current implementation gives the following deltas.

| Capacity | Submission | Scene + shared index | One recording panel | Total managed |
| --- | --- | ---: | ---: | ---: |
| Automatic | All | 19.01 MiB | 16.00 MiB | 35.01 MiB |
| 100,000 | All | 14.50 MiB | 15.88 MiB | 30.39 MiB |
| Automatic | 192 parts | 19.01 MiB | 0.53 MiB | 19.54 MiB |
| 100,000 | 192 parts | 14.50 MiB | 0.41 MiB | 14.92 MiB |

With [compact scene storage](storage.md), reservation and culling, this
view uses about 72% less than the original baseline. This grid uses only
translations. All runs include picking. If a scene never needs picking and always fits in the camera,
`.Culling(false)` on every panel avoids building the shared index.
The result depends on the visible fraction and any earlier peak. Reserve the expected number of
nodes when importing a known assembly. Automatic growth rounds 100,001
slots up to 131,072 here. Reservation keeps scene arrays at 8,406,336
bytes and the shared index at 6,800,068 bytes.
At this zoom those two allocations dominate. A second panel shares both,
but retains its own four-byte slot lookup and visible commands.

The SDL counters below report array payloads or requested buffer capacities
on two fresh targets with capacity reserved. Native staging and device
buffers can have different residency and cycling behavior.

| Resource | 192 submitted | 100,000 submitted |
| --- | ---: | ---: |
| Managed commands and lookup | 433,796 B | 16,654,980 B |
| Managed batch index and change arrays | 5,184 B | 2,648,640 B |
| GPU instance buffer capacity | 32,768 B | 16,777,216 B |
| Transfer buffer capacity | 24,576 B | 12,800,000 B |
| First instance upload | 24,576 B | 12,800,000 B |

Packing into mapped transfer memory removes a 128-byte managed shadow
per allocated instance slot. At 131,072 slots that saves another 16 MiB
on the SDL path, outside the recording-target figures. A 1,024-triangle
ring now retains 49,152 bytes of CPU pick data, down from 102,400 bytes.
Compact leaves test up to eight triangles while preserving the original
triangle number. Use `pickable: false` to retain only bounds.

The measurements exclude application models, unique mesh buffers, textures,
driver overhead and attachments. At 800 × 480, four 4-byte attachments
alone take 5.86 MiB per panel before padding, or 23.44 MiB with 2× linear
supersampling. Targets keep high-water capacities to avoid allocation churn.
Turning culling back on after showing everything reduces subsequent draw
work but does not shrink those arrays. Dispose unused targets when closing
a large assembly.
