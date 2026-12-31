# TedToolkit.Hexa.Rendering

Indexed mesh contracts, camera and allocation-free draw submission.

Use a persistent mesh per geometry version. Submit instances through a scoped frame. Positions and normals use local float coordinates. The package has no native or geometry kernel dependencies.

A Scene stores MeshDraw and Light values in reusable lists. Use
Material.Metal, Material.Paint or a custom metallic-roughness pair.
Frame.Draw accepts individual objects, spans and scenes. A panel supports
64 lights including its optional preset key.

[Architecture and examples](https://github.com/TedToolkit/TedToolkit.Hexa/blob/development/docs/ui/viewport.md)
