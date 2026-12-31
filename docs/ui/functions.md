# Function-based layout

Call a drawing method with the current cell. The method takes a small
`Ui` value for immediate drawing or a `Layout` for local measurement.
Keep fields on the existing window or pass ordinary variables by reference.
Neither path requires a component subclass, delegate or explicit ID for
static siblings.

## Immediate cells

```csharp
static void Preferences(Ui ui, ref bool network, ref bool sound)
{
    using var grid = ui.BeginGrid(2);
    if (!grid) return;
    Setting(grid.Cell(), "Network", ref network);
    Setting(grid.Cell(), "Sound", ref sound);
}

static void Setting(Ui ui, string title, ref bool enabled)
{
    ui.Text(title);
    ui.CheckBox("Enabled").Draw(ref enabled);
}
```

The owner opens a native scope for the next cell and closes the previous
one. Dispose closes the last cell and restores the parent. Keep the
`using var` owner local. Do not copy it. Finish nested scopes inside
the function, before advancing its parent. The returned Ui uses the
current native cursor and is only meaningful during that cell.

Grid uses a native table. Row groups consecutive calls horizontally.
Wrap needs a width before calling opaque code. Stack needs layer sizes
before drawing so only the front interactive region owns a press.
Use measured layouts when size depends on content or when a spacer must
know the widths of later siblings.

| Call | Cell contract |
| --- | --- |
| `ui.BeginGrid(columns)` | Native equal columns, automatic new rows. Check `if (!grid) return;` when the host may skip a table. |
| `ui.BeginRow(gap)` | One horizontal group. Each function can draw several items vertically. For flexible space choose `ui.Row()`. |
| `ui.BeginWrap(cellWidth)` | Fixed width per function, with `wrap.Cell(width)` for an override. A width is required for opaque content. |
| `ui.BeginStack(layers)` | One cell per layer in declaration order. Each layer has a known size and anchor. |

Call a builder's terminal method before advancing the next cell. The
shortcuts on the owner open one cell per call. All the regular immediate
operations are available from `Cell()`, including nested scopes.

```csharp
static void Switches(Ui ui, Span<bool> values)
{
    using var grid = ui.BeginGrid(3);
    if (!grid) return;
    foreach (ref var value in values)
        grid.CheckBox("Enabled").Draw(ref value);
}
```

Cells use positional IDs within the parent scope. Static siblings may have
identical labels. Use `grid.Cell(key: device.Id)` when moving a logical
device between positions. Keep such keys unique among siblings. If whole
groups reorder, wrap each owner in `using var key = ui.Key(device.Id);`
before opening it. Native calls inside one cell still share its ID scope.

```csharp
static void Toolbar(Ui ui, ref bool enabled)
{
    using var row = ui.BeginRow();
    row.CheckBox("Enabled").Draw(ref enabled);
    row.Text(enabled ? "On" : "Off");
}

static void Filters(Ui ui, string[] filters, ref int selected)
{
    using var wrap = ui.BeginWrap();
    for (int i = 0; i < filters.Length; i++)
        if (wrap.Button(filters[i]).Clicked())
            selected = i;
}
```

Wrap measures the label of a direct button, checkbox or text before
submission. A function can do arbitrary work, so call
`Setting(wrap.Cell(width), title, ref value)` or give BeginWrap a default
cell width. Widths reserve horizontal space and clip drawing. The native
window content region is unchanged. The tallest cell advances each line.

```csharp
static void Status(Ui ui, Vector2 buttonSize, Vector2 badgeSize, ref bool selected)
{
    using var stack = ui.BeginStack([
        new(buttonSize),
        new(badgeSize, Anchor.TopRight, Interactive: false)
    ]);
    stack.Cell().CheckBox("Selected").Draw(ref selected);
    stack.Cell().Text("*");
}
```

List layers back to front. Only declare layers that will be drawn. The
largest extents determine the footprint. Each interactive rectangle blocks
controls below it within that rectangle. Set Interactive to false for a
decoration. The stack reserves and clips each rectangle. Its contents keep
their native size. Choose `ui.Stack()` for automatic measurement and hit
testing through nested empty space.

## Deferred cells

A cell is an automatically measured column. The root owns submission.
`Bind(ref value)` queues a snapshot and returns a stack-only binding.
Pass it to the owning root's Draw. Bindings never enter the reusable
descriptor lists. Check ownership and completeness before submitting,
write changed values after submission and only then notify components.
A caller that needs the result before declaring a sibling should use
immediate cells instead.

```csharp
static LayoutEdit<bool> Toggle(Layout cell, string label, ref bool value)
    => cell.CheckBox(label).Bind(ref value);

static void DrawSettings(Ui ui, ref bool network, ref bool sound)
{
    var grid = ui.GridColumns(2);
    var first = Toggle(grid.Cell(), "Network", ref network);
    var second = Toggle(grid.Cell(), "Sound", ref sound);
    grid.Draw(first, second);
}

static void DrawActions(Ui ui, ref bool active, ref string query)
{
    var row = ui.Row();
    var check = Toggle(row.Cell(), "Active", ref active);
    row.Spacer();
    var input = row.Bind(ui.TextInput("##query").Placeholder("Search"), ref query);
    row.Draw(check, input);
}
```

The same helper works in `wrap.Cell()` and
`stack.Cell(anchor: Anchor.TopRight)`. Themed cards are columns too.
Use `form.TextInput("Name").Bind(ref name)` and
`form.Slider("Volume").Range(0, 100).Step(5).Bind(ref volume)` with a
`Layout`. Draw accepts one, two or three bindings directly. For larger
fixed forms, group with `form.Draw(Edits.Combine(a, b), Edits.Combine(c, d))`.
Groups can nest. An optional explicit width goes last, e.g.
`form.Draw(a, b, width: available)`.

Declare each binding exactly once. Do not change its destination between
Bind and Draw. Missing, duplicate, foreign and expired bindings fail before
submission. Only changed fields are written back. The optional persistent
`UiState<T>` path still works for dynamic measured collections. Prefer
immediate loops for a variable number of borrowed references.

## Implementation and checks

Each immediate owner is a mutable ref struct. It closes the current native
group and ID scope on advance or disposal. The checked-in sample uses
ordinary functions in [Functions](../../samples/TedToolkit.Hexa.UI.Gallery/Views/LayoutGallery.Functions.cs)
and three bound bool fields in [Preferences](../../samples/TedToolkit.Hexa.UI.Gallery/Views/Preferences.cs).
Run the gallery with `--functions --styled` or `--jade`.

The C# 13 `allows ref struct` constraint lets the root validate and apply
typed edits without boxing. Value readers are cached static methods.
[FunctionChecks](../../tests/TedToolkit.Hexa.UI.Checks/FunctionChecks.cs)
drives native mouse and text input, failure paths and warmed allocation
checks. See the [measurement boundary](verification.md).
