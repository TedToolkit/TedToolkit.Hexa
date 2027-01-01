# Indexed mesh viewport

## Linked assembly editor

Run `dotnet run --project samples/TedToolkit.Hexa.UI.Gallery -c Release -- --editor`.
Add `--narrow` for a stacked window. Drag a divider to change pane sizes.

The [adapter](../../samples/TedToolkit.Hexa.UI.Gallery/AssemblyEditor.cs)
maps stable integer keys to scene occurrences, including transform-only
groups. Picking a bolt expands its station and reveals the row. The tree
displays the full selection. Ctrl toggles and Shift adds in either view.
The latest added occurrence drives the gizmo and property grid.

Edit position, rotation in degrees (X pitch, Y yaw, Z roll), or positive
scale in parent-relative coordinates. Ctrl+click a numeric field to type.
Reset transform restores that occurrence's original local pose. Home
resets only the camera. Hiding a selected branch removes hidden nodes from
selection. Select a hidden row to restore it and its ancestors, or choose
Show all. The compact `--viewport` sample remains available separately.

## Decision

Keep parametric modelling, tessellation and world coordinates in the application.
Only the producer knows the tolerance, topology, units and precision it needs.
An analytic NURBS surface, a scanned mesh and a procedural part can all
supply the same rendering data. None of the three packages depend on a
geometry kernel.

| Package | Owns | Dependencies |
| --- | --- | --- |
| TedToolkit.Hexa.Rendering | Meshes, transforms, scene nodes, ray queries, orbit camera and draw descriptions | System.Numerics |
| TedToolkit.Hexa.Rendering.SDL3 | Device, assets, instanced draws, selection and shared texture | Rendering, Hexa.NET.SDL3 |
| TedToolkit.Hexa.UI.Viewport | Window integration, input and ImGui image submission | Rendering.SDL3, UI.SDL3 |

The normal UI host keeps its existing renderer. The GPU host opts into
SDL 3.4's GPU renderer. Its SDL texture has a GPU color target on the same
device. A render pass writes that target before the ImGui SDLRenderer3
backend samples it. Keep the texture alive until the backend has consumed
the frame. Readback is reserved for snapshots and tests.

## Upload once, draw many times

Create the mesh once in a GPU window's Ready method.

```csharp
_body = Device.CreateMesh(vertices, indices);
_viewport = new Viewport(Device);
```

The viewport extension accepts a window, a child or a function parameter
of type `Ui`. A chain such as `window.Text("Part").Viewport(_viewport).Draw()`
uses the remaining native content area. Hidden parents skip the viewport.

Declare instances in draw order each frame. The same mesh may occur twice
with different transforms. Objects have no user-facing IDs.

```csharp
using var window = Ui.Window("Part").FillViewport().Draw();
using var view = window.Viewport(_viewport).Draw();
view.Mesh(_body).Color(aluminum).Draw();
view.Mesh(_body).Transform(offset).Color(accent).Draw();
```

- Each vertex has local float3 position and normal, plus optional float2 UV. Use
  separate vertices for different corner normals at a sharp edge. Rebase
  large double coordinates before conversion. Use 32-bit triangle indices.
- CreateMesh validates the spans, copies them to staging memory and submits
  one upload. The caller can immediately reuse or discard its arrays.
  A mesh owns immutable buffers on one device. Replace it when geometry
  changes and dispose the retired mesh outside the active drawing scope.
- Mesh identity comes from the persistent resource reference. Draw only
  records that reference, a world matrix, material and optional scene node. It cannot re-upload
  vertices. There is no lookup by label, call site, array address or hash.
- Each viewport owns reusable ordered draw storage. Compare the current
  declarations with the previous successful pass, including count, camera,
  clear color and physical pixel dimensions. A change redraws immediately
  on scope exit. An unchanged frame still submits the image to ImGui.
  Losing a draw or clearing the list must also invalidate the image.
- Treat a viewport as a single panel. Use separate panels for different
  cameras and share meshes on the same device. Reserve the target at entry,
  handle input on its actual item and finish the GPU pass at scope exit.
- Use the render thread. Destroy panels and meshes before their device.
  Capacity growth, upload and resizing may allocate. Repeated declarations
  and camera movement must allocate zero managed bytes after warmup.

This first slice handles opaque indexed triangles. A curve producer can
tessellate a tube or a ribbon. Native line lists, point sprites, topology
selection and analytic surface evaluation are separate extensions.

## Why the mesh outlives a frame

A frame is a stack-only scope. It borrows its meshes. Disposing it ends
submission and leaves the buffers intact. Dispose a mesh only when the
model revision retires. The device holds each resource strongly until
explicit disposal or device shutdown. Never put a new mesh in a per-frame
`using` declaration. A window that keeps a model until shutdown can rely
on the device to release it.

`Mesh` is the common lifetime contract in Rendering. The SDL implementation
is sealed and internal. Application code never subclasses it. Keeping
the storage on that object avoids a second wrapper and keeps native
buffer types out of Rendering. A private owner token prevents a mesh
from another backend or device from entering an SDL pass. Changing the
contract to a concrete type would also work with a single backend, at the
cost of introducing a storage indirection or coupling it to native buffers.

The device uses render-thread disposal. Thread-safe guards and weak
tracking alone cannot ensure device lifetime or dispatch work to that
thread. No finalizer submits SDL cleanup. On .NET 8+ a host already using
TedToolkit.Raii can wrap an independently owned mesh with
`RaiiGuard.From(mesh, enableFinalizer: false)` once at acquisition. Keep
the guard alive through the last frame and dispose it on the render
thread before shutting down the device.

## Using the panel

Run the [mechanical assembly](../../samples/TedToolkit.Hexa.UI.Gallery/ModelWindow.cs)
with `dotnet run --project samples/TedToolkit.Hexa.UI.Gallery -c Release -- --viewport`.
Add `--d3d12` or `--vulkan` to request that driver. By default SDL selects
the driver. The host can also save a hidden GPU frame with
`--snapshot assembly.png`. On a headless build agent run the portable
checks instead. Add `--assembly` to start the [4,096-bolt field](culling.md)
and inspect visibility and transfer counters as the camera moves.

The flange, sleeve, bolt and washer use four uploads. Eight placements of
each fastener give 18 parts in four base draws. Each compatible mesh
and map set shares an instanced draw. A fullscreen composite applies
the visible selection outline. Click a face to highlight it on that occurrence
or clear the selection on empty space. Maps toggles the body's surface maps. IBL switches between
the baked and procedural studio. An unchanged panel has zero scene
draws and still participates in the ImGui frame. The existing event loop
sleeps when idle. Use `RequestFrame()` to wake it when a worker has queued
a new model for the render thread.

Drag to orbit, Shift+left-drag to pan and scroll to zoom. The gesture
uses the modifier at press time. Pan and orbit drags suppress selection.
**Fit all** frames every shown part, including parts outside the current
frustum. **Fit selected** frames one occurrence and its shown descendants.
Both keep the orientation and projection and reuse existing mesh uploads.
Each scene caches the world bounds for its last requested root. Fitting
that root again with a different aspect ratio or camera angle reuses the
box until geometry changes or a resource retires. The first fit after
invalidation visits the shown subtree again.

Use `camera.Fit(scene, aspect)` or `camera.Fit(scene, aspect, node)` before
opening the render frame. Pass the panel's physical width divided by height.
An empty or unavailable selection returns false and leaves the camera alone.
For custom hosts, `camera.Pan(delta, extent)` uses screen coordinates with
positive Y down. Supply the delta and extent in the same pixel units.

### Transform handles

Pass the active occurrence to the viewport builder before submitting the scene.

```csharp
using var view = ui.Viewport(panel).Gizmo(active, GizmoMode.Move).Draw();
view.Draw(scene);
```

Drag the colored X, Y or Z shaft along its screen direction. Move follows
the projected local axis through the parent transform. Rotate turns around
that axis by a quarter turn per handle length. Scale doubles the component
per handle length and preserves its sign. The pivot is the node origin.
An axis pointing straight into the camera has no usable screen direction.
Orbit to expose it. The overlay uses logical pixels and reuses the mesh.

The drag edits only the active node. Release commits, Escape restores
the starting pose, and Shift+drag remains available for panning. Choose
Off in the Gallery, pass a null node or omit the builder call to hide it.

### Selecting occurrences

Keep one `SceneSelection` per scene and pass it to the viewport. Submit the
same scene directly in world coordinates.

```csharp
using var view = ui.Viewport(panel).Selection(selection)
    .Gizmo(selection.Primary, GizmoMode.Move).Draw();
view.Draw(selection.Scene);
```

Click for the nearest pickable triangle. A plain miss clears selection.
Shift+click adds and Ctrl+click toggles. Alt+drag draws a crossing rectangle,
with Shift or Ctrl applying the same operations. Modifiers latch at press.
Escape cancels the rectangle. Shift+drag without Alt still pans.

The box query conservatively tests visible world bounding boxes against
the cropped camera frustum. It includes occluded parts but excludes hidden,
ignored, occluder-only and retired meshes. Use `selection.Rectangle` with
normalized panel coordinates to issue the same query outside ImGui.
The primary gets the silhouette and single-object tools, secondary meshes
get cyan bounding rectangles. `panel.ClickHit` supplies the latest click's
triangle for a face adapter. `FitSelection` frames the union of selected
subtrees. Call `selection.Prune()` after external edits before reading
selection outside the viewport.

The right-handed camera has Y up and
looks at its target from positive Z at zero rotation. A shorter-axis field
of view preserves framing as a window becomes narrow. Set
`panel.Camera.Orthographic` for parallel projection. Use `.Size(width, height)`
for a smaller panel or `.Supersample()` for twice the physical size on
both axes. The latter quadruples the pixel count. The gallery enables it
initially and exposes an AA checkbox. Base rendering uses one sample.
Switch PBR off for the original fixed directional shading. With PBR on,
the roughness slider affects the gold sleeve and washers. Fill controls
a cool point light. Neither slider rebuilds the mesh buffers.

## Source faces

[TurnedPart](../../samples/TedToolkit.Hexa.UI.Gallery/TurnedPart.cs) emits
two contiguous triangles per flat sector or one band of triangles per
smooth profile segment. The producer converts the original zero-based
`PickHit.Triangle` to its source face. A producer that reorders indices
must retain the corresponding mapping. For disjoint runs of a face, build
one range per run or group triangles during mesh preparation.

`device.CreateHighlight(mesh, firstTriangle, triangleCount)` creates a
non-pickable view of the existing vertex and index buffers. Cache it per
source revision. Draw it at the occurrence's current world matrix, after
declaring the scene. The GPU draws ranges first with the normal depth test,
so nearer geometry hides the selection. Each distinct range adds a draw
and instance data, without another geometry upload. Disposing the source
retires all its ranges. The Gallery clears a selection when its handle,
visibility or source mesh changes. The renderer knows no topology IDs.

## Scene data

For hierarchical parts use [scene nodes and picking](scene.md).
The Gallery uses this path. Declare the scene before any direct draws for
constant-time static reuse. Individual draws and spans can follow. An
anonymous draw has no selection identity.

```csharp
var scene = new Scene();
var node = scene.Add(part).Position(1, 0, 0).Material(coating);
scene.Lights.Add(Light.Directional(new Vector3(-1, 2, 1), Vector3.One, 2));
scene.Lights.Add(Light.Point(new Vector3(2, 2, 1), new Vector3(1, 0.7f, 0.4f), 6, 8));

// In the frame loop
using var view = window.Viewport(_panel).Lighting(Lighting.Custom).Draw();
view.Draw(scene);
```

Assign `node.Transform = pose` or update its Position, Rotation and Scale.
Use `node.Material = paint` to change the material. For existing draw arrays
call `view.Draw(commands.AsSpan())`. Lights are shared by the whole panel regardless of declaration order.
Custom starts with environment fill only. Studio and Soft add a default
directional light. Additional lights can be submitted with `view.Light(light)`.
The forward shader uses two float4 values per light and supports up to
64 lights per pass including any preset key. Exceeding the budget throws
before the extra light is recorded. The light list has no impact on mesh
upload count. Point lights use inverse square falloff with a smooth range
cutoff. Directional lights point from the surface toward the source.

## Materials and lighting

See [automatic material sharing](materials.md) for scene-local storage, per-part edits and array budgets.

A surface is per draw and a light rig is per viewport. Both are small
value descriptions. Changing either invalidates the image on the current
frame. The same uploaded mesh can be painted metal in one panel and
rendered with simple shading elsewhere.

```csharp
var brass = Material.Metal(new Vector3(0.95f, 0.72f, 0.36f), roughness: 0.3f);
var paint = Material.Paint(new Vector3(0.02f, 0.34f, 0.32f), roughness: 0.4f);
using var view = window.Viewport(_panel).Lighting(Lighting.Studio).Draw();
view.Mesh(_body).Material(paint).Draw();
view.Mesh(_sleeve).Material(brass).Draw();
```

Use linear RGB factors for materials. The metallic-roughness model uses a
GGX specular lobe, Schlick Fresnel, diffuse energy sharing, a directional
key light and an approximate procedural studio reflection. The preview
uses a display curve and sRGB output. It needs only positions and normals.
Optional [material maps and environment cubes](scene.md#environment-and-baking)
add UV detail and prefiltered reflections. Shadows, transmission and glTF
scene import are outside this preview. Keep the original
`.Color()` path for simple shaded inspection with its fixed light.
Physical materials take values in [0, 1]. Perceptual roughness has a
shader floor of 0.09 to keep the highlight finite. Set
`Lighting.Custom with { EnvironmentIntensity = 0, Exposure = 1 }` for direct
lighting only. Exposure is a linear multiplier. All surfaces are opaque.

The same [lighting functions](../../src/TedToolkit.Hexa.Rendering.SDL3/Shaders/Lighting.hlsli)
are compiled with HLSL and embedded into Metal source. The CPU sends the
active light count, environment, exposure and packed emitters as a fragment
uniform block once per changed pass. A second vertex stream holds 128 bytes per instance.
A camera move reuses that stream while the visible set stays the same.
Entering or leaving parts can change dense slots. A pose or material edit
updates the affected instances. Adjacent changes merge into one range.
Small disjoint edits share one copy pass. For a [large scattered material
batch](materials.md#changing-the-selection-every-frame), a compute shader
writes only the final two attributes of each changed instance. The
[transform path](poses.md) updates three translation lanes or the first
six attributes, including normal transforms. The draw still reads the
same 128-byte vertex stream. `InstanceUploads`
counts copy passes, `InstanceRanges` counts copies, and `InstanceBytes`
counts uploaded data. `EditCapacityBytes` reports the separate storage
buffer's reserved payload. Compute parameters contribute to `UniformBytes`.

## Device and shaders

The binding is `Hexa.NET.SDL3` 1.2.17. The UI adapter uses the repository's
existing `Hexa.NET.ImGui.Backends.SDL3` 1.0.18. The
[GPU renderer](https://wiki.libsdl.org/SDL3/SDL_CreateGPURenderer)
and [texture properties](https://wiki.libsdl.org/SDL3/SDL_GetTextureProperties)
let SDLRenderer3 use an SDL texture directly. There is no CPU copy between
the scene pass and the UI. The preview needs an SDL 3.4 GPU driver and
support for RGBA8 color, R32F tokens, RGBA16F cube sampling and D32 depth. Initialization fails with an SDL
error if the requested device or pipeline is unavailable.

The package embeds DXIL for D3D12, SPIR-V for Vulkan and Metal source for
Metal. Rebuild the surface, UV, overlay and scatter binaries from the [shader sources](../../src/TedToolkit.Hexa.Rendering.SDL3/Shaders/)
with a SPIR-V enabled [DXC](https://github.com/microsoft/DirectXShaderCompiler/releases/tag/v1.8.2505.1)
by running `./build/compile-shaders.ps1 -Dxc <absolute-path-to-dxc>`.
Keep the Metal bindings in sync with HLSL and the CPU layouts. Only the
offline shader build requires DXC.

## Checks

```powershell
dotnet run --project tests/TedToolkit.Hexa.Rendering.Checks -c Release
dotnet run --project tests/TedToolkit.Hexa.Rendering.Checks -c Release -- --gpu direct3d12
dotnet run --project tests/TedToolkit.Hexa.Rendering.Checks -c Release -- --gpu vulkan
dotnet run --project benchmarks/TedToolkit.Hexa.Rendering.Benchmark -c Release -- direct3d12
dotnet run --project benchmarks/TedToolkit.Hexa.Rendering.Benchmark -c Release -- vulkan
```

CI runs the first command on a recording target. It verifies zero command
visits on unchanged frames, one changed leaf, independent panel cursors,
a missed-history snapshot, mixed direct draws and stale resource rejection. It checks malformed
geometry, identity, repeated instances, insertion, removal, reordering,
scene reuse, light capacity, light and material changes,
background, camera, resize, device ownership, stale builders and copied
scopes. It measures each of 1,024 warmed frames with 128 instances.

The optional GPU checks overwrite both input arrays immediately after
upload. They read back the center pixel for depth order, clearing, resize
and the first ImGui frame. Scatter tests compare every pixel with a new
full upload, including selection, two map groups, mixed direct and compact
copies, pose changes and reassigning an instance to another group.
Further pixel checks change a red directional
source to a green point source, change roughness and finally remove every
light. They test orbit, zoom and switching supersampling.
They verify 1,024 warmed frames with a moving camera and a metal surface
through the real backend. They require one initial upload and 0 B
of rendering-thread managed allocations per warmed frame. The readbacks
are outside the allocation window. On macOS pass `--gpu metal` on a
supported device. The second GPU scenario checks instance batching, one
changed record, release versus orbit, hidden selection, texture sampling,
cube face and roughness level, invalid KTX data and another 1,024 moving
frames with selection, visibility and IBL. So far only Windows x64 D3D12 and Vulkan have been tested.

## Offscreen cost

Windows x64, .NET 11.0.1 Release, 800 × 480, one sample per pixel.
Each column is the median batch mean from the final local run. The
[benchmark](../../benchmarks/TedToolkit.Hexa.Rendering.Benchmark/Program.cs)
uploads two 1,024-triangle rings once. The plain mesh is 61,440 bytes and
the UV version is 77,824 bytes. Each retains 49,152 bytes of CPU picking
arrays. Each workload uses one of the meshes at one or 18 transforms,
warms for at least a second, then measures nine batches. The fixed-count
suite disables culling to isolate submission costs. The [assembly run](culling.md)
then compares culling on and off.

| Mean per frame, 18 occurrences | D3D12 | Vulkan | Encodes | Ranges | Instance bytes |
| --- | ---: | ---: | ---: | ---: | ---: |
| Simple shading, static | 0.825 µs | 0.943 µs | 0 | 0 | 0 |
| PBR scene, static | 0.086 µs | 0.190 µs | 0 | 0 | 0 |
| Simple shading, orbit | 633.330 µs | 644.784 µs | 0 | 0 | 0 |
| Toggle the last occurrence | 609.623 µs | 512.641 µs | 0.5 | 0.5 | 64 |
| PBR, orbit | 789.541 µs | 724.997 µs | 0 | 0 | 0 |
| Change roughness on all parts | 892.202 µs | 696.723 µs | 18 | 1 | 2304 |
| Sweep a hover ray | 0.880 µs | 0.980 µs | 0 | 0 | 0 |
| Change selection, composite only | 107.945 µs | 77.952 µs | 0 | 0 | 0 |
| Move one joint | 732.670 µs | 657.352 µs | 1 | 1 | 128 |
| UV maps and baked IBL, orbit | 816.535 µs | 682.977 µs | 0 | 0 | 0 |
| Edit first and last materials | 774.405 µs | 660.062 µs | 2 | 2 | 256 |

The toggle case removes the last part and restores it on alternate frames.
Each sparse frame issues two 128-byte range copies in one copy pass.
The 1,024-part GPU check repeats the same edits across a wider gap.

Each geometry pass uses one indexed draw and a composite. A changed
selection alone submits 48 uniform bytes and a fullscreen triangle.
An orbit frame submits 2,192 uniform bytes including the light block.
All these paths reused the initial mesh buffers. The cost of the extra
color target and composite is included. Timings on a shared desktop
vary considerably with background work.

The PBR scene uses a metallic surface, a directional key, a point light
and the procedural studio. The static scene uses `view.Draw(scene)`.
The physical orbit case declares each occurrence directly. The material
case alternates roughness between 0.30 and 0.65 without moving the camera.
The textured case uses a directional key, the baked studio and all three material maps.

Static and hover batches time 8,192 CPU declarations of the entire frame and assert
zero scene passes. Dynamic batches render 128 frames, wait for GPU idle
once at the end and amortize that wait across the batch. This measures
offscreen throughput. It excludes window presentation, ImGui compositing,
model generation and the initial upload. Scheduling and device load affect
these numbers. Both drivers recorded zero repeat mesh uploads and zero managed
bytes in every timed batch. This budget excludes native and GPU memory.

## CPU submission

Run `dotnet run --project benchmarks/TedToolkit.Hexa.Rendering.Benchmark -c Release -- --cpu`.
A recording target isolates declaration and change detection from graphics
drivers. Culling is off to preserve identical object counts. Every workload uses the same paint and triangle mesh. The span
contains prebuilt commands. The Fluent case reconstructs the command
from the same inputs each frame. Tracked nodes retain their local pose.
Motion changes a single joint. The ray hits its child. Each case warms for
at least 300 ms and reports the median of nine batch means. No measured
batch allocated managed memory on the rendering thread.

| CPU time per frame | 18 parts | 1,024 parts | 10,000 parts |
| --- | ---: | ---: | ---: |
| Prebuilt span | 0.106 µs | 4.646 µs | 44.756 µs |
| Fluent inside timing loop | 0.438 µs | 23.789 µs | 239.302 µs |
| Fluent in draw function | 0.092 µs | 4.695 µs | 52.458 µs |
| Draw function with borrowed matrix | 0.101 µs | 4.677 µs | 43.227 µs |
| Tracked scene | 0.031 µs | 0.032 µs | 0.031 µs |
| Tracked with an outline | 0.043 µs | 0.041 µs | 0.038 µs |
| Tracked with one ray query | 0.087 µs | 0.138 µs | 0.166 µs |
| Move a joint | 0.069 µs | 0.068 µs | 0.070 µs |
| Move a joint and pick | 0.158 µs | 0.252 µs | 0.287 µs |

On Windows x64 .NET 11 Release the ordinary builder occupies 56 bytes,
down from 120. A node handle is 16 bytes and a draw 120 bytes. The
matrix-carrying builder still takes 120 bytes when explicitly requested.
`view.Mesh(mesh).Material(paint).Draw(matrix)` borrows a matrix directly.
`view.Mesh(mesh).Transform(matrix).Material(paint).Draw()` snapshots it.

The two Fluent rows use identical declarations. One loop sits in the large
timing method. The other lives in a separate non-inlined drawing function,
giving the JIT a smaller method to optimize. Keep both cases when comparing
versions. The measured difference includes generated code and stack copies.
Treat these local timings as examples. Command counts provide a deterministic
check independent of processor speed.

The static tracked paths revisit zero commands. Moving a joint with one
child visits one command. The 1,024-object static and moving cases in the
version before incremental replay measured 7.507 and 10.777 µs respectively on this machine.
The new panel cache avoids scanning the scene in both cases. A group whose
members changed can require a fresh selection interval. The recording
target does not encode GPU instances or rasterize pixels.
