# TedToolkit.Hexa.Rendering.SDL3

Depth-tested indexed triangles and shared SDL GPU textures.

Create a GpuDevice after SDL video initialization. Call CreateMesh once per geometry version. Dispose targets and meshes before disposing the device. Requires SDL 3.4 and a supported GPU driver.

Simple shading and metallic-roughness shading use embedded shaders. A
shared fragment block holds the scene lights. Large scattered material and pose
updates use a compact edit buffer and an embedded compute shader.
The backend uses no
runtime shader compiler package or geometry kernel.

[Architecture and examples](https://github.com/TedToolkit/TedToolkit.Hexa/blob/development/docs/ui/viewport.md)
