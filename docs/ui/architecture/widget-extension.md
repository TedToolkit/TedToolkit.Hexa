# 4. Third-party widgets

[Architecture](README.md) · [Issue plan](issue-plan.md) · #64–#73

## Choose the smallest extension

| Need | Public mechanism |
| --- | --- |
| Group existing controls | A function or an extension taking `Ui` |
| Reuse a configuration | A typed builder extension preserving the receiver |
| Measure and paint a new leaf | A widget description and the public contexts |
| Embed an existing native control | Scoped native access within assigned content bounds |

An external assembly must be able to ship without private reflection,
friend access, a per-widget change to `ItemKind` or a mandatory generator.
Keep [existing components](../composition.md#component-ownership) usable
during migration. A persistent component can still compose ordinary controls.

## Candidate protocol

- `IWidgetMetrics` reports intrinsic widths and height given a resolved
  width. `MeasureContext` exposes constraints, theme, scale, fonts and text
  measurement. Repeated calls have no input or application effects.
- `IWidget` paints a display leaf. `IEditor<T>` receives the current value
  and returns a typed edit. `IWidget<TEvent>` can emit zero or more typed
  payloads into a scoped writer. Each variant shares the metrics contract.
- `WidgetContext` exposes mount ID, outer and content bounds, effective
  clip, enabled state, theme, canvas and interaction. Borrow it only
  during submission. Use the same effective metrics during both phases.
- A builder describes the widget before `Draw`. A per-mount record owns
  geometry, responses and queued payloads. A description may be reused in
  two places. The application owns durable state and disposable resources.

```csharp
ui.Switch("Network").Disabled(locked).OnChange(setNetwork).Draw(enabled);
ui.Rating("Quality").Stars(5).Width(160).OnChange(setRating).Draw(rating);
ui.Chart(series).Height(180).Draw();
ui.RichText(document).OnLink(openLink).Draw();
```

These extension methods live in the consumer package. Generic builders
provide common options, typed edits, callbacks and optional result handles.
Preserve the concrete type across shared and specialized configuration.
Source generation can reduce boilerplate after the handwritten path works.

## Interaction and drawing

Use a framework interaction primitive for keyboard and pointer activation,
focus, hover, capture, disablement and release rules. A rating supplies
stable local integer IDs for its stars. A transparent chart overlay should
leave underlying input available. Use a single input owner per region.
A native leaf that handles its own activation must avoid duplicate handling
by the outer widget. Restore native ID, cursor, clip, font and style scopes
even on failure.

The event writer records mount-local data for [root dispatch](execution-model.md).
The current [RichTextBlock](../../../src/TedToolkit.Hexa.UI.RichText/RichText.cs)
exposes the latest `ClickedRun` on an instance. Two differently sized mounts
need independent results. [Viewport](../../../src/TedToolkit.Hexa.UI.Viewport/Viewport.cs)
should receive final content bounds before resolving framebuffer dimensions.

## Validation target

Use a separate consumer project for a switch, rating, chart and rich-text
view. Verify repeated mounts, disabled ancestors, clipped pointer targets,
keyboard activation, reordering and event order. Compare typed reusable
storage against built-in paths for boxing, first use, growth and warmed
draws. Clear retained references when frame storage is reused. No storage
strategy is fixed by this public contract.
