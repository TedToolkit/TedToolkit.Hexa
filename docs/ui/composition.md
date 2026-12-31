# Composing views with Grid, Wrap and Stack

## Start with a method

Open a scope and pass `grid.Cell()` to a function taking a `Layout`.
Use `cell.CheckBox("Enabled", ref enabled)` to update an ordinary field
and react on that line. See the [function guide](functions.md) and
[scope lifetime](scopes.md). The
[preferences sample](../../samples/TedToolkit.Hexa.UI.Gallery/Views/Preferences.cs)
uses ordinary bool fields. Choose [persistent components](#component-ownership)
for independent state that follows an instance through reordering.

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
using var root = Ui.Current.Grid().Columns(2).Draw();
using (var tags = root.Wrap().Draw())
{
    for (var i = 0; i < labels.Length; i++)
        if (tags.Button(labels[i]).Clicked())
            Select(i);
}
using var badge = root.Stack().Draw();
badge.Button("Inbox");
badge.Text("3", anchor: Anchor.TopRight);
```

The root arranges pending siblings when a result is requested and
submits any remaining items on disposal. No view is replayed. Use a nested
`Column` and `CheckBox` for ordinary settings. A view can take a layout by
value and return a result handle. A stable key on a child container
preserves ImGui identity when siblings move. A custom measured component
is still available for native content with a size the layout cannot infer.

## Component ownership

Keep one object per logical view. `Compose` receives an automatically
measured column. It can nest any number of other views. It describes the UI
once. Registered handlers update ordinary fields after native submission.
Read persistent state after the root closes. When a sibling needs the
new value immediately, use a ref overload before declaring that sibling.

```csharp
sealed class Setting(string title, string label) : LayoutComponent
{
    public bool Enabled { get; private set; } = true;

    public override void Compose(Layout content)
    {
        content.Text(title);
        content.CheckBox(label).OnChange(Enabled, this, static (view, value) => view.Enabled = value);
    }
}

sealed class SettingsPage : LayoutComponent
{
    private readonly Setting _network = new("Network", "Enabled");
    private readonly Setting _display = new("Display", "Enabled");

    public override void Compose(Layout content)
    {
        using var grid = content.Grid().Columns(2).Draw();
        grid.Add(_network);
        grid.Add(_display);
    }
}
```

Keep the page on the window and call `Ui.Current.Draw(_page)` each frame.
Sibling instances keep their own ImGui identity when reordered under the
same parent. Labels can repeat across cards. State belongs to the view,
not a global dictionary. Recreating the view each frame loses its identity
and allocates. Use a stable integer `key` only for a different mount of the
same view or to preserve identity across replacement. Keep ordinary
unkeyed containers stable and labels unique within one native scope.

A component can override `OnDrawn(Layout content)` to handle direct
`content.ClickedIndex` or read fields after callbacks. Notifications run once per
mount, after native scopes unwind, from children to parents. Never keep a
layout or response handle in a field. An additional mount of the same
instance under one parent needs a distinct `key`. Repeating the automatic
mount is rejected. Use distinct instances when independent values are needed.

## Data-last editors

```csharp
private string _name = "";
private int _volume = 50;

private void DrawAudio(Ui ui)
{
    using var form = ui.Column().Draw();
    form.TextInput("Device").Placeholder("System default").Changed(ref _name);
    form.Slider("Volume").Range(0, 100).Step(5).Changed(ref _volume);
}
```

The editor calls queue one item with a caption above the field. The root
submits it at the assigned width. Slider endpoints select int, float or
double. Real edits to a string can allocate. A queued UiState value is read at submission time. Bind(ref value) instead
captures a snapshot at declaration. Use the checkbox snapshot overload when the caller needs
a result handle without writable state.

## Grid

`Grid().Columns(3).Draw()` fixes the column count. `Grid().Weights(Tracks).Draw()` uses
positive relative widths. Store fixed weights once, for example as
`private static readonly int[] Tracks = [1, 2, 1];`. A collection expression
at the call site can allocate on .NET 8 before tiered optimization.
`Draw()` consumes the span and stores prefix sums in reusable layout storage. Spans wrap as a unit and clamp to the current
column count. A row advances by its tallest item. Responsive grids recalculate
from the current content width on every submission.

```csharp
using var grid = window.Grid()
    .MinWidth(240)
    .MaxColumns(4)
    .HorizontalGap(12)
    .VerticalGap(16)
    .Draw();
```

A grid defaults to one column. The last call to `Columns`, `Weights` or
`MinWidth` selects the sizing rule. `MaxColumns` caps responsive grids.
The weighted builder borrows the span until Draw copies its prefix sums
into reusable storage. Cells can then outlive the input span within the frame.

## Wrap

```csharp
using var tags = Ui.Current.Wrap().Draw();
tags.Button("Design").Ghost();
tags.Button("Test");
if (tags.Button("Release").Primary().Clicked()) Release();
```

Wrap is the equivalent of CPUI flow. Keep preferred widths, break before
the first item that does not fit, and constrain a single oversized item to
the available width. Use `Row` for a weighted spacer or a flexible editor.

## Stack

```csharp
using var stack = Ui.Current.Stack().Draw();
stack.Add(_avatar);
stack.Text("3", anchor: Anchor.TopRight);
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
