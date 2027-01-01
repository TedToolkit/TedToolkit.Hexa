# TedToolkit.Hexa.UI.Viewport

Optional interactive 3D viewports in SDL3 ImGui windows.

Derive from GpuWindow, create a Viewport and a mesh in Ready and submit them inside Draw. Drag to orbit and scroll to zoom. Use a separate viewport per panel.

Use the same `Viewport(panel)` extension on an active window, child or `Ui` parameter.
A function taking `Ui` can be called with either native owner.
Use `ui.Viewport(panel).Lighting(Lighting.Custom).Draw()` to configure
the lighting explicitly. Submit Light.Directional or Light.Point values
and use Material.Paint or Material.Metal for affected surfaces.

[Architecture and examples](https://github.com/TedToolkit/TedToolkit.Hexa/blob/development/docs/ui/viewport.md)
