# Indexed mesh viewport

## Decision

Keep parametric modelling, tessellation and world coordinates in the application.
Only the producer knows the tolerance, topology, units and precision it needs.
An analytic NURBS surface, a scanned mesh and a procedural part can all
supply the same rendering data. None of the three packages depend on a
geometry kernel.

| Package | Owns | Dependencies |
| --- | --- | --- |
| TedToolkit.Hexa.Rendering | Vertex format, mesh lifetime contract, orbit camera, draw descriptions and change detection | System.Numerics |
| TedToolkit.Hexa.Rendering.SDL3 | Device, upload, depth, graphics pipeline and shared texture | Rendering, Hexa.NET.SDL3 |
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

Declare instances in draw order each frame. The same mesh may occur twice
with different transforms. Objects have no user-facing IDs.

```csharp
using var window = Ui.Window("Part").FillViewport().Draw();
using var view = window.Viewport(_viewport).Draw();
view.Mesh(_body).Color(aluminum).Draw();
view.Mesh(_body).Transform(offset).Color(accent).Draw();
```

- Each vertex is two float3 attributes, local position and normal. Use
  separate vertices for different corner normals at a sharp edge. Rebase
  large double coordinates before conversion. Use 32-bit triangle indices.
- CreateMesh validates the spans, copies them to staging memory and submits
  one upload. The caller can immediately reuse or discard its arrays.
  A mesh owns immutable buffers on one device. Replace it when geometry
  changes and dispose the retired mesh outside the active drawing scope.
- Mesh identity comes from the persistent resource reference. Draw only
  records that reference, a world matrix and a tint. It cannot re-upload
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
checks instead.

The flange, sleeve, bolt and washer use four uploads. Eight placements of
each fastener produce 18 indexed draws in a changed frame. Each occurrence
has a separate transform and uniform block. GPU instancing could reduce
the draw count in a future backend. An unchanged panel has zero scene
draws and still participates in the ImGui frame. The existing event loop
sleeps when idle. Use `RequestFrame()` to wake it when a worker has queued
a new model for the render thread.

Drag to orbit and scroll to zoom. The right-handed camera has Y up and
looks at its target from positive Z at zero rotation. A shorter-axis field
of view preserves framing as a window becomes narrow. Set
`panel.Camera.Orthographic` for parallel projection. Use `.Size(width, height)`
for a smaller panel or `.Supersample()` for twice the physical size on
both axes. The latter quadruples the pixel count. The gallery enables it
initially and exposes an AA checkbox. Base rendering uses one sample.
Switch PBR off for the original fixed directional shading. With PBR on,
the roughness slider affects the gold sleeve and washers. Fill controls
a cool point light. Neither slider rebuilds the mesh buffers.

## Scene data

Keep a scene across frames when a model editor or simulation needs to
change individual occurrences. Both the scene and direct API feed the same
ordered stream. A scene owns lists of values and borrows its meshes.
Use `view.Draw(scene)` to submit a group, `view.Draw(span)` for a slice
of contiguous mesh draws, or mix them with individual Fluent declarations.

```csharp
var scene = new Scene();
scene.Objects.Add(new MeshDraw(part, Matrix4x4.Identity, coating));
scene.Lights.Add(Light.Directional(new Vector3(-1, 2, 1), Vector3.One, 2));
scene.Lights.Add(Light.Point(new Vector3(2, 2, 1), new Vector3(1, 0.7f, 0.4f), 6, 8));

// In the frame loop
using var view = window.Viewport(_panel).Lighting(Lighting.Custom).Draw();
view.Draw(scene);
```

Objects are contiguous values containing one mesh reference, a transform
and surface factors. Replace a value to edit it, for example
`scene.Objects[i] = scene.Objects[i] with { Transform = pose };`.
Lights are shared by the whole panel regardless of declaration order.
Custom starts with environment fill only. Studio and Soft add a default
directional light. Additional lights can be submitted with `view.Light(light)`.
The forward shader uses two float4 values per light and supports up to
64 lights per pass including any preset key. Exceeding the budget throws
before the extra light is recorded. The light list has no impact on mesh
upload count. Point lights use inverse square falloff with a smooth range
cutoff. Directional lights point from the surface toward the source.

## Materials and lighting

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
It does not implement HDR environment maps, texture maps, shadows,
transmission or a complete glTF renderer. Keep the original
`.Color()` path for simple shaded inspection with its fixed light.
Physical materials take values in [0, 1]. Perceptual roughness has a
shader floor of 0.09 to keep the highlight finite. Set
`Lighting.Custom with { Environment = 0, Exposure = 1 }` for direct
lighting only. Exposure is a linear multiplier. All surfaces are opaque.

The same [lighting functions](../../src/TedToolkit.Hexa.Rendering.SDL3/Shaders/Lighting.hlsli)
are compiled with HLSL and embedded into Metal source. The CPU sends the
active light count, environment, exposure and packed emitters as a fragment
uniform block once per changed pass. Per-occurrence constants are separate
from the immutable vertex and index streams. These small uniform updates
are expected even when `UploadCount` stays unchanged.

## Device and shaders

The binding is `Hexa.NET.SDL3` 1.2.17. The UI adapter uses the repository's
existing `Hexa.NET.ImGui.Backends.SDL3` 1.0.18. The
[GPU renderer](https://wiki.libsdl.org/SDL3/SDL_CreateGPURenderer)
and [texture properties](https://wiki.libsdl.org/SDL3/SDL_GetTextureProperties)
let SDLRenderer3 use an SDL texture directly. There is no CPU copy between
the scene pass and the UI. The preview needs an SDL 3.4 GPU driver and
support for RGBA8 color and D32 depth. Initialization fails with an SDL
error if the requested device or pipeline is unavailable.

The package embeds DXIL for D3D12, SPIR-V for Vulkan and Metal source for
Metal. Rebuild both binaries from [Surface.hlsl](../../src/TedToolkit.Hexa.Rendering.SDL3/Shaders/Surface.hlsl)
with a SPIR-V enabled [DXC](https://github.com/microsoft/DirectXShaderCompiler/releases/tag/v1.8.2505.1)
by running `./build/compile-shaders.ps1 -Dxc <absolute-path-to-dxc>`.
Keep the Metal source and the vertex uniform layout in sync. Only the
offline shader build requires DXC.

## Checks

```powershell
dotnet run --project tests/TedToolkit.Hexa.Rendering.Checks -c Release
dotnet run --project tests/TedToolkit.Hexa.Rendering.Checks -c Release -- --gpu direct3d12
dotnet run --project tests/TedToolkit.Hexa.Rendering.Checks -c Release -- --gpu vulkan
dotnet run --project benchmarks/TedToolkit.Hexa.Rendering.Benchmark -c Release -- direct3d12
dotnet run --project benchmarks/TedToolkit.Hexa.Rendering.Benchmark -c Release -- vulkan
```

CI runs the first command on a recording target. It checks malformed
geometry, identity, repeated instances, insertion, removal, reordering,
scene reuse, light capacity, light and material changes,
background, camera, resize, device ownership, stale builders and copied
scopes. It measures each of 1,024 warmed frames with 128 instances.

The optional GPU checks overwrite both input arrays immediately after
upload. They read back the center pixel for depth order, clearing, resize
and the first ImGui frame. Further pixel checks change a red directional
source to a green point source, change roughness and finally remove every
light. They test orbit, zoom and switching supersampling.
They verify 1,024 warmed frames with a moving camera and a metal surface
through the real backend. They require one initial upload and 0 B
of rendering-thread managed allocations per warmed frame. The readbacks
are outside the allocation window. On macOS pass `--gpu metal` on a
supported device. So far only Windows x64 D3D12 and Vulkan have been tested.

## Offscreen cost

Windows x64, .NET 11.0.1 Release, 800 × 480, one sample per pixel.
Each column is the median batch mean from the final local run. The
[benchmark](../../benchmarks/TedToolkit.Hexa.Rendering.Benchmark/Program.cs)
uploads a 1,024-triangle ring once (61,440 bytes), then reuses that
same mesh at one or 18 transforms. Visibility alternates 17 and 18.
Each workload warms for at least a second, then measures nine batches.

| Mean per frame | D3D12 | Vulkan |
| --- | ---: | ---: |
| Simple shading, static, one occurrence | 0.076 µs | 0.066 µs |
| PBR scene, static, one occurrence | 0.080 µs | 0.061 µs |
| Simple shading, static, 18 occurrences | 0.221 µs | 0.208 µs |
| PBR scene, static, 18 occurrences | 0.272 µs | 0.186 µs |
| Simple shading, orbit, one occurrence | 108.306 µs | 53.997 µs |
| PBR, orbit, one occurrence | 130.068 µs | 67.248 µs |
| Simple shading, orbit, 18 occurrences | 438.392 µs | 342.207 µs |
| PBR, orbit, 18 occurrences | 601.965 µs | 553.739 µs |
| Simple shading, toggle the last occurrence | 373.171 µs | 311.736 µs |
| PBR, change roughness, 18 occurrences | 593.401 µs | 546.115 µs |

The PBR scene uses a metallic surface, a directional key, a point light
and the procedural studio. The static scene uses `view.Draw(scene)`.
The physical orbit case declares each occurrence directly. The material
case alternates roughness between 0.30 and 0.65 without moving the camera.
The final run was taken after the separate package-consumer build ended.

Static batches time 8,192 CPU declarations of the entire frame and assert
zero scene passes. Dynamic batches render 128 frames, wait for GPU idle
once at the end and amortize that wait across the batch. This measures
offscreen throughput. It excludes window presentation, ImGui compositing,
model generation and the initial upload. Scheduling and device load affect
these numbers. Both drivers recorded zero repeat uploads and zero managed
bytes in every timed batch. This budget excludes native and GPU memory.
