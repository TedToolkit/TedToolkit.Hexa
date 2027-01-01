# TedToolkit.Hexa.Rendering

Indexed mesh contracts, camera and allocation-free draw submission.

Use a persistent mesh per geometry version. Submit instances through a scoped frame. Positions and normals use local float coordinates. The package has no native or geometry kernel dependencies.

A `Scene` tracks editable occurrences and lights. Assign `Material.Metal`,
`Material.Paint` or a custom metallic-roughness pair. The scene shares
repeated materials automatically and isolates per-part edits.

```csharp
var left = scene.Add(mesh).Material(steel);
var right = scene.Add(mesh).Position(2, 0, 0).Material(steel);
left.Material = paint; // The right part keeps steel.
```

A frame accepts individual meshes, spans and scenes. A panel supports
64 lights including its optional preset key.

[Architecture and examples](https://github.com/TedToolkit/TedToolkit.Hexa/blob/development/docs/ui/viewport.md)
