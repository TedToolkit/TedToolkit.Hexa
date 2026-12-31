# Composing views with Grid, Wrap and Stack

## Layout contract

The [CPUI container API](https://github.com/DEEIX-AI/cpui/blob/18308d381af0814898cd6e10f7ba81a16f57d48e/crates/cpui/src/ui/container.rs#L1425-L1497)
offers fixed and responsive grids, flow and stack. Its
[line breaker](https://github.com/DEEIX-AI/cpui/blob/18308d381af0814898cd6e10f7ba81a16f57d48e/crates/cpui/src/layout.rs#L985-L1059)
resolves widths before positioning children. Its
[pointer selection](https://github.com/DEEIX-AI/cpui/blob/18308d381af0814898cd6e10f7ba81a16f57d48e/crates/cpui/src/context/pointer.rs#L776-L784)
prefers later hits on the same layer.

Hexa confines that work to one stack-local layout. Declare items, call
`Draw` once and read button responses afterwards. The layout borrows stable
objects, owns no delegates and retains no tree across frames. Use one local
per layout, never copy it and keep borrowed handles inside its lifetime.
For long lists, virtualize rows first and lay out each visible row separately.

## Grid

```csharp
var grid = new Ui().Grid(minWidth: ImGui.GetFontSize() * 12);
grid.Add(1, _network, span: 2);
grid.Add(2, _display);
grid.Add(3, _sound);
grid.Draw();
```

`GridColumns(3)` fixes the column count. `GridColumns([1, 2, 1])` uses
positive relative widths. Spans wrap as a unit and clamp to the current
column count. A row advances by its tallest item. Responsive grids recalculate
from the current content width on every submission.

## Wrap

```csharp
var tags = new Ui().Wrap();
var design = tags.Button("Design").Ghost();
var test = tags.Button("Test");
var ship = tags.Button("Release").Primary();
tags.Draw();
if (ship.Clicked) Release();
```

Wrap is the equivalent of CPUI flow. Keep preferred widths, break before
the first item that does not fit, and constrain a single oversized item to
the available width. Use `Row` for a weighted spacer or a flexible editor.

## Stack

```csharp
var stack = new Ui().Stack();
stack.Add(1, _avatar);
stack.Text("3", anchor: Anchor.TopRight);
stack.Draw();
```

The largest width and height set the stack footprint. Align each item
independently. Later items paint above earlier ones. Text is pointer-transparent.
A higher interactive rectangle under the pointer blocks lower native controls.
Use a popup for a floating surface outside the parent layout.

## Ownership

A persistent `Component` implements a pure `Measure(float availableWidth)` and
a single `Draw(Vector2 size)`. Allocate components when constructing the page.
Measure may query font metrics. It must not edit state, submit controls or
run commands. Draw receives its assigned size and an ID scope, item width
and clip rectangle. Use the supplied width for nested layouts. A component
draws into the current window and the window's own content region is unchanged.
Use stable keys for repeated children and keep labels unique for sibling
buttons. Raw ImGui and RAII remain available in Draw.
