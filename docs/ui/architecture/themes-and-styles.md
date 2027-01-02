# 6. Themes and styles

[Architecture](README.md) · [Issue plan](issue-plan.md) · #84–#95

## Packages and roles

Core UI supplies the public theme context, style lookup and inheritance.
UI.Styles adds shared helpers and control variants. UI.Themes builds on
Styles for Jade, Indigo, cards and configuration. A core-only consumer
inherits native defaults. Importing a package never mutates a context.
The host owns fonts, native resources, DPI inputs and redraw scheduling.

- Give surfaces, foreground, muted text, disabled content, accent and
  on-accent, status and interaction colors independent meanings. Today
  [Danger reads PlotLinesHovered](../../../src/TedToolkit.Hexa.UI.Styles/SemanticColors.cs).
  Changing plot hover must leave destructive buttons intact on the new path.
- Resolve named spacing, density, padding, radii, border widths and default
  heights in logical units. Explicit dimensions participate in [layout
  constraints](sizing-and-layout.md). Count card insets once.
- Resolve display, title, heading, subtitle, body, caption and code roles
  through host faces with defined fallbacks. Use identical metrics for text
  measurement, wrapping and drawing. Recheck mixed Latin and Chinese text.

## Scope and precedence

```csharp
using var grid = ui.Grid(2);
Settings(grid.Cell(key: 1).WithTheme(lightTheme), left);
Settings(grid.Cell(key: 2).WithTheme(darkTheme), right);
```

A borrowed themed context carries a stable effective theme through root
completion. The two cells have separate input identities. Their typed
drafts are supplied independently. Applying a theme overlay alone creates
neither a new state owner nor a layout node.

Resolve native defaults, application theme, inherited local overrides,
selected widget style and explicit per-widget properties in that order.
A full theme replacement supplies its own defaults. Sparse overrides retain
unspecified fields and distinguish an explicit zero from an absent value.
The last explicit value on the same dimension wins. A conditional helper
with a false condition changes nothing.

Keep semantic tone independent of presentation. `Danger().Outline()` and
`Outline().Danger()` describe the same destructive outline. Primary and
secondary shortcuts have documented defaults. Resolve hover, pressed,
disabled and focus appearance without changing activation.

## External styles and lifetime

An external package declares a typed `StyleKey<SwitchStyle>` with a default
derived from the effective theme. The same token can be used to override
the style at host setup and retrieve it from either context. This is a
typed definition of a visual role. It cannot retrieve application state.
Avoid string registration, reflection discovery and per-frame allocations.

Apply context defaults at initialization or between frames. Scope native
overrides to the actual submission and restore them on every exit. A
temporary native style push that ends before deferred measurement cannot
carry a local theme by itself. Cache by effective version. A color-only
change can reuse geometry when metrics remain identical. Invalidate
affected measurements for font, density, padding and scale changes.

Keep [existing preset and JSON workflows](../themes.md) through migration.
Validate the complete replacement before touching live state. Compare two
themes, native defaults, third-party controls and failure recovery in the
Gallery. Measure cold resolution, switching and unchanged draws separately.
