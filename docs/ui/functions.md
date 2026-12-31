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

## When a later sibling determines position

Declare all controls sharing the remaining width before asking which
one was activated. The same rule applies to overlapping layers. A higher
button takes precedence over the part of the lower button it covers.

```csharp
static bool Actions(Ui ui, ref bool reset)
{
    RowButton clear, save;
    using (var row = ui.Row())
    {
        row.Text("Workspace");
        row.Spacer();
        clear = row.Button("Reset");
        save = row.Button("Save");
    }
    reset = clear.Clicked();
    return save.Clicked();
}

static bool Project(Ui ui, float width, ref bool pinned)
{
    RowButton open, pin;
    using (var stack = ui.Stack())
    {
        open = stack.Button("Open project", minWidth: width);
        pin = stack.Button("Pin", anchor: Anchor.Right);
    }
    if (pin.Clicked())
        pinned = !pinned;
    return open.Clicked();
}
```

Both results are available in the same frame. Requesting a result inside
a stack or a painted card fixes that group's bounds. Declare all its layers
or contents first. Reading a result after a spacer consumes the available
space for the controls declared so far. Additional actions can start a new
line. A control already submitted is never moved or hit-tested twice.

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
