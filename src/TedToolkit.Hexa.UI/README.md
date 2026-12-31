# TedToolkit.Hexa.UI

Fluent controls for an existing Hexa.NET.ImGui context. The package targets
.NET 9 and depends on Hexa.NET.ImGui and TedToolkit.Hexa.Raii.ImGui.
The application owns its window, event loop, fonts, styling and state.

```csharp
using TedToolkit.Hexa.UI;

static bool DrawSettings(Ui ui, ref bool sync)
{
    using var row = ui.Row();
    row.CheckBox("Sync", ref sync);
    row.Spacer();
    return row.Button("Save").Disabled(!sync).Clicked();
}
```

Call the method inside a visible ImGui window. Results are available on
the calling line. The closing brace submits remaining controls once.
The bundled Roslyn 4.14+ generator keeps consecutive fixed-caption
`if (row.Button("...").Clicked())` actions after `row.Spacer()` in source
and Tab order. For dynamic captions declare the buttons together before
testing either. Both styles work inside one scope.
See [functions and cells](https://github.com/TedToolkit/TedToolkit.Hexa/blob/development/docs/ui/functions.md).
Reusable `LayoutComponent` instances
can be added with `grid.Add(view)`. Each gets a stable identity and its
own automatically measured column. Keep handles in the current frame. Rows and nested layouts reuse lists on the
rendering thread. First use and capacity growth can allocate. Call
`LayoutStorage.Release()` when shutting down your host. Text edits can allocate
a new string.

[API and examples](https://github.com/TedToolkit/TedToolkit.Hexa/blob/development/docs/ui/fluent.md) ·
[Grid, Wrap and Stack](https://github.com/TedToolkit/TedToolkit.Hexa/blob/development/docs/ui/composition.md) ·
[Source](https://github.com/TedToolkit/TedToolkit.Hexa) · MIT
