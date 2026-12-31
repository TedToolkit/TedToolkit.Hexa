# Themes and component surfaces

UI owns layout, native interaction and a neutral hook for painting an
optional surface inside a measured rectangle. Styles maps semantic roles to
the active ImGui palette. Themes depends on Styles and supplies Jade and
Indigo presets plus a card surface. Hosts choose fonts, glyph coverage and
DPI. No preset is installed by importing a namespace or composing a view.

## Gallery fonts

The default gallery keeps ImGui's default font. The `--styled` example
requests Segoe UI at 17 from [GalleryTheme.json](../../samples/TedToolkit.Hexa.UI.Gallery/GalleryTheme.json).
The [Jade and Indigo sample window](../../samples/TedToolkit.Hexa.UI.Gallery/Program.cs)
looks for Microsoft YaHei (`msyh.ttc`) and its bold face (`msyhbd.ttc`) in the
system fonts folder. The default base size is 16 before DPI scaling. Without
the regular face the sample uses English. The icons in Preferences are drawn
with ImGui primitives. No font files are shipped with the UI packages.

## Applying a theme

Apply a preset to the current ImGui context at initialization or between
frames. A theme change replaces the base palette and sets absolute metrics.
The caller owns when to redraw. Creating components, changing presets and
reading configuration are outside the stable submission allocation budget.

Cards derive padding and corner sizes from the active style. Layout subtracts
the inset before arranging the children and adds it back to the reported
size. The surface paints once, behind its contents. It cannot replay native
widgets or receive clicks. Nested layout and hit testing use the same inset.

## Presets

Install `TedToolkit.Hexa.UI.Themes`. The package brings in Styles and UI.
Choose a preset in the host configuration after creating the ImGui context.

```csharp
using TedToolkit.Hexa.UI.Themes;

Theme.Jade.Apply(); // light by default
// Or use Theme.Indigo.Apply() for the dark preset.
```

Both support `Light()` and `Dark()`. Customize an immutable preset without
changing its defaults.

```csharp
var preset = Theme.Indigo.Dark()
    .Accent(0x8275FF)
    .Density(Density.Compact)
    .Rounding(Rounding.Medium)
    .FontSize(16);

preset.Apply();
```

`Apply()` replaces ImGui's base colors and the preset's own metrics. It
does not install fonts. For the SDL3 adapter, call it in `Configure()`
before the host scales the style. For later changes between frames, pass
the current display scale to `Apply(scale)` and let the host keep its DPI
font scale. Avoid applying another global scale to already scaled values.

## Function-based cards

Keep the state on your existing window. No page class or component key
is required for static cards.

```csharp
using TedToolkit.Hexa.UI;
using TedToolkit.Hexa.UI.Styles;
using TedToolkit.Hexa.UI.Themes;

private bool _network = true;
private bool _sound;

private void DrawSettings(Ui ui)
{
    ui.Heading("Workspace preferences");
    using var grid = ui.Grid().Columns(2).Draw();
    using (var network = grid.Card().Draw())
    {
        network.Text("Network");
        network.CheckBox("Show latency", ref _network);
    }
    using (var sound = grid.Card().Draw())
    {
        sound.Text("Sound");
        sound.CheckBox("Play alerts", ref _sound);
    }
}
```

Use `content.AsCard()` to decorate an existing container, including the
column passed to a [layout component](composition.md#component-ownership).
A card has no independent input behavior. Its controls retain their own
native focus, hover and activation. An inline result fixes the card bounds.
Place that read last or inspect handles after closing the layout.

## Configuration

`Theme.Load("theme.json").Apply()` reads the file once. Preset is required.
Mode, RGB accent, density, rounding and font size are optional.

```json
{
  "preset": "Indigo",
  "mode": "Dark",
  "accent": "#8275FF",
  "density": "Comfortable",
  "rounding": "Large",
  "fontSize": 16
}
```

The [gallery example](../../samples/TedToolkit.Hexa.UI.Gallery/Views/Preferences.cs)
uses host-provided fonts and three sample vector badges. The same form runs
with either preset. Run from the repository root after RAII generation.

```powershell
dotnet run --project samples/TedToolkit.Hexa.UI.Gallery -c Release -- --jade
dotnet run --project samples/TedToolkit.Hexa.UI.Gallery -c Release -- --indigo --narrow
```
