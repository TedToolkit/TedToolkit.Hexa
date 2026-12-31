# Layouts with ordinary functions

Import `TedToolkit.Hexa.UI` and call these methods inside a visible ImGui
window. Open a layout with `using`, configure controls in order and use
normal C# branches for actions. No callback or explicit binding is needed.

## An action on the same line

```csharp
static bool Toolbar(Ui ui, ref bool enabled)
{
    using var row = ui.Row();
    if (row.CheckBox("Network", ref enabled))
        row.Text(enabled ? "Online" : "Offline");

    row.Spacer();
    return row.Button("Save").Disabled(!enabled).Clicked();
}
```

`CheckBox` returns whether the user changed the value. The new value is
already in `enabled`. `Clicked()` asks ImGui for the button result now.
The closing brace handles any remaining declarations. Call your application
method in an ordinary `if` block. No handler is kept by the layout.

## Reuse a function in any cell

```csharp
static void Preferences(Ui ui, ref bool network, ref bool sound)
{
    using var grid = ui.GridColumns(2);
    Setting(grid.Cell(), "Network", ref network);
    Setting(grid.Cell(), "Sound", ref sound);
}

static void Setting(Layout cell, string title, ref bool enabled)
{
    cell.Text(title);
    cell.CheckBox("Enabled", ref enabled);
}

static void Switches(Ui ui, Span<bool> values)
{
    using var grid = ui.GridColumns(3);
    foreach (ref var value in values)
        grid.CheckBox("Enabled", ref value);
}
```

Each static sibling gets a positional ID, so the repeated label works.
Use `grid.Cell(key: device.Id)` when a logical device changes position.
Keep keys unique within each group. An outer `ui.Key(...)` can scope
an entire moving group. For large collections clip to visible rows first.

## Nest rows, wrap tags and edit data

```csharp
static void Options(Ui ui, string[] tags, ref int selected,
    ref bool enabled, ref string nickname, ref int volume)
{
    using var grid = ui.GridColumns(2);
    using (var row = grid.Row())
    {
        row.CheckBox("Audio", ref enabled);
        row.Spacer();
        row.Text(enabled ? "On" : "Off");
    }
    using (var wrap = grid.Wrap())
    {
        for (var i = 0; i < tags.Length; i++)
            if (wrap.Button(tags[i]).Clicked())
                selected = i;
    }
    grid.TextInput("Nickname").Placeholder("Device name").Changed(ref nickname);
    grid.Slider("Volume").Range(0, 100).Step(5).Disabled(!enabled).Changed(ref volume);
}
```

A method can take a `Layout` by value. Finish a child before starting its
next sibling. Add children through the parent, e.g. `grid.Row()`. Calling
`ui.Row()` creates a separate root in the native window.

## Several actions at the right edge

After a spacer, test the rightmost button first. The next one goes
immediately to its left. Each test runs on this line in the current
frame. This gives the visual order **Reset, Save** with Save at the edge.

```csharp
static bool Actions(Ui ui, ref bool reset)
{
    using var row = ui.Row();
    row.Text("Workspace");
    row.Spacer();
    var save = row.Button("Save").Clicked();
    reset = row.Button("Reset").Clicked();
    return save;
}
```

In a page method with application commands, call them directly.

```csharp
static void SettingsActions(Ui ui, ref bool dirty, ref bool saved)
{
    using var row = ui.Row();
    row.Text("Settings");
    row.Spacer();
    if (row.Button("Save").Disabled(!dirty).Clicked())
        saved = true;
    if (row.Button("Cancel").Clicked())
        dirty = false;
}
```

A button that no longer fits starts another line at the right edge.
Keep declaring the other buttons even on a click frame. ImGui keyboard
navigation follows native submission order. If Tab must visit Reset
before Save, declare both inside the scope before querying either.
This lets the row measure them together in left-to-right order.

```csharp
static bool KeyboardOrder(Ui ui, ref bool reset)
{
    using var row = ui.Row();
    row.Spacer();
    var clear = row.Button("Reset");
    var save = row.Button("Save");
    reset = clear.Clicked();
    return save.Clicked();
}
```

## Overlapping buttons

Declare all layers inside the stack, then test clicks in that same scope.
The first inline result fixes the bounds of a stack or painted card.
The top button owns the covered area.

```csharp
static bool Project(Ui ui, float width, ref bool pinned)
{
    using var stack = ui.Stack();
    var open = stack.Button("Open project", minWidth: width);
    var pin = stack.Button("Pin", anchor: Anchor.Right);
    if (pin.Clicked())
        pinned = !pinned;
    return open.Clicked();
}
```

## Advanced integration

- Use the native `BeginGrid`, `BeginRow`, `BeginWrap` and `BeginStack`
  helpers when a function works directly with ImGui's cursor. A wrap
  function needs a known width. A native stack needs its layer rectangles.
- The original explicit `Draw` APIs remain available. For a fixed set of
  edits requiring layout of all siblings before write-back, collect
  `var edit = form.CheckBox("Sync").Bind(ref value)` and pass it to
  `form.Draw(edit)`. Finish all explicit edits together. Avoid inline
  result requests while that set is pending.
- See [scope lifetime](scopes.md) for cancellation, ordering and costs.
  The [Functions gallery](../../samples/TedToolkit.Hexa.UI.Gallery/Views/LayoutGallery.Functions.cs)
  and [preferences](../../samples/TedToolkit.Hexa.UI.Gallery/Views/Preferences.cs)
  use plain fields. Run with `--functions --styled` or `--jade`.
