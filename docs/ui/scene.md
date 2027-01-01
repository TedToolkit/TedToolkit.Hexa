# Scene, resources and GPU submission

See [automatic material sharing](materials.md) for per-part edits, texture identity and memory costs.
See [scene storage](storage.md) for the pose layout and shared index.
See [frustum culling and large assemblies](culling.md) for camera changes, storage and regression gates.

## P0 and P1 submission contract

Keep one `Scene` for an assembly. Add parts once, then edit their state
through node handles. Fluent calls and property assignments edit the same
occurrence. Reading a transform returns a snapshot. A handle never borrows
an array element across a resize. Use `view.Mesh` or `view.Draw(span)` for
one-frame geometry. The bounded light rig is independent of geometry.

```csharp
// In setup
_joint = _scene.Group();
_bolt = _joint.Add(mesh).Position(1, 0, 0).Scale(0.5f).Material(steel);

// In the frame
_joint.Rotation = rotation;
_bolt.Visible = showBolt;
using var view = window.Viewport(_panel).Draw();
if (view.Clicked()) _selected = view.Pick(_scene)?.Node;
view.Draw(_scene);
if (_selected is { IsAlive: true } part) view.Outline(part).Draw();
```

### Migrating the preview API

| Previous call | Current call |
| --- | --- |
| `scene.Objects.Add(...)` | `var part = scene.Add(mesh).Material(paint)` for a persistent part, or `view.Draw(span)` for prepared commands |
| `part.Local = pose` | `part.Transform = pose` |
| `part.At(x, y, z)` | `part.Position(x, y, z)` or `part.Position = offset` |
| `part.Surface = paint` | `part.Material = paint` |
| `draw.Surface` | `draw.Material` |
| `Lighting.Environment` | `Lighting.EnvironmentIntensity` |
| `Lighting.Map` | `Lighting.EnvironmentMap` |

`Position`, `Rotation`, `Scale`, `Transform` and `Material` support fluent
setup and direct property writes. Use `Quaternion` for rotations and
`Vector3` for position and scale. `.Scale(2)` applies uniform scale.
`Visible` changes local visibility and `IsVisible` accounts for parents.
A matrix submitted through `Draw(in matrix)` is borrowed for that call.
Calling `.Transform(matrix)` explicitly captures a value for the builder.

### Change propagation

1. Queue changed roots once. Resolve ancestors before descendants and
   visit only affected subtrees. A material change touches one occurrence.
   A bounded journal stores slot numbers and a monotonically increasing
   sequence. Each panel reads independently. A panel that misses the
   retained history takes a fresh snapshot. Editors can pick before drawing.
2. Keep a dense visible command list and slot-to-command lookup per panel.
   Unchanged leading scenes check the journal cursor in constant time with
   respect to object count. Lighting changes reuse the list.
   A panel caught up on geometry with an unchanged culling view can
   [replay material edits](materials.md#storage-and-lifetime) by updating
   just the surface field of each affected visible command. It skips
   bounds tests and matrix composition. Camera changes update membership
   through the shared bounds tree.
   Resource retirement forces validation before reuse. Public commands
   outside the cached scene keep normal declaration semantics.
3. Retain the mapping from command to batch and from batch position to
   command. A swap with the last live element closes holes. Each mesh and
   texture combination owns its own growable instance buffer. Update only
   changed records, coalesce adjacent positions and issue separate copies
   for distant edits. Transfer staging and one copy pass are shared.
   Never cycle a partially replaced destination.
4. Measure hierarchy visits, command comparisons, CPU instance encoding,
   upload ranges and bytes independently. A static frame must revisit zero
   objects. Moving one leaf must touch one instance regardless of scene
   size. Check two panels at different rates, empty and mixed submissions,
   disposal, subtree edits, slot reuse, material migration and sparse edits.
   Warmed loops must allocate zero managed bytes on the rendering thread.

Initialization, growth, switching scenes, changing an enclosing pose,
and recovering lost journal history can take linear work.
Structural edits can also require sorting to rebuild the shared index. GPU rasterization still depends on visible geometry. Timings
for a recording target exclude actual GPU encoding and transfer.

## Design and contract

A scene combines a tracked forest with panel-wide lights.
`scene.Add(mesh)` returns a value handle. `scene.Group()` creates a transform
without geometry. Each handle carries a scene reference, slot and generation.
The public API exposes no numeric ID. Removing a branch retires all its
handles. Slot reuse must never revive them. Visible nodes are visited parent
first. A hidden parent preserves the local visibility of its descendants.
Local transforms compose scale, rotation and translation. System.Numerics
uses row vectors, so world = local × parent world. Keep-world reparenting
must reject cycles, singular parents and unrepresentable shear before editing.

A frame borrows mesh buffers, materials and maps. It accepts tracked objects,
anonymous draws, spans, lights and temporary transform scopes. The frame's
closing brace submits one image. A copy cannot commit a second time.

```csharp
// Setup
var root = scene.Group();
var arm = root.Group().Position(0, 1, 0);
var bolt = arm.Add(boltMesh).Material(steel);

// Update and draw
arm.Transform = Transform.Identity.Translate(0, 1, 0).RotateY(angle);
using var view = window.Viewport(panel).Draw();
if (view.Clicked()) selected = view.Pick(scene)?.Node;
view.Draw(scene);
if (selected is { IsAlive: true } node)
    view.Outline(node).Color(accent).Width(2).Draw();
using (view.Transform(previewPose))
    view.Mesh(previewMesh).Material(paint).Draw();
```

### Batching

Keep scene edits separate from GPU allocation. Dirty ancestors invalidate
descendant world matrices. Reuse traversal and command arrays. Batch opaque
occurrences by mesh and texture set. Per-instance attributes carry affine
position and normal transforms, material factors and an internal draw token.
Use a second vertex stream, with zero first-instance and batch-relative
buffers. Camera and light constants are separate. A static view
reuses its image. Track mesh uploads, instance bytes, main draws and
composites separately. The flange target is four draws for eighteen parts.

### Picking

CPU pick acceleration is shared per mesh. Traverse world bounds, then
intersect a ray in mesh space while preserving its world parameter.
A hit reports the node, original triangle number, world point, normal and
distance. Only tracked geometry participates. A pointer release following
an orbit gesture must never select. Input coordinates use the actual panel,
the current projection and physical aspect ratio. A separate visible-token
attachment supports edge compositing without synchronous GPU readback.
Selection belongs to the panel and is independent of mesh or batch identity.

### Surface assets

No environment asset is required. Direct lights describe emitters. An
optional environment supplies incident light and reflections from the
surroundings. Without one, retain the procedural studio or set environment
gain to zero. Bake irradiance, GGX roughness mips and a BRDF lookup table
offline. Load the results once. Texture coordinates belong to the geometry,
independent of lighting. A plain vertex stays at 24 bytes. A UV vertex adds
two floats. Base color uses sRGB decoding. Normal and packed occlusion,
roughness and metallic data are linear. UV seams require split vertices.
No Filament runtime or geometry kernel is involved.

### Verification gates

Exercise stale nodes, parent changes, visibility, nonuniform scale,
two cameras, empty scenes, first-frame picks, selection and material
changes. Compare real GPU pixels and submission counters. Measure each
of 1,024 warmed frames using the rendering thread's managed allocation
counter. Initialization, resource creation and capacity growth are measured
separately. Keep shader inputs and packed CPU offsets in lockstep.
## Choosing a submission path

Use `view.Mesh(mesh).Material(surface).Draw()` for a handful of temporary
objects. Use `view.Draw(draws.AsSpan())` for an existing array of anonymous
draws. Use `scene.Add(mesh)` for selectable occurrences and keep the
result in a field when you need to animate it. A scene owns the nodes and
borrows the resources. Assigning `part.Mesh` keeps its identity. Assigning
null turns it into a group. Dispose the old resource only when every borrower
has finished. A node copy still edits the same occurrence. A copied
`Transform` or `Material` is a snapshot.

```csharp
// Upload on the render thread when geometry or assets change.
var part = device.CreateMesh(vertices, indices, uv);
var maps = device.LoadMaps("paint.png", "normal.png", "orm.png");
var finish = new Material(Vector3.One, metallic: 1, roughness: 1).WithMaps(maps);
var bolt = scene.Add(part).Material(finish);
var studio = device.LoadEnvironment("Studio");

// Each frame
using var view = window.Viewport(panel).Environment(studio).Draw();
view.Draw(scene);
```

The optional UV span has one float2 per vertex, with (0,0) at the top left.
The sampler repeats. The shader reconstructs a tangent frame from derivatives
and falls back to the mesh normal for degenerate UVs. The packed map uses
R for indirect occlusion, G for roughness and B for metallic. Channels
multiply material factors, so paint with metallic zero stays dielectric.
Material maps use one mip level. Use `CreateMaps(width, height, rgba, normal,
orm)` for already decoded RGBA8 buffers with equal dimensions. Each missing
normal or ORM input gets a neutral texel. A mapped draw without UVs fails
before GPU submission. Keep all maps alive on their creating device.

## Environment and baking

An environment describes light arriving from distant directions. A local
point light still has its own position and range. A material's base color,
normal and ORM maps follow the surface UVs. Environment cubes use the normal
and reflected view direction. The background is independent. Omit
`.Environment(...)` to use the analytic studio. For direct lights alone
choose `.Lighting(Lighting.Custom with { EnvironmentIntensity = 0 })` and submit lights.

The [Gallery bake](../../build/bake-studio.py) uses the Python standard
library and an analytic HDR studio, cosine-weighted diffuse samples and
GGX importance sampling. Run `python build/bake-studio.py` to regenerate
the checked-in assets. Loading requires no Python or external tool.
For a separate panorama, the optional [PowerShell helper](../../build/bake-environment.ps1)
prepares commands for the [Khronos sampler](https://github.com/KhronosGroup/glTF-IBL-Sampler).

```powershell
./build/bake-environment.ps1 -Sampler ./cli.exe -Panorama ./Studio.hdr -OutputDirectory ./Baked -PlanOnly
```

Remove `-PlanOnly` to invoke an installed CLI with a new output directory.
The helper's argument plan was tested. The external executable was unavailable
for an end-to-end bake. Check the output against this loader profile.

- `diffuse.ktx` and `specular.ktx` or their .ktx2 equivalents. KTX2 takes
  precedence. Use uncompressed little-endian RGBA16F cubes in +X, -X, +Y,
  -Y, +Z, -Z order. Orientation metadata is not applied.
- Store cosine-weighted diffuse radiance and a specular chain from smooth
  to rough with perceptual roughness linear in level. Use a linear
  `brdf.png` with N·V across X and roughness increasing down Y.
- Shader sampling combines diffuse and prefiltered specular terms with the
  lookup table. Changing the gain or map does not upload geometry.

## Interaction and cost boundaries

Use `view.Pick(scene)` for hover, or guard it with `view.Clicked()` for
selection on release. A miss returns null. A frame query measures from
the near plane. `Scene.Pick(origin, direction)` measures from the supplied
world point. Hidden nodes, singular transforms, anonymous draws and meshes
created with `pickable: false` are skipped. Set `part.Picking` to
`PickMode.Occlude` to block hits behind a nonselectable part or
`PickMode.Ignore` for pass-through. Query after edits, in the same
transform scope as the corresponding draw. Keep exact coplanar overlaps
out of selectable geometry since depth ties can depend on batch order.

One panel can outline one visible subtree at a time. The last outline
declaration wins. Submit the tracked scene once in that view. The shader
uses an internal ordinal in an R32F attachment and an eight-neighbor
inner edge. A leaf selection change reuses depth-tested color and token images.
A single root covers the whole command range. Other group selections
inspect visible commands and their ancestry to compute a token interval,
cached until membership changes. If a swap split a group across the command
list, the first group outline can move commands and redraw geometry.
The composite also runs after each geometry pass. Each panel retains
four attachments at four bytes per physical sample each, excluding backend
padding. Supersampling doubles each dimension.

The CPU pick array payload is reported by `mesh.PickBytes`. The scene index
builds on the first culled draw or pick and rebuilds after structural edits.
The next query updates changed leaves and their ancestors. Many moving
leaves switch to one bottom-up refit.
Warm up both drawing and picking at the intended maximum size. Include
the rotations and scales the scene will use, including those inherited
from a moving parent. First use of a [pose page](storage.md) can allocate.
Motion, material changes and visibility transitions can reuse capacity.
New peaks in distinct materials, growing arrays, loading images, changing scene
membership and initial picking are outside the steady-state allocation budget.
A repeated removal and insertion within reserved capacity can reuse the
scene BVH arrays and their sorting workspace. A scene generation counter retires
after 4,294,967,295 creations to prevent a stale handle from reviving.

## Performance boundaries

The first geometry declaration can be a scene. Keep it in that position
for the version check. Lights do not count as geometry. Further scenes
and individual draws are still legal and replay normally. An unchanged
leading scene visits zero command records. The light check is bounded by
the 64-light limit. Replacing a material updates its own node. A changed
local pose walks its parent chain and resolves the affected subtree.
A first snapshot, a different scene or enclosing transform, and a panel
that missed more changes than the ring can retain use the full traversal.
A resource disposal also forces a validation pass before cached reuse.

Use `WorldUpdates`, `CommandsVisited` and `Snapshots` to distinguish world
updates from panel command work. `InstancesEncoded` counts command
encodes on the GPU backend. `InstanceRanges` counts contiguous uploads
including compaction moves. `InstanceUploads` counts copy passes, and
`InstanceBytes` counts their data. The counters are cumulative except
`CommandsVisited` and `DrawCalls`. The latter describes the last geometry
pass. Check `PassCount` and `CompositeCount` to detect image reuse.
