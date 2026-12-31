# Fluent controls and local layout

This implements the next step of [#22](https://github.com/TedToolkit/TedToolkit.Hexa/issues/22)
on top of the [first-frame layout decision](deferred-row.md). The caller
owns the ImGui context, window, theme and application state. Create a local
`Ui` inside a visible window. There is no hidden service lookup.

## Compose views

Create stateful views once. Give each its own inputs and a small result or
read-only property. Each view can create a local `Ui` value. It has no state
and uses the current ImGui context. Repeated views in one parent need unique
ImGui IDs. Keep row handles and scopes inside the current draw.

```csharp
using TedToolkit.Hexa.UI;
using TedToolkit.Hexa.UI.Styles;

public sealed class DraftEditor
{
    private string _text = "";

    public string? Draw()
    {
        var ui = new Ui();
        ui.TextArea("##draft").Draw(ref _text);
        var row = ui.Row();
        var clear = row.Button("Clear").Ghost();
        row.Spacer();
        var send = row.Button("Send").Primary().Disabled(string.IsNullOrWhiteSpace(_text));
        row.Draw();
        var message = send.Clicked ? _text : null;
        if (clear.Clicked || send.Clicked)
            _text = "";
        return message;
    }
}
```

In the [gallery](../../samples/TedToolkit.Hexa.UI.Gallery/Views/Gallery.cs), the shell owns
a conversation list, composer and layout settings. The list owns its search
buffer and selection. The composer receives the selected title and layout
values. No view retains a row, stores a delegate or needs a shared UI object.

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
an immediate call or around the actual `row.Draw()`. A scope around just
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

var actions = ui.Row();
var clear = actions.Button("Clear").Danger();
actions.Spacer();
var save = actions.Button("Save").Primary().Disabled(!canSave);
actions.Draw();
if (clear.Clicked) Clear();
if (save.Clicked) Save();
```

The extensions capture one color value from the current palette at declaration.
`Primary` uses the active button color, `Ghost` leaves the idle background
transparent and `Muted` uses the disabled text color without disabling the item.
ImGui has no destructive-action slot. `Danger` defaults to the coral plot hover
color in the built-in dark theme. Pass a host color to `Danger(color)` to override it.
Both `ui.Muted(text)` and `row.Muted(text)` submit literal text.

Core UI scopes a supplied background or text color to one native call at
submission. It never selects a palette. Hover, press, focus and disabled
behavior stay native. Color cannot change the measured width. Fonts and
padding must already be active when the row measures and draws.

The gallery's optional
[appearance preset](../../samples/TedToolkit.Hexa.UI.Gallery/GalleryTheme.json) is
read once at startup with `--styled`, which also enables the shortcuts in
the sample. Neither library loads theme files.

## Choose the boundary by data dependency

```csharp
var ui = new Ui();
if (ui.Button("Save").Disabled(!canSave).Clicked())
    Save();

var row = ui.Row();
row.Text("Files");
row.Spacer();
var open = row.Button("Open");
var create = row.Button("New");
row.Draw();

if (open.Clicked)
    Open();
if (create.Clicked)
    Create();
```

Immediate value builders collect options. Each terminal call (`Draw`,
`Response`, `Changed` or `Clicked`) submits once. Store the response to read
several flags. In a row, declaring a button reserves one slot immediately.
Its borrowed fluent handle edits that same slot until the row draws. It never
submits a second copy. A result read before Draw or a modifier after Draw
throws. The only native submission boundary inside this sequence is
`row.Draw()`. Row copies refer to the same frame storage. Pass a row
by value to helpers. There is no draw-on-dispose behavior.

This keeps CPUI's visual order, flexible space and inline results while
preserving ImGui's current-frame activation. A decision that changes the next
sibling must run outside this deferred sequence. Native RAII scopes, raw
ImGui and immediate builders can be mixed between rows.

Use an immediate column for controls whose order depends on preceding input.
It restores the native spacing and group even on early return.

```csharp
using (ui.Column(gap: 10))
{
    ui.CheckBox("Advanced").Draw(ref advanced);
    if (advanced)
        ui.Slider("Limit").Range(1, 100).Draw(ref limit);
}
```

## Editing

```csharp
ui.CheckBox("Auto save").Draw(ref autoSave);
if (ui.Slider("Opacity").Range(0f, 1f).Step(0.05f).Changed(ref opacity))
    ApplyOpacity(opacity);

if (ui.Select("Theme", themes).Changed(settings.Theme, out var next))
    settings.Theme = next;

var search = ui.Row();
var query = search.Edit(ui.TextInput("##query").Placeholder("Search"), keyword);
var go = search.Button("Go");
search.Draw();
if (query.Changed)
    keyword = query.Value;
if (query.Submitted || go.Clicked)
    Search(keyword);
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
