# TedToolkit.Hexa.UI

Fluent controls for an existing Hexa.NET.ImGui context. The package targets
.NET 9 and depends on Hexa.NET.ImGui and TedToolkit.Hexa.Raii.ImGui.
The application owns its window, event loop, fonts, styling and state.

```csharp
using TedToolkit.Hexa.UI;

static void DrawSettings(Ui ui, ref bool sync, ref bool audio)
{
    using var grid = ui.BeginGrid(2);
    if (!grid) return;
    Toggle(grid.Cell(), "Network", ref sync);
    Toggle(grid.Cell(), "Audio", ref audio);
}

static void Toggle(Ui ui, string title, ref bool enabled)
{
    ui.Text(title);
    ui.CheckBox("Enabled").Draw(ref enabled);
}
```

Call the method inside a visible ImGui window. For measured layouts use
`var edit = grid.Cell().CheckBox("Sync").Bind(ref sync);` with a deferred
`ui.GridColumns(2)` and pass the returned binding to `grid.Draw(edit)`.
See [functions and cells](https://github.com/TedToolkit/TedToolkit.Hexa/blob/development/docs/ui/functions.md).
Reusable `LayoutComponent` instances
can be added with `grid.Add(view)`. Each gets a stable identity and its
own automatically measured column. Read handles after the root submits
within the same frame. Rows and nested layouts reuse lists on the
rendering thread. First use and capacity growth can allocate. Call
`LayoutStorage.Release()` when shutting down your host. Text edits can allocate
a new string.

[API and examples](https://github.com/TedToolkit/TedToolkit.Hexa/blob/development/docs/ui/fluent.md) ·
[Grid, Wrap and Stack](https://github.com/TedToolkit/TedToolkit.Hexa/blob/development/docs/ui/composition.md) ·
[Source](https://github.com/TedToolkit/TedToolkit.Hexa) · MIT
