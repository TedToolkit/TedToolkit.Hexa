# Fluent controls and local layout

This implements the next step of [#22](https://github.com/TedToolkit/TedToolkit.Hexa/issues/22)
on top of the [first-frame layout decision](deferred-row.md). The caller
owns the ImGui context, event loop, theme and application state.

## Design principles

See [UI execution and event timing](execution-model.md) for the shared
design goals, the tradeoffs behind inline decisions and the proposed
direction for composition.
The [architecture notes](architecture/README.md) separate proposed APIs
from the current calls documented below.

**Simplicity and consistency are API requirements.** Use `using` for
ownership. Configure a window or child before entering it with `Draw()`.
A layout such as `Row()` or `Grid(3)` opens directly and accepts Fluent
options. `Cell()` advances to a child. Use `On...` to describe events. A result method
such as `Clicked()` answers a question on the calling line. A valid
declaration keeps working across internal layout optimizations.

A row, grid, column, wrap or stack is a live handle. Copies share the same
state. Start another scope for an independent configuration. A window or child
builder is an immutable value. Each configuration call returns a new value.
`Draw()` applies that configuration before native Begin, including for an
empty scope. Use `Draw(ref open)` to pass a close flag. Neither the builder
nor the returned scope retains a reference to the flag.

Only use `Submit()` on an open layout when you need its final size, a
specific width or explicit stack edits before the end of the scope.

## Public contract

- Keep owners in a single `using` local. Pass a window or child to a function
  taking `Ui` for the active native content. Pass `Layout` for measured content.
  A cell is a layout returned to the caller. It never redirects the window.
- Keep the result of Fluent configuration, even when a handle shares storage.
  Use conditional styles such as `Primary(canSave)` instead of branching on a copy.
- Finish commands with `Draw()` and put editor data last. Use
  `OnChange(SetVolumeAction).Draw(volume)` for notifications or
  `Draw(ref volume)` for direct edits. Use `Clicked()` or `Changed(ref value)`
  to make a decision on the calling line. Querying another control never
  suppresses a registered event.
- For a trailing group, register all handlers before any result request.
  An inline result fixes the submitted positions. Later declarations cannot
  move a button whose hit test already ran.
- Keep component state in ordinary fields. Start with functions and cached
  actions. Use explicit edits or a stateful component only when a form needs it.
- Keep render backends, styles and platform event loops outside core UI.
  Extensions belong to the package providing the feature and accept `Ui`.
  Frame-local slots never retain caller references. After warmup and capacity
  growth, drawing unchanged content must allocate zero managed bytes.

## Resizable panes

Keep the first pane's share in an application field, for example
`private float _share = 0.4f;`. Pass it by reference each frame.

```csharp
static void DrawWorkspace(Ui ui, ref float share)
{
    var panes = ui.Split("workspace").Stacked(ui.Available.X < 600)
        .MinSizes(120, 180).Border().Draw(ref share);
    using (var tree = panes.First())
        tree.Text("Model");
    using (var inspector = panes.Second())
        inspector.Text("Properties");
}
```

The split fills the remaining content area. Use a stable ID within the
parent. Open the left pane first, or the top pane when stacked. Dispose
it before opening the second. Each is a regular child scope and can host
another split. Keep the returned pane positions local to the current frame.

The fraction ranges from 0 to 1 and excludes the divider. Dragging writes
back immediately. Resizing alone preserves the preference. Minimum lengths
are in pixels along the split axis. When both cannot fit, they shrink in
proportion, with a four-pixel floor per child. If even those children and
a divider cannot fit, both scopes are hidden. Assign the initial fraction
again to reset the split.

## Model trees

Use `Tree(label)` to enter a native tree node. For a searchable or
reorderable hierarchy, keep one `TreeViewState` per browser. Supply the
items in depth-first order, with each parent immediately before its
subtree. Roots start at zero. A depth increase of one opens a child level.
Every item needs a unique integer key and a single-line caption. Captions
can repeat. The application owns the keys, the view state and the selection.

```csharp
private readonly TreeViewState _parts = new();
private int? _selected;

void Load()
{
    _parts.SetItems([
        new(10, "Drive A"), new(11, "Bolt", 1),
        new(20, "Drive B"), new(21, "Bolt", 1)
    ]);
    _parts.SetExpanded(10, true);
    _parts.SetExpanded(20, true);
}

void DrawParts(Ui ui)
{
    if (ui.Button("Reveal").Clicked() && _selected is int key)
        _parts.Reveal(key);
    using var list = ui.Child().Draw();
    list.TreeView("parts", _parts).Draw(ref _selected);
}
```

Use `Changed(ref _selected)` in place of `Draw(ref _selected)` to act
immediately when another key is selected. A click on the disclosure arrow
only toggles the group. A click on the label selects it. Enable
`ImGuiConfigFlags.NavEnableKeyboard` in a custom host. The SDL3 host already
enables it. Up and Down move focus. Right opens a group or enters its first
child. Left closes a group or returns to its parent. Enter and Space select.

Call `SetItems` when data, ordering or filtering changes. It copies and
indexes the snapshot and retains expansion for surviving keys. Keep the
ancestors of matching rows. Selection survives a collapse or a missing
key. If the model permanently deletes the object, clear the selection
in the application. For a temporary filter, keep the key, restore the
matching snapshot and call `Reveal(key)`. It returns false for absent keys.
For a present key it expands ancestors and schedules focus and scrolling
on the next visible draw, without changing selection.

Use a dedicated child for independent scrolling. `VisibleCount` counts
the expanded rows. `SubmittedCount` counts the rows drawn or requested
for navigation in the last submission. A snapshot replacement allocates
storage proportional to item count. Changes to expansion rebuild the
row index once. Stable frames reuse it and submit only clipped ranges.

For multiple selection, call `tree.Activated(selectedKeys, out int key)`
on a TreeView builder. Pass an application-owned `IReadOnlySet<int>`.
Activation includes rows already selected, so the caller can toggle a
key after enumeration. Expanding an arrow leaves the set untouched.
See the [linked assembly editor](viewport.md#linked-assembly-editor).

## Property grids

Use the same stable object key as the [model tree](#model-trees). Each grid
scopes the IDs of its groups and rows to that object. A mouse press on one
part cannot activate another part's editor after selection changes.
Use unique labels within each group. The grid aligns labels and editors
when space permits. Long labels wrap above the control. The three vector
axes stack when they cannot fit side by side.

```csharp
enum Finish { Steel, Brass }
static readonly (Finish Value, string Text)[] Choices =
    [(Finish.Steel, "Steel"), (Finish.Brass, "Brass")];

static void DrawPart(Ui ui, int key, ref bool visible, ref Finish finish,
    ref float scale, ref System.Numerics.Vector3 position, bool locked)
{
    using var grid = ui.PropertyGrid("part", key);
    using (grid.Group("Appearance"))
    {
        grid.Text("Type", "Sleeve");
        grid.CheckBox("Visible", ref visible, readOnly: locked);
        grid.Select("Finish", ref finish, Choices, readOnly: locked);
    }
    using (grid.Group("Transform"))
    {
        grid.Number("Scale", ref scale, 0.1f, 4f, readOnly: locked);
        grid.Vector("Position", ref position, readOnly: locked);
    }
}
```

Rows return true when they edit a variable. Keep the choice list cached
and include the current enum value. Number accepts an int, float or double
with finite increasing bounds and an initial value inside them. Vector
accepts finite coordinates. Drag an axis or Ctrl+click to type a value.
Text displays a read-only string. Hidden grids skip editor submission.

For explicit Apply and Cancel, pass fields from a draft. The
[Gallery inspector](../../samples/TedToolkit.Hexa.UI.Gallery/Views/PartInspector.cs)
copies the selected part into a draft on a key change. Cancel reloads
the committed value. Apply returns one `PartChange(Key, Before, After)`
for the entire edit. A second Apply without changes returns null. The
example keeps one undo record, available on the original key with a
clean draft. The application decides whether to retain more history.

## Windows, cells and chaining

A window or child owns the matching native
end call. The outer layout submits remaining items when its scope closes.

```csharp
using var window = Ui.Window("Workspace").Size(800, 560).Draw(ref open);
using var child = window.Child().Border().Draw();
child.Separator("Settings").CheckBox("Network").Draw(ref network);
using (var grid = child.Grid(2))
{
    grid.Cell().Heading("Sound").CheckBox("Alerts").Draw(ref alerts);
    grid.Cell().Heading("Display").Slider("Scale").Range(75, 200).Draw(ref scale);
}
using var row = child.Row();
row.Text("Ready").Spacer().Button("Save").Primary().OnClick(SaveAction).Draw();
```

`Heading` and `Primary` come from Styles. `Size` supplies an initial
window size and preserves user resizing on later frames. Use
`Ui.Window("Workspace").FillViewport().Borderless().Draw()` for the full
viewport. The last `Size` or `FillViewport` call selects the sizing mode.
Omitting the flag hides the close button. A child's optional `Key` preserves
identity when siblings move. Zero is a valid key.

For an earlier draft, move window and child options onto the Fluent chain,
put the close flag last and keep layout declarations unchanged. Cache
builders for repeated configurations if convenient. A child resolves its
parent and ID when drawn.

```csharp
private static readonly WindowBuilder Tools =
    Ui.Window("Tools").Size(640, 420).Resizable(false);
private static readonly ChildBuilder Inspector =
    Ui.Current.Child().Height(180).Border().HorizontalScroll();

static void DrawTools(ref bool open, Action refresh)
{
    using var window = Tools.Draw(ref open);
    using var child = Inspector.Draw();
    using var row = child.Row(Alignment.End);
    row.Button("Refresh").OnClick(refresh).Draw();
}
```

For a helper that accepts an existing builder, use `scoped in WindowBuilder`
to borrow it. Keep the native owner local and dispose in nesting order.

A closed window skips Begin. A collapsed window or clipped child can enter
the native scope without accepting items. UI suppresses native controls,
component composition, callbacks and writes in the subtree. The enclosing
scope is restored even on an early return. C# still evaluates arguments and
ordinary statements. Use `window.Visible` for expensive application work or
direct calls into third-party renderers. Keep the owner in a single local,
on the rendering thread, inside one frame. Pass the owner directly to a helper taking `Ui`. Its conversion borrows the owner by `in`.
The helper receives only stateless content and cannot dispose the owner.

`Ui.Current` is a stateless value. It opens no window and stores no
native pointer. Each command uses the active ImGui window or child at
the time it runs. The same value can be passed to multiple helpers.

```csharp
static void Settings(ref bool enabled, ref int volume)
{
    Ui.Current.Separator("Settings")
        .CheckBox("Enabled").Draw(ref enabled)
        .Slider("Volume").Range(0, 100).Disabled(!enabled).Draw(ref volume)
        .Text("Changes apply immediately.");
}
```

An immediate control's `Draw()` finishes that control and returns the
current UI. A chain inside `grid.Cell()` stays in that cell until the
next `Cell()`. It does not advance or dispose a parent. Use `using` to
end rows and grids. A measured editor's `Draw(ref value)` writes back on
the calling line. A measured button's `Draw()` finishes its declaration and
returns its parent, preserving the ability to measure later siblings. For
existing code using explicit edits, layout `Submit(edits)` submits a whole root.
Use `Clicked()` or `Changed(ref value)` for a result on the calling line.

Editors take scoped references to caller data. Button palette extensions
accept a readonly reference to the builder. Fluent configuration still
returns an immutable value. Keep mutable native layout scopes in one
local and avoid copying them into helpers. Returning a reference to a
temporary builder would outlive the expression that created it.

## Button events

Use `OnClick` for native activation, including keyboard activation, and
`OnRightClick` for a secondary mouse press. Both return the same kind
of button. Configure either event first, mix in options, then call
`Draw()` once. Each event accepts one cached `Action` or `AsyncAction`.

```csharp
window.Button("Open").OnClick(OpenAction).OnRightClick(MenuAction).Draw();

using var row = window.Row();
row.Text("Settings").Spacer()
   .Button("Cancel").OnClick(CancelAction).Draw()
   .Button("Save").OnRightClick(MenuAction).BusyText("Saving...")
       .OnClick(SaveAction).Draw();
```

A window or child returns a `ButtonBuilder` value. Keep the return value
when splitting a chain. An earlier copy keeps its original configuration.
`Draw()` submits one native item, samples both events before any callback
can draw another item, then returns the current `Ui`. Reusing the builder
rechecks busy state each time. Pass it to helpers by `scoped in`.

A layout returns a `RowButton` handle. Copies share one slot. `Draw()`
finishes that declaration and returns the parent layout. It leaves sibling
positions open. The root submits siblings in source order and dispatches
handlers once, after write-back. Register handlers before asking for a result
that could submit the group. Every slot samples its subscriptions during its
own native call. A sibling may trigger that call without an explicit `Draw()`.
Repeated `Clicked()` reads never dispatch a second time.

```csharp
var cancel = row.Button("Cancel");
var save = row.Button("Save");
cancel.OnClick(CancelAction).OnRightClick(ExplainCancelAction).Draw();
save.OnClick(SaveAction).OnRightClick(ExplainSaveAction).Draw();
```

A disabled button or either running command blocks both events.
The secondary action fires once on press. Holding or releasing does
not repeat it. No right-button query runs without a secondary handler.

**Migration.** Split the old two-handler call into two Fluent calls.
Append `Draw()` even for one event. A discarded chain containing
`OnClick` or `OnRightClick` produces **HEXUI001** on Roslyn 5.0+.
The IDE fix appends `.Draw()`. Returning or storing a builder is valid.
The analyzer does not track whether that value is eventually drawn.
Use `Clicked()` in place of the passive click property. Replace
`OnChange(value, handler)` with `OnChange(handler).Draw(value)`. The same
pattern works on direct and measured checkbox, slider and text builders.
The layout overload `OnChange(owner, staticHandler).Draw(value)` stores
the owner separately. Typed stack-only declarations avoid boxing numeric
values or enlarging the ordinary `ref` path.

**HEXUI002** rejects inline asynchronous callbacks, dropped tasks and
async-void method groups. It cannot prove the origin of a delegate passed
through another variable. **HEXUI003** catches discarded Fluent options
and incomplete editor events. **HEXUI004** catches discarded cells,
including `using (grid.Cell())`. Keep and use the cell instead.

Use `if (row.Button("Details").Clicked()) expanded = !expanded;` if the
next declaration depends on that result. The pending prefix is submitted
immediately. After a spacer this can put the first queried button at the
right edge. Prefer callbacks when a trailing group must stay in source order.

Button `Response()`, `CaptureResponse()` and the full snapshot
type have been removed. Replace a right-click test with `OnRightClick`,
a primary action with `OnClick` and hover help with `Tooltip`. A submitted
layout button keeps its click bit and assigned `Min` and `Max`. For custom
native state queries use a direct ImGui control in a native cell. Text input
still has its own typed edit result.

## Compose views

Start with a normal method such as `DrawSettings(Ui ui)`. The local `Ui`
value uses the current ImGui context. See [function-based cells](functions.md) and [component examples](composition.md)
for automatic state updates, keyless mounts and editors. Use persistent
objects when the view owns state or can move between sibling positions.
Keep row handles and scopes inside the current draw.

```csharp
using TedToolkit.Hexa.UI;
using TedToolkit.Hexa.UI.Styles;

static bool DrawDraft(Ui ui, ref string text)
{
    ui.TextArea("##draft").Draw(ref text);
    using var row = ui.Row();
    if (row.Button("Clear").Ghost().Clicked())
        text = "";
    row.Spacer();
    return row.Button("Send").Primary().Disabled(string.IsNullOrWhiteSpace(text)).Clicked();
}
```

In the [gallery](../../samples/TedToolkit.Hexa.UI.Gallery/Views/Gallery.cs), the shell owns
a conversation list, composer and layout settings. The list owns its search
buffer and selection. The composer receives the selected title and layout
values. Views retain ordinary state and cached actions across frames.
Row handles stay local to the draw call.

## Scope of the API

See [Grid, Wrap and Stack](composition.md) for layout and the
[interactive control examples](../../samples/TedToolkit.Hexa.UI.Gallery/Views/LayoutGallery.cs)
for tables, trees, tabs, menus, popups, dialogs, toasts, date and color
pickers, icons and inline text runs. ImGui owns input, navigation, font
metrics and drawing. Use raw ImGui and RAII outside deferred rows for
features without a Fluent wrapper.

### Optional text and animation

Add `TedToolkit.Hexa.UI.RichText` and import its namespace for `TextRun`,
`Icon`, `IconButton`, `RichText` and `RichTextBlock`. Add
`TedToolkit.Hexa.UI.Motion` and import its namespace for `Transition`,
`AnimatedFloat`, `Easing` and `Toast`. These APIs moved out of the initial UI
prototype. Both packages depend only on UI directly.

## Idle and wakeup ownership

The host owns event waits and redraws. The gallery blocks on SDL events when
idle and wakes periodically for an active text caret. It suspends drawing
while minimized. The [optional SDL3 host](../../src/TedToolkit.Hexa.UI.SDL3/DesktopWindow.cs)
coalesces worker notifications into one wake event, uses a bounded wait
in case the event queue is full and asks the view whether to animate.
See the DevAgents [scheduler](https://github.com/TedToolkit/DevAgents/blob/a296b7699eeccdcd2ea715df0287d2530ac63523/src/DevAgents.ImGui.Controls/RenderScheduler.cs)
and [event loop](https://github.com/TedToolkit/DevAgents/blob/a296b7699eeccdcd2ea715df0287d2530ac63523/src/DevAgents.ImGui.Controls/DesktopWindow.cs).
Applications with their own render loop keep it. Core UI and Styles never start a loop.

## Appearance belongs to the host

The library inherits the current ImGui font, colors, rounding, padding and
spacing. A row or column accepts an optional `gap` for local layout.
Use the host's own ImGui theme or a scoped `ImGuiRaii.StyleColor` around
a single control or the entire `using` block. A scope around just
the declaration ends before the queued button is submitted.

## Optional semantic colors

Reference [TedToolkit.Hexa.UI.Styles](../../src/TedToolkit.Hexa.UI.Styles/)
to use the shortcuts. The dependency goes from Styles to UI to RAII.
An application that references only UI gets native ImGui defaults.

```csharp
using TedToolkit.Hexa.UI.Styles;

ui.Muted("Only you can see this draft.");
if (ui.Button("Preview").Ghost().Clicked())
    Preview();

using (var actions = ui.Row())
{
    if (actions.Button("Clear").Danger().Clicked()) Clear();
    actions.Spacer();
    if (actions.Button("Save").Primary().Disabled(!canSave).Clicked()) Save();
}
```

The extensions capture colors from the current palette at declaration.
Primary and Danger select a contrasting text color. Secondary uses a
neutral fill. Ghost, Link and Outline use transparent idle backgrounds.
Muted uses the secondary text color. Heading measures and draws a larger
title with the active font. Each color or border override is scoped to the
native item. A disabled button still uses native input and alpha rules.
`Danger(color: warningColor)` overrides the default plot hover color. Host metrics must
remain stable until submission. See [Themes](themes.md) for full presets.

The gallery's optional
[appearance preset](../../samples/TedToolkit.Hexa.UI.Gallery/GalleryTheme.json) is
read once at startup with `--styled`, which also enables the shortcuts in
the sample. Only the sample reads this legacy file.

## Interaction timing

For a complete group with ordinary `if` statements, [declare the buttons
first and read their handles together](execution-model.md#use-local-handles-for-a-decision).

Use events for actions and `if` for decisions. An inline result fixes the positions of
declared controls and returns the native result immediately. Later controls
can read the new state. To right-align several controls in source order,
register their actions before the group closes. Pass cached delegates or
use the [UiAction generator](functions.md#cached-actions-and-ordinary-fields).

```csharp
using (var row = ui.Row())
{
    row.Text("Files");
    row.Spacer();
    row.Button("Open").OnClick(OpenAction).Draw();
    row.Button("New").OnClick(CreateAction).Draw();
}
```

## Editing

```csharp
ui.CheckBox("Auto save").Draw(ref autoSave);
if (ui.Slider("Opacity").Range(0f, 1f).Step(0.05f).Changed(ref opacity))
    ApplyOpacity(opacity);

if (ui.Select("Theme", themes).Changed(settings.Theme, out var next))
    settings.Theme = next;

using (var search = ui.Row())
{
    var query = search.Edit(ui.TextInput("##query").Placeholder("Search"), keyword);
    var go = search.Button("Go").Clicked();
    if (query.Changed)
        keyword = query.Value;
    if (query.Submitted || go)
        Search(keyword);
}
```

The range determines the slider type. Use endpoints with matching types.
Keep the array of (value, caption) choices outside the render loop.
Single-line editors in a row capture the current string by value. A deferred
descriptor never stores a ref into application memory. The editor fills the
space remaining after button measurement. Use the same input builder with
`Changed(ref value)` or `Changed(value, out var next)` for immediate use.
The UTF-8 buffer defaults to 4096 bytes including the terminator.
`BufferSize` accepts 2 to 16384 bytes. An existing value too large to fit is
rejected before native submission. Single-line hints require a single-line
editor. Sliders support int, float and double. Text entry, IME composition
and native focus belong to the ImGui host. Multiline editors retain native
newline handling. A host that maps Enter to a send command must distinguish
IME confirmation and Shift+Enter.

## Lifetime and cost

Style and ID pushes use short RAII scopes. The renderer checks registered events
before showing a tooltip. Label suffixes and parent keys carry stable
identity across conditional siblings. Long lists use a struct enumerator
over native clipping. Keep the pitch fixed and include vertical spacing.
The allocation budget covers warmed, fixed data on the drawing thread.
Measure edits and application work separately. A bounded stack buffer,
[reusable lists](composition.md#frame-storage) and direct generic calls avoid
per-item closures and boxing. Creating a list or increasing capacity can allocate.

Run the [gallery](../../samples/TedToolkit.Hexa.UI.Gallery/Views/Gallery.cs) to exercise
the search row, a multiline local composer and settings. The sample builds
its labels and filter index once. Actual text changes return new strings.
The native clipper owns native memory for each enumeration. Never copy its
enumerator. Use `foreach` so it is disposed on an early exit.

```csharp
foreach (var index in ui.VisibleRows(items.Length, ImGui.GetTextLineHeightWithSpacing()))
{
    var item = items[index];
    using var key = ui.Key(item.Id);
    if (ImGui.Selectable(item.Name))
        Open(item);
}
```

## Variable-height history

Keep a `VariableRowIndex` per scrolling child. Choose an estimated pitch in
pixels, including the vertical gap. When the order changes, call
`rows.SetItems(keys)` with unique integer keys in display order. This copies
the snapshot and reuses heights for surviving keys. Call `rows.Invalidate(key)`
when the text changes, or supply its new pitch if known. Finish edits before
enumerating. The index stores no text or Markdown state.

```csharp
private readonly VariableRowIndex _history = new(72);

void ShowHistory(Ui ui, string[] messages)
{
    using var child = ui.Child().Border().Draw();
    foreach (int i in child.VariableRows(_history, followEnd: true))
        child.WrappedText(messages[i]);
}
```

Give the list its own child and let each row advance the cursor vertically.
The enumerator pushes the stable ID and measures the cursor delta. It visits
the visible range plus up to two extra rows per side by default. Unseen rows
use estimates. Width, font size and vertical spacing changes reset measured
heights. Native scroll corrections take effect on the next frame, so allow
the view to settle after large changes. A removed anchor falls forward to
the next surviving key, then back to the previous one.

With `followEnd` enabled, the list opens at the bottom. Scrolling up pauses
following until you return to the end or call `_history.ScrollToEnd()`.
Run `dotnet run --project samples/TedToolkit.Hexa.UI.Gallery -c Release -- --history`
for a [10,000-message example](../../samples/TedToolkit.Hexa.UI.Gallery/Views/History.cs).
It uses Microsoft YaHei when installed. Provide a CJK font in the host for
other systems.
