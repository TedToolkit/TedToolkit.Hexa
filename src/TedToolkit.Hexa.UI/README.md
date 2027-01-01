# TedToolkit.Hexa.UI

Fluent controls for an existing Hexa.NET.ImGui context. The package targets
.NET 7, 8 and 9 and depends on Hexa.NET.ImGui and TedToolkit.Hexa.Raii.ImGui.
The optional stack-only binding overloads require .NET 9 or newer.
The application owns its window, event loop, fonts, styling and state.

```csharp
using TedToolkit.Hexa.UI;

static void DrawSettings(ref bool open, ref bool sync, Action save, Action showHelp)
{
    using var window = Ui.Window("Settings").Draw(ref open);
    using var child = window.Child().Draw();
    using var row = child.Row();
    row.CheckBox("Sync", ref sync);
    row.Spacer();
    row.Button("Save").Disabled(!sync).OnClick(save).OnRightClick(showHelp).Draw();
}
```

Call the method inside a frame. Hidden scopes skip controls and callbacks. The closing brace submits remaining controls once.
To collect a responsive group, call `row.Button(caption).OnClick(SaveAction).Draw()`
or `row.CheckBox(label).OnChange(SetEnabledAction).Draw(enabled)`. Handlers
run in registration order after the root submits. Use ordinary fields.
The optional Roslyn 5.0+ generator creates a cached `SaveAction` for
`[UiAction] void Save()` in a partial class, and `SetEnabledAction` for
`[UiAction] void SetEnabled(bool value)`. Static methods and explicit
state with a static lambda work without generated code.

`[UiAction] Task SaveAsync(CancellationToken token)` generates a reusable
`SaveAction`. Use `row.Button("Save").BusyText("Saving...").OnClick(SaveAction).Draw()`.
For manual caching use `new AsyncAction(SaveAsync)` for Task or
`AsyncAction.FromValueTask(SaveAsync)` for ValueTask. Inspect `IsRunning`, `IsCanceled` and
`Error`. A cancel button can reuse `SaveAction.CancelAction`.
See [functions and cells](https://github.com/TedToolkit/TedToolkit.Hexa/blob/development/docs/ui/functions.md).
Reusable `LayoutComponent` instances
can be added with `grid.Add(view)`. Each gets a stable identity and its
own automatically measured column. Keep handles in the current frame. Rows and nested layouts reuse lists on the
rendering thread. First use and capacity growth can allocate. Call
`LayoutStorage.Release()` when shutting down your host. Text edits can allocate
a new string.

## Streaming text

Draw an existing string with `window.WrappedText(snapshot)`. For deltas,
reuse a pre-sized `ArrayBufferWriter<byte>` from `System.Buffers` on the
UI thread. Append complete UTF-8 chunks with `reply.Write(utf8Delta)`
or encode a complete string chunk with
`Encoding.UTF8.GetBytes(delta.AsSpan(), reply)` from `System.Text`.
Call `window.WrappedText(reply.WrittenSpan)` each frame. Use
`window.Text(reply.WrittenSpan)` for unwrapped text.

Both methods borrow the span until the call returns. Supply valid UTF-8
without embedded NULs. Buffer incomplete characters between network reads.
Clear the writer between replies. Capacity growth can allocate.

## Naming and cost

- Enter a window with `Ui.Window("Settings").Size(800, 560).Draw(ref open)`
  or omit the close flag with `Draw()`. Enter its child with
  `window.Child().Border().Draw()`. Only Draw changes the active native scope.
- Open layouts directly with `using var grid = child.Grid(2).Gap(8);`.
- A layout handle shares state across copies. Create a new scope for
  each independent group. Finish leaf controls with `Draw()` or `Draw(ref value)`.
- Chain `OnClick` and `OnRightClick` in either order, then call `Draw()`.
  Direct buttons dispatch at `Draw()`. Layouts dispatch when the root closes.
  Roslyn 5.0+ diagnoses discarded event chains with HEXUI001 and offers a
  fix to append `.Draw()`. Keep returned builder values if you split the chain.
  Use `OnChange(handler).Draw(value)` for a checkbox, slider or text editor.
  HEXUI002 guards against lost tasks, HEXUI003 catches ignored configuration
  and HEXUI004 catches discarded grid cells. Draw through the returned cell.
- Pass an active window or child directly to a function accepting `Ui`.
  Pass `grid.Cell()` to a function accepting `Layout`.
- Use `Clicked()` or `Changed(ref value)` only when the next declaration needs
  the answer. This fixes the pending positions. Use callbacks to preserve
  source order for several buttons after a `Spacer()`.

Each position can keep up to four caption measurements. Reuse the same
string instances across frames and language switches. On a miss, button
and checkbox labels use advances from the active font even when the text
exceeds the 63-byte UTF-8 buffer. The full label always reaches ImGui.
Missing glyphs use native measurement on the current draw. Font and DPI
changes invalidate cached measurements.
Call `LayoutStorage.InvalidateTextMeasurements()` after editing glyph
advances or remapping glyphs in place. Call
`LayoutStorage.Release()` before destroying the context.

Use `VisibleRows` to clip long lists. See the
[measured cost against direct ImGui](https://github.com/TedToolkit/TedToolkit.Hexa/blob/development/README.md#cost-compared-with-direct-imgui)
for submission times, whole-frame times and allocation limits.

[API and examples](https://github.com/TedToolkit/TedToolkit.Hexa/blob/development/docs/ui/fluent.md) ·
[Grid, Wrap and Stack](https://github.com/TedToolkit/TedToolkit.Hexa/blob/development/docs/ui/composition.md) ·
[Source](https://github.com/TedToolkit/TedToolkit.Hexa) · MIT
