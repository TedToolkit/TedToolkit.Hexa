# TedToolkit.Hexa.UI.Styles

Optional semantic colors for TedToolkit.Hexa.UI on .NET 9. This package brings
in the core UI package transitively. Use the core alone for native defaults.

```csharp
using TedToolkit.Hexa.UI;
using TedToolkit.Hexa.UI.Styles;

var ui = new Ui();
var actions = ui.Row();
actions.Muted("Local draft");
actions.Spacer();
var clear = actions.Button("Clear").Danger();
var cancel = actions.Button("Cancel").Ghost();
var save = actions.Button("Save").Primary();
actions.Draw();
if (save.Clicked)
    Save();
```

The extensions read the current ImGui palette at declaration. Each override
lasts for one item. Hover and press feedback remain native. Pass a host
warning color to `Danger(color)` to replace the default plot hover color.
No theme file, font or window backend is installed.

[API and examples](https://github.com/TedToolkit/TedToolkit.Hexa/blob/development/docs/ui/fluent.md) ·
[Source](https://github.com/TedToolkit/TedToolkit.Hexa) · MIT
