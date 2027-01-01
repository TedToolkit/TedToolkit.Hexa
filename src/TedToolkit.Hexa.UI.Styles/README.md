# TedToolkit.Hexa.UI.Styles

Optional semantic colors for TedToolkit.Hexa.UI on .NET 7 and newer. This package brings
in the core UI package transitively. Use the core alone for native defaults.

```csharp
using TedToolkit.Hexa.UI;
using TedToolkit.Hexa.UI.Styles;

var ui = Ui.Current;
using (var actions = ui.Row())
{
    if (actions.Button("Clear").Danger().Clicked())
        Clear();
    actions.Spacer();
    if (actions.Button("Save").Primary().Clicked())
        Save();
}
```

The extensions capture native colors at declaration and apply them only to
the submitted item. Primary and Danger choose contrasting text, Secondary
uses a neutral fill, and Ghost, Outline and Link have transparent idle
backgrounds. Use `ui.Heading(text)` or `layout.Heading(text)` for titles.
Use `Primary(styled)` or `Ghost(styled)` to apply a style conditionally.
A false condition preserves the previous configuration. Keep the return
value on both window and layout buttons. Use `Danger(color: warningColor)`
to override the default. For
optional presets and cards add TedToolkit.Hexa.UI.Themes.

[API and examples](https://github.com/TedToolkit/TedToolkit.Hexa/blob/development/docs/ui/fluent.md) ·
[Source](https://github.com/TedToolkit/TedToolkit.Hexa) · MIT
