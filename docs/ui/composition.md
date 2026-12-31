# Composing views with Grid, Wrap and Stack

## Layout contract

The [CPUI container API](https://github.com/DEEIX-AI/cpui/blob/18308d381af0814898cd6e10f7ba81a16f57d48e/crates/cpui/src/ui/container.rs#L1425-L1497)
offers fixed and responsive grids, flow and stack. Its
[line breaker](https://github.com/DEEIX-AI/cpui/blob/18308d381af0814898cd6e10f7ba81a16f57d48e/crates/cpui/src/layout.rs#L985-L1059)
resolves widths before positioning children. Its
[pointer selection](https://github.com/DEEIX-AI/cpui/blob/18308d381af0814898cd6e10f7ba81a16f57d48e/crates/cpui/src/context/pointer.rs#L776-L784)
prefers later hits on the same layer.

CPUI [clears and reuses its node vectors](https://github.com/DEEIX-AI/cpui/blob/18308d381af0814898cd6e10f7ba81a16f57d48e/crates/cpui/src/layout.rs#L285-L334)
and [computes widths before text flow and heights](https://github.com/DEEIX-AI/cpui/blob/18308d381af0814898cd6e10f7ba81a16f57d48e/crates/cpui/src/context.rs#L1519-L1523).

## Frame storage

Hexa uses reusable lists on the rendering thread. Each container borrows
one list for the frame. The first layout of the next frame clears the used
lists and keeps their capacities. Initial use and growth can allocate.
Item handles store an index and a generation so resizing a list cannot
strand an earlier handle. Finish one context's layouts before switching
contexts. Keep handles inside the current ImGui frame.

Normally no setup is needed. For a known page budget, call
`LayoutStorage.Reserve(containers, itemsPerContainer)` once on the render
thread before the first layout. Count every root, row and child container.
Each list reserves that many direct items and column weights. Include
spacers and child containers as items of their parent. Lists grow on demand
and retain peak capacity by declaration position. Avoid reserving a large
uniform capacity for many small containers. Call `LayoutStorage.Release()`
after the last draw to drop the cache, for example before destroying an
ImGui context. The optional SDL3 host does this on shutdown.

For long lists, virtualize rows first and lay out each visible row separately.

## Nested declarations

```csharp
var root = new Ui().GridColumns(2);
var tags = root.Wrap();
foreach (var label in labels)
    tags.Button(label);
var badge = root.Stack();
badge.Button("Inbox");
badge.Text("3", anchor: Anchor.TopRight);
root.Draw();
if (tags.ClickedIndex is int index)
    Select(index);
```

Child containers are attached immediately. Only the root can draw. Widths
flow from each parent to its children and the resulting extents flow back
up before any widget is submitted. No view is replayed. Use a nested
`Column` and `CheckBox` for ordinary settings. A view can take a layout by
value and return a result handle. A stable key on a child container
preserves ImGui identity when siblings move. A custom measured component
is still available for native content with a size the layout cannot infer.

## Grid

Keep the card on its owning view. Only the checkbox handle is frame-local.

```csharp
sealed class Setting(string title, string label)
{
    public bool Enabled { get; set; }

    public LayoutCheckBox Compose(Layout parent, int key, int span = 1)
    {
        var card = parent.Column(key: key, span: span);
        card.Text(title);
        return card.CheckBox(label, Enabled);
    }
}
```

```csharp
var grid = new Ui().Grid(minWidth: ImGui.GetFontSize() * 12);
var network = _network.Compose(grid, 1, span: 2);
var display = _display.Compose(grid, 2);
grid.Draw();
_network.Enabled = network.Value;
_display.Enabled = display.Value;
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
