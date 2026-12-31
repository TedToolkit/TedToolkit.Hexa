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

The extensions capture native colors at declaration and apply them only to
the submitted item. Primary and Danger choose contrasting text, Secondary
uses a neutral fill, and Ghost, Outline and Link have transparent idle
backgrounds. Use `ui.Heading(text)` or `layout.Heading(text)` for titles.
Pass a host warning color to `Danger(color)` to override the default. For
optional presets and cards add TedToolkit.Hexa.UI.Themes.

[API and examples](https://github.com/TedToolkit/TedToolkit.Hexa/blob/development/docs/ui/fluent.md) ·
[Source](https://github.com/TedToolkit/TedToolkit.Hexa) · MIT
