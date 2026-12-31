# TedToolkit.Hexa.UI

Fluent controls for an existing Hexa.NET.ImGui context. The package targets
.NET 9 and depends on Hexa.NET.ImGui and TedToolkit.Hexa.Raii.ImGui.
The application owns its window, event loop, fonts, styling and state.

```csharp
using TedToolkit.Hexa.UI;

private readonly UiState<bool> _sync = new(true);
private readonly UiState<string> _device = new("");

private void DrawSettings(Ui ui)
{
    var grid = ui.GridColumns(2);
    grid.CheckBox("Sync", _sync);
    grid.TextInput("Device").Placeholder("Default").Draw(_device);
    grid.Draw();
}
```

Define the fields on an existing window and call the method in a visible
ImGui window. For immediate input, `ui.CheckBox("Sync").Draw(ref enabled)`
can edit an existing bool directly. Reusable `LayoutComponent` instances
can be added with `grid.Add(view)`. Each gets a stable identity and its
own automatically measured column. Read handles after the root submits
within the same frame. Rows and nested layouts reuse lists on the
rendering thread. First use and capacity growth can allocate. Call
`LayoutStorage.Release()` when shutting down your host. Text edits can allocate
a new string.

[API and examples](https://github.com/TedToolkit/TedToolkit.Hexa/blob/development/docs/ui/fluent.md) ·
[Grid, Wrap and Stack](https://github.com/TedToolkit/TedToolkit.Hexa/blob/development/docs/ui/composition.md) ·
[Source](https://github.com/TedToolkit/TedToolkit.Hexa) · MIT
