# Layouts with ordinary functions

Import `TedToolkit.Hexa.UI` and start with [a window or child](fluent.md#windows-cells-and-chaining). Open a layout with `using`, configure controls in order and use
normal C# branches or callbacks for actions. No explicit binding is needed.

For a current example with two typed values and optional host construction,
see [state ownership and lifetime](architecture/state-and-lifetime.md).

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
    using var grid = ui.Grid(2);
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
    using var grid = ui.Grid(3);
    foreach (ref var value in values)
        grid.CheckBox("Enabled", ref value);
}
```

Call `Preferences(window, ref network, ref sound)` from a window or child.
Passing the native owner to a `Ui` parameter never transfers disposal.
Use `grid.Cell().Text("Title")` for a single chain. For several statements,
declare `using var cell = grid.Cell()` and call `cell` methods. Opening a
cell and drawing on the window would bypass the grid.

Each static sibling gets a positional ID, so the repeated label works.
Use `grid.Cell(key: device.Id)` when a logical device changes position.
Keep keys unique within each group. An outer `ui.Key(...)` can scope
an entire moving group. For large collections clip to visible rows first.

## Nest rows, wrap tags and edit data

```csharp
static void Options(Ui ui, string[] tags, ref int selected,
    ref bool enabled, ref string nickname, ref int volume)
{
    using var grid = ui.Grid(2);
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

## Align a fixed group

```csharp
using var row = window.Row(Alignment.End).Gap(8);
row.Button("Cancel").OnClick(CancelAction).Draw()
   .Button("Save").OnClick(SaveAction).Draw();
```

Use `Alignment.Center` to center the group. A flexible spacer or inline
editor consumes spare width first. Alignment applies to the group known
when the layout submits. Reading a click inline fixes that item's position.

## Several actions at the right edge

Use `OnClick` when later siblings affect earlier positions. A method can
take cached actions as ordinary parameters. The callback runs on the
same frame when the outermost layout closes. Tab follows declaration
order. A narrow group moves below the title and stacks at the right edge
if it still cannot fit.

```csharp
static void Actions(Ui ui, string cancelText, string saveText, bool showSave,
    Action cancel, Action save)
{
    using var row = ui.Row();
    row.Text("Settings");
    row.Spacer();
    row.Button(cancelText).OnClick(cancel).Draw();
    if (showSave)
        row.Button(saveText).OnClick(save).Draw();
}
```

The layout sees the actual controls, including translated captions and
conditional siblings. There is no compiler analysis of the layout.
Use `Clicked()` when the next statement needs the result. It commits the
pending controls at that point. After a spacer, the first inline button
occupies the right edge and additional inline buttons fill to its left.
To keep several actions in source order, register callbacks or declare
them together before asking for the first result.
See [both patterns side by side](execution-model.md#choosing-a-pattern-in-hexa-today).

## Cached actions and ordinary fields

The UI package includes a Roslyn 5.0 incremental generator. Annotate a
method with `[UiAction]` in a partial class to get a private property
named after the method plus `Action`. The first access creates the delegate.
Keep the owner alive across frames. Each instance gets its own cache.
The following example uses only ordinary fields.

```csharp
sealed partial class Preferences
{
    private bool _enabled;
    private int _volume;
    private string _name = "";
    private string _savedName = "";

    [UiAction] private void SetEnabled(bool value) => _enabled = value;
    [UiAction] private void SetVolume(int value) => _volume = value;
    [UiAction] private void Rename(string value) => _name = value;
    [UiAction] private void Save() => _savedName = _name;
    [UiAction] private void Cancel() => _name = _savedName;

    public void Draw(Ui ui, bool chinese, bool canSave)
    {
        using var form = ui.Column();
        form.CheckBox("Network").OnChange(SetEnabledAction).Draw(_enabled);
        form.Slider("Volume").Range(0, 100).OnChange(SetVolumeAction).Draw(_volume);
        form.TextInput("Name").OnChange(RenameAction).Draw(_name);

        using var row = form.Row();
        row.Text(chinese ? "设置" : "Settings");
        row.Spacer();
        row.Button(chinese ? "取消" : "Cancel").OnClick(CancelAction).Draw();
        if (canSave)
            row.Button(chinese ? "保存" : "Save").OnClick(SaveAction).Draw();
    }
}
```

A static method group or a static lambda with an explicit reference
also works without any generator. For example, inside the same class:

```csharp
row.Button("Save").OnClick(this, static page => page.Save()).Draw();
row.CheckBox("Network").OnChange(this,
    static (page, value) => page._enabled = value).Draw(_enabled);
```

Passing an instance method directly can allocate a delegate on each
frame. Capturing a local can allocate a closure as well. Use a cached
delegate on hot paths. New strings from formatting and actual text edits
can still allocate.

## Asynchronous buttons

```csharp
sealed partial class Settings
{
    private bool _open = true;
    private bool _network;

    [UiAction] private void Reset() => _network = false;

    [UiAction]
    private Task SaveAsync(CancellationToken token) =>
        Task.Delay(TimeSpan.FromSeconds(2), token); // Simulate I/O.

    public void Draw()
    {
        using var window = Ui.Window("Settings").Draw(ref _open);
        window.CheckBox("Network").Draw(ref _network);
        using (var row = window.Row())
        {
            row.Spacer();
            if (SaveAction.IsRunning)
                row.Button("Cancel").Disabled(!SaveAction.CanCancel).OnClick(SaveAction.CancelAction).Draw();
            else
                row.Button("Reset").OnClick(ResetAction).Draw();
            row.Button("Save").BusyText("Saving...").OnClick(SaveAction).Draw();
        }
        if (SaveAction.Error is { } error)
            window.Text(error.Message);
        else if (SaveAction.IsCanceled)
            window.Text("Canceled");
    }
}
```

For task methods the generator strips a trailing `Async` before adding
`Action`. The property caches one `AsyncAction` per owner. Static methods
share one cache. A window button starts on activation. A layout button
starts after the root submits, so the caption and any neighbors can be
measured together. All buttons using that command disable while it runs.
An explicit `Disabled` condition still applies after it finishes.

Start and cancel on the rendering thread. `Cancel()` requests cancellation.
The button stays disabled until the handler exits. A handler that ignores
cancellation and succeeds reports success. `OperationCanceledException`
sets `IsCanceled`. Other handler failures, including throws before returning
a task, are available through `Error` until retry. Await `Completion` to wait
for publication. Synchronous delegates retain normal exception propagation.
Without the generator, create a command once with `new AsyncAction(SaveAsync)`
for a Task method or `AsyncAction.FromValueTask(SaveAsync)` for a ValueTask
method. Both accept an optional cancellation token in the method signature.
The Task constructors also accept async lambdas without overload ambiguity.
Keep editor notifications synchronous. An async lambda assigned to
`Action` becomes `async void` and cannot report completion.

Take an input snapshot before awaiting. Never retain UI scopes or touch
ImGui from a worker. Apply business results on the UI thread. The SDL3
host installs a `UiActionHost` around its event loop. Other demand-driven
hosts can use `using var actions = new UiActionHost(RequestFrame);` around
the entire loop. The wake callback must be thread-safe and nonthrowing.
Disposing the host disconnects the signal and cancels token-aware work.
Closing one child or switching tabs leaves the operation running. Call
`SaveAction.Cancel()` explicitly when a page owns a shorter lifetime.

### Generator requirements

Use Roslyn 5.0 or newer (for example .NET SDK 10 or newer) to compile
annotated code, even when targeting .NET 7 or 8. Direct project consumers in
this repository import `src/TedToolkit.Hexa.UI.Generator/UseGenerator.props`.
NuGet consumers get the analyzer automatically. The generator uses
TedToolkit.RoslynHelper to emit a nullable field and a lazy property.
Use non-generic methods returning `void` with zero or one by-value
parameter, or `Task` or `ValueTask` with an optional `CancellationToken`.
Avoid `async void`, result-bearing tasks and ref parameters. Use unique
action names (`Save` and `SaveAsync` both produce `SaveAction`), keep the generated
names free and declare the containing classes partial. Diagnostic
`THUI001` reports invalid declarations. See [scope lifetime](scopes.md)
for ordering and [the gallery](../../samples/TedToolkit.Hexa.UI.Gallery/Views/Preferences.cs)
for a complete localized example.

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

- Use `ui.Native.Grid(2)`, `ui.Native.Row()`,
  `ui.Native.Wrap(width)` or `ui.Native.Stack(layers)`
  when a function works directly with ImGui's cursor. A wrap
  function needs a known width. A native stack needs its layer rectangles.
- On .NET 9 and later the optional stack-only bindings remain available. For a fixed set of
  edits requiring layout of all siblings before write-back, collect
  `var edit = form.CheckBox("Sync").Bind(ref value)` and pass it to
  `form.Submit(edit)`. Finish all explicit edits together. Avoid inline
  result requests while that set is pending.
- See [scope lifetime](scopes.md) for cancellation, ordering and costs.
  The [Functions gallery](../../samples/TedToolkit.Hexa.UI.Gallery/Views/LayoutGallery.Functions.cs)
  and [preferences](../../samples/TedToolkit.Hexa.UI.Gallery/Views/Preferences.cs)
  use plain fields. Run with `--functions --styled` or `--jade`.
