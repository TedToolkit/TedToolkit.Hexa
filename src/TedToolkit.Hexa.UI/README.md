# TedToolkit.Hexa.UI

Fluent controls for an existing Hexa.NET.ImGui context. The package targets
.NET 7, 8 and 9 and depends on Hexa.NET.ImGui and TedToolkit.Hexa.Raii.ImGui.
The optional stack-only binding overloads require .NET 9 or newer.
The application owns its window, event loop, fonts, styling and state.

```csharp
using TedToolkit.Hexa.UI;

static bool DrawSettings(ref bool open, ref bool sync)
{
    using var window = Ui.Window("Settings").Draw(ref open);
    using var child = window.Child().Draw();
    using var row = child.Row().Draw();
    row.CheckBox("Sync", ref sync);
    row.Spacer();
    return row.Button("Save").Disabled(!sync).Clicked();
}
```

Call the method inside a frame. Hidden scopes skip controls and callbacks. Results are available on
the calling line. The closing brace submits remaining controls once.
To collect a responsive group, call `row.Button(caption).OnClick(SaveAction)`
or `row.CheckBox(label).OnChange(enabled, SetEnabledAction)`. Handlers
run in registration order after the root submits. Use ordinary fields.
The optional Roslyn 5.0+ generator creates a cached `SaveAction` for
`[UiAction] void Save()` in a partial class, and `SetEnabledAction` for
`[UiAction] void SetEnabled(bool value)`. Static methods and explicit
state with a static lambda work without generated code.

`[UiAction] Task SaveAsync(CancellationToken token)` generates a reusable
`SaveAction`. Use `row.Button("Save").BusyText("Saving...").OnClick(SaveAction)`.
Both Task and ValueTask are supported. Inspect `IsRunning`, `IsCanceled` and
`Error`. A cancel button can reuse `SaveAction.CancelAction`.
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
