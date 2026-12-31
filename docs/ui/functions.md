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

Write the actions in the order you want them displayed. Both controls
use native ImGui input. Tab reaches Cancel first, then Save. A narrow
row moves the group below the title. If both actions cannot fit even
there, they stack at the right edge in the same order.

```csharp
static void SettingsActions(Ui ui, ref bool dirty, ref bool saved)
{
    using var row = ui.Row();
    row.Text("Settings");
    row.Spacer();
    if (row.Button("Cancel").Clicked())
        dirty = false;
    if (row.Button("Save").Disabled(!dirty).Clicked())
        saved = true;
}
```

The UI NuGet includes a [Roslyn incremental generator](scopes.md#right-aligned-actions).
Use a compiler with Roslyn 4.14 or later (for example .NET SDK 9.0.3xx)
and C# 13 or later. Direct project references in this repository import
`src/TedToolkit.Hexa.UI.Generator/UseGenerator.props` in the consumer.
NuGet consumers get this support automatically.

The recognized form is a parameterless `row.Spacer();` followed immediately
by two or more consecutive `if (row.Button("...").Clicked())` statements
in the same block. Use the same local or parameter for every call. String
literals and `const string` captions work, including hidden ID suffixes.
Built-in button modifiers and semantic colors can be chained. Keep the
handlers independent of the row. Only the captions are read ahead. Disabled
expressions and the application commands execute in their original order.
See [Preferences](../../samples/TedToolkit.Hexa.UI.Gallery/Views/Preferences.cs)
for separate localized runs.

### Dynamic or conditional actions

A runtime caption, a loop, conditional presence, an unsupported call
shape or an unavailable generator cannot reliably predict later widths.
In those cases the original inline behavior places the first requested
button at the right edge and the next one to its left. For source order
with dynamic captions, declare the buttons together and test them inside
the same scope. No callback, replay or post-disposal read is needed.

```csharp
static bool Actions(Ui ui, string resetLabel, string saveLabel, ref bool reset)
{
    using var row = ui.Row();
    row.Spacer();
    var clear = row.Button(resetLabel);
    var save = row.Button(saveLabel);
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
