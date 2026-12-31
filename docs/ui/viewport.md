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
Surface shading uses a directional light and opaque RGB tint.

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
background, camera, resize, device ownership, stale builders and copied
scopes. It measures each of 1,024 warmed frames with 128 instances.

The optional GPU checks overwrite both input arrays immediately after
upload. They read back the center pixel for depth order, clearing, resize
and the first ImGui frame. They test orbit, zoom and switching supersampling.
They verify 1,024 warmed frames with a moving
camera through the real backend. They require one initial upload and 0 B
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
| Static, one occurrence | 0.064 µs | 0.078 µs |
| Static, 18 occurrences | 0.177 µs | 0.248 µs |
| Orbit, one occurrence | 117.475 µs | 98.430 µs |
| Orbit, 18 occurrences | 444.043 µs | 340.833 µs |
| Toggle the last occurrence | 414.571 µs | 359.241 µs |

Static batches time 8,192 CPU declarations of the entire frame and assert
zero scene passes. Dynamic batches render 128 frames, wait for GPU idle
once at the end and amortize that wait across the batch. This measures
offscreen throughput. It excludes window presentation, ImGui compositing,
model generation and the initial upload. Scheduling and device load affect
these numbers. Both drivers recorded zero repeat uploads and zero managed
bytes in every timed batch. This budget excludes native and GPU memory.
