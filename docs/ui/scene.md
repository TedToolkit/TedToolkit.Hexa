# Scene, resources and GPU submission

## Design and contract

A scene combines a compact list of anonymous draws with a tracked forest.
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
var arm = root.Group().At(0, 1, 0);
var bolt = arm.Add(boltMesh).Material(steel);

// Update and draw
arm.Local = Transform.Identity.Translate(0, 1, 0).RotateY(angle);
using var view = window.Viewport(panel).Draw();
if (view.Clicked()) selected = view.Pick(scene)?.Node;
view.Draw(scene);
if (selected is { IsAlive: true } node)
    view.Outline(node).Color(accent).Width(2).Draw();
using (view.Transform(previewPose))
    view.Mesh(previewMesh).Material(paint).Draw();
```

### P0 and P1

Keep scene edits separate from GPU allocation. Dirty ancestors invalidate
descendant world matrices. Reuse traversal and command arrays. Batch opaque
occurrences by mesh and texture set. Per-instance attributes carry affine
position and normal transforms, material factors and an internal draw token.
Use a second vertex stream, with zero first-instance and batch-relative
buffer offsets. Camera and light constants are separate. A static view
reuses its image. Track mesh uploads, instance bytes, main draws and
composites separately. The flange target is four draws for eighteen parts.

### P2

CPU pick acceleration is shared per mesh. Traverse world bounds, then
intersect a ray in mesh space while preserving its world parameter.
A hit reports the node, original triangle number, world point, normal and
distance. Only tracked geometry participates. A pointer release following
an orbit gesture must never select. Input coordinates use the actual panel,
the current projection and physical aspect ratio. A separate visible-token
attachment supports edge compositing without synchronous GPU readback.
Selection belongs to the panel and is independent of mesh or batch identity.

### P3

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
choose `.Lighting(Lighting.Custom with { Environment = 0 })` and submit lights.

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
inner edge. A selection change reuses depth-tested color and token images.
The composite also runs after each geometry pass. Each panel retains
four attachments at four bytes per physical sample each, excluding backend
padding. Supersampling doubles each dimension.

The CPU pick array payload is reported by `mesh.PickBytes`. The scene index
builds lazily on the first query and rebuilds after structural edits.
The next query updates changed leaves and their ancestors. Many moving
leaves switch to one bottom-up refit.
Warm up both drawing and picking at the intended maximum size.
Motion, material changes and visibility transitions can reuse capacity.
Creating resources, growing arrays, loading images, changing scene
membership and initial picking are outside the steady-state allocation budget.
