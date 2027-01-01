# TedToolkit.Hexa.UI.Themes

Optional Jade and Indigo presets for ImGui. Depends on UI.Styles, which brings
in UI. Use the current context and apply once at startup or between frames.

```csharp
using TedToolkit.Hexa.UI.Themes;

Theme.Jade.Light().Apply();
// Or choose a custom dark preset.
Theme.Indigo.Dark().Accent(0x8275FF).Density(Density.Compact).Apply();
```

Call `content.AsCard()` in a layout component for a padded, rounded surface.
The host owns font files, DPI and repaint scheduling. Importing this package
does not modify an ImGui context. See the [guide](https://github.com/TedToolkit/TedToolkit.Hexa/blob/development/docs/ui/themes.md).
