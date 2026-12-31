# Fluent controls and local layout

This implements the next step of [#22](https://github.com/TedToolkit/TedToolkit.Hexa/issues/22)
on top of the [first-frame layout decision](deferred-row.md). The caller
owns the ImGui context, window, theme and application state. Create a local
`Ui` inside a visible window. There is no hidden service lookup.

## Choose the boundary by data dependency

```csharp
var ui = new Ui();
if (ui.Button("Save").Primary().Disabled(!canSave).Clicked())
    Save();

var row = ui.Row().Gap(8).Begin();
row.Text("Files").Muted();
row.Spacer();
var open = row.Button("Open").Ghost();
var create = row.Button("New").Primary();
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

## Editing

```csharp
ui.CheckBox("Auto save").Draw(ref autoSave);
if (ui.Slider("Opacity").Range(0f, 1f).Step(0.05f).Changed(ref opacity))
    ApplyOpacity(opacity);

if (ui.Select("Theme", themes).Changed(settings.Theme, out var next))
    settings.Theme = next;

var search = ui.Row().Gap(6).Begin();
var query = search.Edit(ui.TextInput("##query").Placeholder("Search"), keyword);
var go = search.Button("Go").Primary();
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
Only a changed string needs a new managed string. Text entry, IME composition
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
