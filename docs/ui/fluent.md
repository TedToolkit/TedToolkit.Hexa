# Fluent controls and local layout

This implements the next step of [#22](https://github.com/TedToolkit/TedToolkit.Hexa/issues/22)
on top of the [first-frame layout decision](deferred-row.md). The caller
owns the ImGui context, event loop, theme and application state.

## Windows, cells and chaining

Configure a container, then call `Draw()` in a `using` statement.
Creating a builder does not enter ImGui, allocate a layout slot or change
the cursor. A control's terminal call returns the current level. A container's
`Draw()` returns the new scope. `Cell()` advances within a grid directly.
Only use `Submit()` on an open layout when you need its final size, a
specific width or explicit stack edits before the end of the scope.

A window or child owns the matching native
end call. The outer layout submits remaining items when its scope closes.

```csharp
using var window = Ui.Window("Workspace").Draw(ref open);
using var child = window.Child().Border().Draw();
child.Separator("Settings").CheckBox("Network").Draw(ref network);
using (var grid = child.Grid().Columns(2).Draw())
{
    grid.Cell().Heading("Sound").CheckBox("Alerts").Draw(ref alerts);
    grid.Cell().Heading("Display").Slider("Scale").Range(75, 200).Draw(ref scale);
}
using var row = child.Row().Draw();
row.Text("Ready").Spacer().Button("Save").Primary().OnClick(SaveAction);
```

`Heading` and `Primary` come from Styles. For initial sizing use
`using var window = Ui.Window("Workspace").Size(800, 560).Draw(ref open);`.
For a full viewport use `Ui.Window("Workspace").FillViewport().Borderless().Draw()`.
Omit the open flag to hide the close button. An optional integer child key
preserves identity when sibling order changes.

A closed window skips Begin. A collapsed window or clipped child can enter
the native scope without accepting items. UI suppresses native controls,
component composition, callbacks and writes in the subtree. The enclosing
scope is restored even on an early return. C# still evaluates arguments and
ordinary statements. Use `window.Visible` for expensive application work or
direct calls into third-party renderers. Keep the owner in a single local,
on the rendering thread, inside one frame. Pass `window.Content` to a helper.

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
Use `Clicked()`, `Changed(ref value)` or `Response()` for results.

Editors take scoped references to caller data. Button palette extensions
accept a readonly reference to the builder. Fluent configuration still
returns an immutable value. Keep mutable native layout scopes in one
local and avoid copying them into helpers. Returning a reference to a
temporary builder would outlive the expression that created it.

## Button results on demand

A measured button records its click bit and layout rectangle by default.
This is enough for `Draw()`, `OnClick(...)` and `Clicked()`. Tooltips still
perform their own hover and keyboard checks. To branch on more information,
ask for the full result when declaring the button.

```csharp
using var row = window.Row().Draw();
var result = row.Button("Inspect").Response();
if (result.RightClicked) ShowMenu(result.Max);
if (result.Clicked) Inspect();
```

When siblings need to be measured together, mark just the button you
want to inspect. `CaptureResponse()` keeps the layout open.

```csharp
RowButton save;
using (var row = window.Row().Align(Alignment.End).Draw())
{
    row.Button("Cancel").OnClick(CancelAction);
    save = row.Button("Save").CaptureResponse();
    save.OnClick(SaveAction);
}
if (save.Response.Hovered) ShowSaveHint();
```

**Migrating existing calls.** An unrequested full response cannot be reconstructed after
another item has replaced ImGui's last item. Calling `Response()` after
`Clicked()`, a sibling's early submission, or root disposal throws
`InvalidOperationException` unless the button requested capture before that
submission. The `Response` property only reads an existing snapshot.
Prefer one `Response()` call and branch on its `Clicked` field when both
are needed. Repeated reads of a captured result never resubmit a button.

The passive `Clicked`, `Min` and `Max` properties remain available after
submission without opting in. `Min` and `Max` describe the assigned layout
rectangle. For exact native bounds, use the returned `ButtonResponse`.
Snapshots live in a reusable render-thread list indexed by the handle.
Its capacity grows on demand. Handles expire at the frame boundary.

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
    using var row = ui.Row().Draw();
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

using (var actions = ui.Row().Draw())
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
`Danger(color)` overrides the default plot hover color. Host metrics must
remain stable until submission. See [Themes](themes.md) for full presets.

The gallery's optional
[appearance preset](../../samples/TedToolkit.Hexa.UI.Gallery/GalleryTheme.json) is
read once at startup with `--styled`, which also enables the shortcuts in
the sample. Only the sample reads this legacy file.

## Interaction timing

Use ordinary `if` statements. An inline result fixes the positions of
declared controls and returns the native result immediately. Later controls
can read the new state. To right-align several controls in source order,
register their actions before the group closes. Pass cached delegates or
use the [UiAction generator](functions.md#cached-actions-and-ordinary-fields).

```csharp
using (var row = ui.Row().Draw())
{
    row.Text("Files");
    row.Spacer();
    row.Button("Open").OnClick(OpenAction);
    row.Button("New").OnClick(CreateAction);
}
```

## Editing

```csharp
ui.CheckBox("Auto save").Draw(ref autoSave);
if (ui.Slider("Opacity").Range(0f, 1f).Step(0.05f).Changed(ref opacity))
    ApplyOpacity(opacity);

if (ui.Select("Theme", themes).Changed(settings.Theme, out var next))
    settings.Theme = next;

using (var search = ui.Row().Draw())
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

Style and ID pushes use short RAII scopes. Read the native item response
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
