# TedToolkit.Hexa.Rendering.SDL3

Depth-tested indexed triangles and shared SDL GPU textures.

Create a GpuDevice after SDL video initialization. Call CreateMesh once per geometry version. Dispose targets and meshes before disposing the device. Requires SDL 3.4 and a supported GPU driver.

[Architecture and examples](https://github.com/TedToolkit/TedToolkit.Hexa/blob/development/docs/ui/viewport.md)
