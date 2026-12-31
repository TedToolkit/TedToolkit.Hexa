# Fluent controls and local layout

This implements the next step of [#22](https://github.com/TedToolkit/TedToolkit.Hexa/issues/22)
on top of the [first-frame layout decision](deferred-row.md). The caller
owns the ImGui context, window, theme and application state. Create a local
`Ui` inside a visible window. There is no hidden service lookup.

## Appearance belongs to the host

The library inherits the current ImGui font, colors, rounding, padding and
spacing. A row or column accepts an optional `gap` for local layout.
Use the host's own ImGui theme or a scoped `ImGuiRaii.StyleColor` around
an immediate call or around the actual `row.Draw()`. A scope around just
the declaration ends before the queued button is submitted.

The draft's `Primary`, `Danger`, `Ghost` and `Muted` shortcuts were removed.
Use `ui.Text(message)` for plain text. The gallery's optional
[appearance preset](../../samples/TedToolkit.Hexa.UI.Gallery/GalleryTheme.json) is
read once at startup with `--styled`. It is never loaded by the library.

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
`row.Draw()`. A row is a mutable stack local. Do not copy it or make it
readonly. Pass it by ref to helpers. There is no draw-on-dispose behavior.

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
inline row storage and direct generic calls avoid per-item closures, boxed
values and growable scratch collections.

Run the [gallery](../../samples/TedToolkit.Hexa.UI.Gallery/Gallery.cs) to exercise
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
