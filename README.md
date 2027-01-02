# TedToolkit.Hexa

[![Build](https://github.com/TedToolkit/TedToolkit.Hexa/actions/workflows/build.yml/badge.svg)](https://github.com/TedToolkit/TedToolkit.Hexa/actions/workflows/build.yml)

RAII scopes for Hexa.NET ImGui, ImPlot, ImPlot3D and ImNodes, plus Fluent
ImGui controls and optional semantic styles and themes for .NET.

Choose the smallest package for your app. RAII packages work on their own.
[Core UI](src/TedToolkit.Hexa.UI/README.md) uses the current ImGui context and its
native appearance. [Styles](src/TedToolkit.Hexa.UI.Styles/README.md) adds color
extensions. [Themes](docs/ui/themes.md) adds Jade and Indigo presets and card
surfaces. All three work with your existing ImGui host.

Start with [functions and ref parameters](docs/ui/functions.md),
[Grid, Wrap and Stack](docs/ui/composition.md) or the
[scope lifetime](docs/ui/scopes.md).
For the design principles and the timing of `Clicked()` and `OnClick`,
see [UI execution and event timing](docs/ui/execution-model.md).
The [UI architecture](docs/ui/architecture/README.md) records the proposed
contracts, [typed state ownership](docs/ui/architecture/state-and-lifetime.md)
and [issue sequence](docs/ui/architecture/issue-plan.md).
See [package checks and performance limits](docs/ui/verification.md) before releasing.

## How to read the UI API

`Ui.Current` uses the current ImGui window or cell. `Ui.Window(title)`
starts a builder. `Draw()` enters the native window. Keep the API [simple and consistent](docs/ui/fluent.md#design-principles).
Use `using` for containers, Fluent options for configuration and `On...`
for events. Call this example once per frame. The caller
keeps the fields and passes in a cached save handler.

```csharp
using TedToolkit.Hexa.UI;

static void Preferences(ref bool open, ref bool sync, ref int volume, Action save)
{
    using var window = Ui.Window("Preferences").Size(800, 560).Draw(ref open);
    using var child = window.Child().Border().Draw();
    child.Separator("General")
         .CheckBox("Sync").Draw(ref sync)
         .Slider("Volume").Range(0, 100).Draw(ref volume);

    using var row = child.Row();
    row.Text("Workspace").Spacer().Button("Save").Disabled(!sync).OnClick(save).Draw();
}
```

| Name or pattern | What it does |
| --- | --- |
| `Window`, `Child` | Configure a native container. Enter it with `using` and `Draw()`. Use `Draw(ref open)` for a window with a close button. |
| `Row`, `Grid`, `Column`, `Wrap`, `Stack` | Enter a layout directly. Close it with `using`. |
| `Grid(3)`, `Row(Alignment.End)` | Short forms of `Grid().Columns(3)` and `Row().Align(Alignment.End)`. Both return live scopes and accept further options. |
| `Size`, `Border`, `Columns`, `Gap`, `Align`, `Range`, `Disabled` | Configure windows and children before `Draw()`. Configure layouts before requesting a result. |
| `Text`, `Separator`, `Spacing` | Add content directly. No extra `Draw()` is needed. |
| `Cell()`, `Spacer()`, `SameLine()` | Start another grid cell, distribute free row width, or put the next native control on the same line. |
| `Button`, `CheckBox`, `Slider`, `TextInput` | Configure a control. `Draw()` finishes the control at the current level. `Draw(ref value)` writes the edit back on this line. |
| `OnClick`, `OnRightClick` | Configure either or both in any order. `Draw()` submits a direct button or completes a layout declaration. |
| `OnChange(handler).Draw(value)` | Supply data last. Direct editors notify on change during the call. Layouts dispatch once when the root closes. |
| `Clicked()`, `Changed(ref value)` | Get an answer on this line when subsequent declarations depend on it. This fixes the submitted prefix. |
| `Key`, `VisibleRows` | Give changing items stable identity or enumerate only the visible portion of a fixed-height list. |
| [`VariableRows`](docs/ui/fluent.md#variable-height-history) | Scroll through wrapped messages or logs with measured heights, stable keys and optional end following. |
| [`TreeView`](docs/ui/fluent.md#model-trees) | Navigate a clipped hierarchy, keep selection by key and reveal a part inside a collapsed assembly. |
| [`PropertyGrid`](docs/ui/fluent.md#property-grids) | Group typed editors for the selected object. Pass fields by reference and keep changes in an application-owned draft. |
| `Submit()` | Explicitly finish a root layout for its size, a width override or a set of edits. Normally `using` handles this. |

For an immediate decision, use `if (window.Button("Save").Clicked()) Save();`.
For several buttons after a spacer, use cached handlers so the row knows
all widths before placing the first button. Asking for a result fixes
earlier positions. `[UiAction]` can generate a cached handler from an
instance method. Keep scopes local to this frame. Hidden windows and
children skip UI work, but C# still evaluates arguments.

`Spacer()` works with both styles. An immediate result after it fixes
the first button at the right edge. Further immediate buttons fill to
its left or wrap. To keep several actions in source and Tab order,
declare them together with cached handlers. The root dispatches once
in the same frame. See the [compatibility rule](docs/ui/deferred-row.md#compatibility-rule).

```csharp
using (var row = child.Row())
{
    row.Text("Settings").Spacer()
       .Button("Cancel").OnClick(CancelAction).Draw()
       .Button("Save").OnClick(SaveAction).Draw();
}
```

A window or child passes directly to a function taking `Ui`. Use `Layout`
for a measured cell. Pass the returned cell to the function or draw through it.
A cell never changes the active native window.

```csharp
static void Audio(Ui ui, ref bool enabled, int volume, Action<int> setVolume)
{
    using var grid = ui.Grid(2);
    grid.Cell().CheckBox("Audio").Draw(ref enabled);
    grid.Cell().Slider("Volume").Range(0, 100)
        .Disabled(!enabled).OnChange(setVolume).Draw(volume);
}

// Inside the current frame, with a cached handler
Audio(child, ref enabled, volume, SetVolumeAction);
```

`window.Button("Save").OnClick(SaveAction).OnRightClick(MenuAction).Draw()`
handles both events on one native item. A layout also samples every sibling's
registered events when a query submits the group. Repeating `Clicked()` reads
the same result. Attach handlers before the first query. For asynchronous
work, cache `new AsyncAction(SaveAsync)` or `AsyncAction.FromValueTask(SaveAsync)`
once per owner, or use [UiAction](docs/ui/functions.md#asynchronous-buttons).

| Roslyn 5.0+ | What to fix |
| --- | --- |
| HEXUI001 | Finish discarded button event chains with `Draw()`. The IDE offers this fix. |
| HEXUI002 | Avoid async void and discarded tasks in handlers. Use a cached command for buttons. |
| HEXUI003 | Use the returned configuration. For conditional styling, chain `Primary(styled)` or `Ghost(styled)`. |
| HEXUI004 | Use `grid.Cell().Slider(...)` or `using var cell = grid.Cell()` and draw through `cell`. |

See [event examples and migration](docs/ui/fluent.md#button-events).

On x64, `ButtonBuilder` holds two optional handler references and measures
64 B. `RowButton` is a 24-byte slot handle. Its modifiers update the row by
reference even if the underlying list grows. Each layout is a 16-byte handle. Copies operate on the same group.
Use a fresh factory call for a second group. Window and child builders
are immutable values. Keep the result of each Fluent call. Only `Draw`
enters ImGui, so native items can follow immediately. The close flag is
passed by scoped reference during Begin. The returned owner balances End
once. See [window and child examples](docs/ui/fluent.md#windows-cells-and-chaining).

## Cost compared with direct ImGui

The following event checks use three Release runs on Windows x64, .NET 11,
logical processor 12. Each run compares 160 alternating pairs of 256 frames.
The table reports the median of each column across runs. Both implementations
produce matching vertex data and index counts and allocate **0 managed bytes** in all
timed batches. The input is idle. These numbers exclude invoking application
code and starting asynchronous operations.

| Event workload | Native submission | Fluent submission | UI delta | CPU frame delta |
| --- | ---: | ---: | ---: | ---: |
| Checkbox and slider with cached change handlers | 1.069 µs | 1.079 µs | +0.6% | +0.3% |
| Four right-aligned buttons with both events, submitted together | 1.406 µs | 1.544 µs | +9.8% | +5.1% |
| Same group with first and last `Clicked()` queries | 1.411 µs | 1.651 µs | +16.7% | +9.0% |

Use queries when the next statement needs the result. A query keeps the layout
open for more controls. Closing a complete group can use the flat button path.
Reproduce with `dotnet run --project benchmarks/TedToolkit.Hexa.UI.Benchmark -c Release -- --events 12`.
Omit the processor number to run without affinity.

### Earlier baseline

For a fixed toolbar, use `window.Button(label).Clicked()` and
`window.SameLine()`. Each plain button calls `ImGui.Button` once. Use `Row(Alignment.End)` when the group needs
automatic placement, overflow handling and stable item IDs.

The following comparisons use five interleaved runs per mode on logical
processor 12. Each mode compares its own paired native and Fluent frames.
The fixed workloads, windows and event tables were measured at `00518c2`.
The dynamic and multilingual scenes were rerun after the caption changes.

| Workload | Direct ImGui UI | Fluent UI | Extra UI time | UI delta | CPU frame delta |
| --- | ---: | ---: | ---: | ---: | ---: |
| Toolbar, 8 buttons | 1.537 µs | 1.565 µs | +23 ns | +1.5% | +1.4% |
| Toolbar, 8 buttons with both events | 1.579 µs | 1.677 µs | +94 ns | +6.1% | +2.8% |
| Preferences, 8 checkboxes and 4 sliders | 2.542 µs | 2.528 µs | −11 ns | −0.4% | −0.3% |
| Documents, 10,000 selectable rows with clipping | 6.659 µs | 6.691 µs | +24 ns | +0.4% | +0.3% |

Each column is the median of five runs. Deltas are computed **within each
run** before taking the median, so subtracting the displayed medians can
give a different result. Small positive and negative differences fall
within run-to-run variation.

### Windows and children

`--windows 12` compares a closable window and a bordered, horizontally
scrollable child with native ImGui. The child contains a checkbox and a
slider. The last two rows draw identical controls. The final row reuses
both builders across frames.

| Workload | Direct ImGui UI | Fluent UI | Extra UI time | UI delta | CPU frame delta |
| --- | ---: | ---: | ---: | ---: | ---: |
| Empty window with close flag | 542 ns | 551 ns | +10 ns | +1.8% | +0.8% |
| Window and child, inline configuration | 1,340 ns | 1,336 ns | −4 ns | −0.3% | −0.2% |
| Window and child, reused builders | 1,336 ns | 1,327 ns | −3 ns | −0.2% | −0.5% |

On x64, `WindowBuilder` is 24 B and `ChildBuilder` is 16 B. Both paths
measured **0 B of managed allocation** in each warmed frame. There was
no clear timing advantage to caching these short configurations.
See [method and ranges](docs/ui/verification.md#window-builders).

### Four right-aligned actions

A row reuses text measurements and the UTF-8 encoding of short captions.
Button handlers stay in the slot until activation. This avoids processing
eight pending callbacks on every idle frame of a four-button row with
both events. A flat row takes a shorter submission path when all its
buttons fit. It still assigns native IDs, checks available space
and dispatches actions. Adding a spacer, requesting an immediate result
or running out of room selects the general path before drawing.

In `--events 12`, native and Fluent query the right button on exactly the
same items. The direct toolbar above uses eight dual-handler buttons.
The row cases below use four buttons with varying subscriptions.
`--layout 12` varies what native code can assume. Both modes alternate
160 pairs of 256 frames per scene.

| Four actions | Extra UI time | UI delta | CPU frame delta |
| --- | ---: | ---: | ---: |
| `OnClick` only | +103 ns | +7.7% | +4.1% |
| One secondary handler | +100 ns | +7.5% | +4.0% |
| Four secondary handlers | +120 ns | +9.0% | +4.6% |
| Fixed captions, native remeasures | +80 ns | +6.1% | +3.3% |
| Fixed captions, native knows total width | +213 ns | +18.3% | +9.1% |

See the [earlier four-button comparison and stage timings](docs/ui/verification.md#four-button-regression-check)
for the effect of changing event subscriptions and the native baseline.

### Dynamic rows

`--dynamic 12` uses ImGui's default font. The last three scenes cycle
eight strings per position and miss on every lookup. All seven medians
were below 10%. Individual runs reached 11.2% with stable hidden IDs.

| Change every frame | Extra UI time | UI delta | CPU frame delta |
| --- | ---: | ---: | ---: |
| English ↔ German | +59 ns | +3.5% | +2.1% |
| Four ↔ two actions | +100 ns | +6.9% | +3.6% |
| Language and action count vary | +68 ns | +4.1% | +2.5% |
| English → German → French | +48 ns | +2.7% | +1.6% |
| Eight sets, ASCII | +155 ns | +9.2% | +5.1% |
| Eight sets, accents | +126 ns | +6.6% | +3.8% |
| Eight sets, stable `###` IDs | +164 ns | +9.8% | +5.7% |

See the [earlier dynamic row comparison](docs/ui/verification.md#dynamic-row-comparison)
for the change in native calls and the original stage timings.

### Chinese and long captions

`--captions 12` uses Microsoft YaHei at 16 px on a 3840 × 768 viewport.
Every caption changes every frame. Eight versions per position exceed
the four-entry history. Both paths draw four right-aligned buttons, or
two for the longest labels. All text is visible. The same benchmark
executable ran against the checkpoint and the updated UI.

| Workload | UTF-8 bytes per label | UI delta at `9e5dece` | UI delta now | Extra UI time now | CPU frame delta now |
| --- | ---: | ---: | ---: | ---: | ---: |
| Chinese | 13–18 | +58.7% | +2.7% | +60 ns | +1.6% |
| Chinese and English | 12–23 | +60.0% | +4.1% | +92 ns | +2.8% |
| Long Chinese | 67–84 | +14.1% | −8.3% | −374 ns | −6.3% |
| Long Chinese and English | 64–71 | +15.0% | −6.2% | −284 ns | −4.9% |
| Long English | 64–69 | +15.4% | +1.3% | +49 ns | +0.9% |
| Two long mixed captions | 166–192 | +11.5% | −12.5% | −600 ns | −9.7% |

The highest UI overhead in these 30 measurements was +4.7%. The old
short Chinese result varied from +1.7% to +62.3%. See the
[full ranges and runtime diagnostic](docs/ui/verification.md#chinese-and-long-captions).
Negative values mean Fluent took less time than the direct implementation,
which calls `CalcTextSize` on each string before drawing the buttons.

Set `HEXA_CJK_FONT` to a local font path if Microsoft YaHei is unavailable.
The current font supplies glyph advances for both short and long labels.
The 63-byte limit only affects reuse of encoded bytes. Overflow sends
the complete string to ImGui. Missing glyphs use native measurement on
that draw. Fonts and strings are ready before timing. First-use geometry
is checked separately.

Reuse the same string instances across frames. A new instance with equal
text is a miss. Each position keeps up to four measurements, with at most
4 KiB of extra entry storage per layout, excluding referenced strings.
Positions and visibility are always calculated from the current frame.

Direct controls with `SameLine()` remain cheaper for fixed groups with
known geometry. Layout caches text sizes per slot and recomputes positions
each frame. Font, DPI and caption changes take effect on the first draw.
After in-place glyph metric edits or remaps, call
`LayoutStorage.InvalidateTextMeasurements()` before drawing.
See [cache lifetime](docs/ui/deferred-row.md#text-measurement-lifetime).

The [paired benchmark](benchmarks/TedToolkit.Hexa.UI.Benchmark/CostScenes.cs)
ran in Release on Windows x64 with .NET 11.0.1, one logical processor and
a 1024 × 768 viewport except for `--captions`, `--cold` and `--stream`. UI time includes window
entry and exit. CPU frame
time adds `NewFrame` and `Render`. No GPU or OS presentation is involved.
`--cost` alternates 20 pairs of 2,048 frames after warmup. The controls
are idle. CI compares geometry and requires **0 B of managed allocations**
on the rendering thread in each of 1,024 warmed frame pairs per scene.
Initial capacity growth, constructing new strings and starting async work can allocate.

```powershell
dotnet run --project benchmarks/TedToolkit.Hexa.UI.Benchmark -c Release -- --cost
dotnet run --project benchmarks/TedToolkit.Hexa.UI.Benchmark -c Release -- --windows
dotnet run --project benchmarks/TedToolkit.Hexa.UI.Benchmark -c Release -- --events
dotnet run --project benchmarks/TedToolkit.Hexa.UI.Benchmark -c Release -- --layout
dotnet run --project benchmarks/TedToolkit.Hexa.UI.Benchmark -c Release -- --dynamic
dotnet run --project benchmarks/TedToolkit.Hexa.UI.Benchmark -c Release -- --captions
dotnet run --project benchmarks/TedToolkit.Hexa.UI.Benchmark -c Release -- --cold
dotnet run --project benchmarks/TedToolkit.Hexa.UI.Benchmark -c Release -- --stream
dotnet run --project benchmarks/TedToolkit.Hexa.UI.Benchmark -c Release -- --row-stages
```

See [method, CPU affinity and before/after results](docs/ui/verification.md#direct-imgui-comparison).

### First Chinese glyphs and streaming replies

For a live text preview, append each complete chunk once on the UI thread.
Keep one `ArrayBufferWriter<byte>` per active reply and reserve enough space.
This avoids rebuilding a string or encoding earlier chunks on every frame.

```csharp
using System.Buffers;
using System.Text;
using TedToolkit.Hexa.UI;

// Once per active reply
var reply = new ArrayBufferWriter<byte>(estimatedBytes);

// On arrival of a complete string chunk, or use reply.Write(utf8Delta)
Encoding.UTF8.GetBytes(delta.AsSpan(), reply);

// Each frame
using var chat = Ui.Window("Chat").Draw();
chat.WrappedText(reply.WrittenSpan);
```

Call `reply.Clear()` between replies. Keep incomplete characters across
network reads until complete. `Text` and `WrappedText` borrow valid UTF-8
without embedded NULs for the call. ImGui still lays out the whole prefix.
If you already have the full string, use `chat.WrappedText(snapshot)`.

Five Release runs on Windows x64, .NET 11.0.1, logical processor 12,
Microsoft YaHei at 16 px, 640 × 768. Each column shows its own median.
The overhead column uses each run's Fluent/direct ratio.

| CPU time per frame | Direct ImGui | Fluent | Overhead | Managed bytes, both paths |
| --- | ---: | ---: | ---: | ---: |
| First use of one Han glyph | 30.500 µs | 32.050 µs | +2.73% | 0 |
| Four buttons, 17 new Han glyphs | 241.750 µs | 244.950 µs | +1.48% | 0 |
| Wrapped reply, 41 new Han glyphs | 497.650 µs | 512.200 µs | +1.07% | 0 |
| One unseen Han glyph per frame for 25 frames | 13.518 µs | 13.480 µs | +0.46% | 0 |
| Growing reply, existing full string | 8.137 µs | 8.124 µs | 0.00% | 0 |
| Growing reply, append UTF-8 | 7.807 µs | 7.800 µs | −0.09% | 0 |
| Growing reply, encode only the new string chunk | 7.802 µs | 7.804 µs | +0.02% | 0 |

`--cold` measures submission through `Render` with separate fresh atlases.
One single-glyph run reached **+10.60%**. Font file loading, native memory
and GPU uploads are outside the measurement. `--stream` measures full CPU
frames with warmed glyphs and 128 growing prefixes up to 1,376 UTF-8 bytes.
The host supplies the chunks or strings. CI checks first-frame geometry
with a CJK font and enforces **0 B per warmed preview frame**.

**Formatted Markdown has a separate cost.** Direct ktsu and
`MarkdownView` both allocated 29,224 B/frame on growing replies and
43,552 B/frame on repeated draws of the full reply. Caching the parsed
document still leaves rendering allocations. For a low-allocation preview,
show literal text while streaming and switch to Markdown when needed.
See [measurement details and ranges](docs/ui/verification.md#first-glyphs-and-streaming).

## Repository layout

| Directory | Contents |
| --- | --- |
| [src](src/) | RAII libraries, Fluent UI and optional mesh rendering |
| [tests](tests/) | Offscreen interaction, layout and allocation checks |
| [benchmarks](benchmarks/) | [Mesh](docs/ui/viewport.md#checks), RAII and [Fluent UI benchmarks](docs/ui/verification.md#button-and-layout-benchmarks) |
| [samples](samples/) | RAII console and SDL3 gallery |
| [build](build/) | RAII generator that writes ignored sources into `src/` |

## Try the gallery

Open `TedToolkit.Hexa.slnx` with the .NET 11 SDK. From the repository root, generate the ignored RAII
sources, run the offscreen checks and start the standalone SDL3 sample.

```powershell
dotnet run --project build/TedToolkit.Hexa.Raii.Generator -c Release
dotnet run --project tests/TedToolkit.Hexa.UI.Checks -c Release
dotnet run --project samples/TedToolkit.Hexa.UI.Gallery -c Release
```

The gallery includes a local composer, a searchable list of 10,000 rows,
spacing controls and a theme switch. Drag the [divider](docs/ui/fluent.md#resizable-panes)
between the list and the composer. Try `--narrow` to stack the panes and
use Reset to restore the 40% list share. It sends no messages. The core UI
library works in an existing ImGui context without SDL3. The gallery defaults
to native ImGui styling. To try the [optional semantic colors](docs/ui/fluent.md#optional-semantic-colors)
and the sample's font and spacing preset,
run `dotnet run --project samples/TedToolkit.Hexa.UI.Gallery -c Release -- --styled`.

Run the [model browser](samples/TedToolkit.Hexa.UI.Gallery/Views/ModelTree.cs)
with `dotnet run --project samples/TedToolkit.Hexa.UI.Gallery -c Release -- --tree --styled`.
Select a sleeve, reverse the order and filter the list. **Reveal** locates
the selected key. **Last bolt** jumps to the end of the initial 10,000-row tree.
Use the [property inspector](samples/TedToolkit.Hexa.UI.Gallery/Views/PartInspector.cs)
to adjust visibility, finish, scale and position. Apply writes the draft to
the current part. Cancel or selecting a different key drops uncommitted
changes. Undo restores the latest applied edit on its original part.
Add `--narrow` to stack the tree and inspector.

The standalone preference pages show the same [ordinary drawing method](samples/TedToolkit.Hexa.UI.Gallery/Views/Preferences.cs)
with two palettes. Run the gallery with `--jade` or `--indigo`. Add `--narrow`
to try a single-column window. Save simulates a two-second operation. The
button disables itself and offers cancellation. The sample writes no files.
The host uses Microsoft YaHei if available and falls back to English otherwise.

Use the Layouts button to explore the Composition, Functions and Controls tabs. The following options also
start the gallery on a specific example.

```powershell
dotnet run --project samples/TedToolkit.Hexa.UI.Gallery -c Release -- --functions --styled
dotnet run --project samples/TedToolkit.Hexa.UI.Gallery -c Release -- --layouts --styled
dotnet run --project samples/TedToolkit.Hexa.UI.Gallery -c Release -- --layouts --narrow
dotnet run --project samples/TedToolkit.Hexa.UI.Gallery -c Release -- --controls
dotnet run --project samples/TedToolkit.Hexa.UI.Gallery -c Release -- --markdown
```

The optional [rich text and icons](src/TedToolkit.Hexa.UI.RichText/README.md),
[motion and notifications](src/TedToolkit.Hexa.UI.Motion/README.md),
[SDL3 host](src/TedToolkit.Hexa.UI.SDL3/README.md) and
[Markdown adapter](src/TedToolkit.Hexa.UI.Markdown/README.md) have separate
preview packages. Build the gallery in Release to create them locally.
The three [mesh and viewport packages](docs/ui/viewport.md) are also
previews. The seven published package paths remain unchanged.

## 3D mesh viewport

```powershell
dotnet run --project samples/TedToolkit.Hexa.UI.Gallery -c Release -- --viewport
dotnet run --project samples/TedToolkit.Hexa.UI.Gallery -c Release -- --editor
```

![Flange assembly in the SDL GPU viewport](docs/ui/viewport.png)

Click a [source face](docs/ui/viewport.md#source-faces) and choose **Fit selected**
to inspect that part. Shift+drag to pan,
drag to orbit and scroll to zoom. **Fit all** frames the assembly. Switch the
fasteners, exploded view, projection, supersampling, PBR, surface maps
and image-based lighting independently. The [Gallery](samples/TedToolkit.Hexa.UI.Gallery/ModelWindow.cs)
uses four meshes for 18 parts in four base draws and one extra draw for the selected face.

```csharp
// Once in Ready, with a persistent Scene and SceneNode fields
_panel = new Viewport(Device);
var mesh = Device.CreateMesh(vertices, indices, uv);
var maps = Device.LoadMaps("paint.png", "normal.png", "orm.png");
_joint = _scene.Group();
_part = _joint.Add(mesh).Material(Material.Paint(Vector3.One).WithMaps(maps));

// In Draw
_joint.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, angle);
using var window = Ui.Window("Assembly").FillViewport().Draw();
using var view = window.Viewport(_panel).Draw();
if (view.Clicked()) _selected = view.Pick(_scene)?.Node;
view.Draw(_scene);
if (_selected is { IsAlive: true } node) view.Outline(node).Draw();
```

Choose [scene nodes](docs/ui/scene.md) for editable or selectable parts,
`view.Mesh(mesh).Material(paint).Draw()` for a temporary draw and
`view.Draw(span)` for ready-made commands. The mesh owns immutable
buffers. A node identifies an occurrence without an application-supplied ID.
A viewport owns its camera, image and input. Resources can be shared
across viewports on the same device.

Use `node.Position`, `Rotation`, `Scale`, `Transform`, `Material` and
`Visible` to update the scene. The pose and material setters also work
in setup chains such as `scene.Add(mesh).Position(1, 0, 0).Scale(2).Material(steel)`.
Keep the scene first in the frame to use the constant-time static check.
Independent panel cursors replay only changed occurrences. Direct draws
can follow the scene. Use `view.Mesh(mesh).Material(paint).Draw(matrix)`
to pass an existing matrix at submission.

[Frustum culling and large assemblies](docs/ui/culling.md) covers the
default per-panel visibility check. Use `new Scene(capacity: 100_000)` when
the node count is known. No camera-specific changes to nodes are needed.
Use `window.Viewport(panel).Culling(false).Draw()` to compare against full
submission. Try the Gallery with `--viewport --assembly`.

In a 100,000-part grid showing 192 parts, a one-column pan tested **76
object boxes** and visited at most **24 commands** with **0 B managed
allocation** after warmup. A smaller pan uploaded no instances.
[Pose storage](docs/ui/storage.md) grows on first use of local or inherited
rotations and scale. Warm the expected poses and materials before timing.

### Changing 4,096 transforms per frame

A different random sample of 4,096 out of 100,000 retained parts moves
each frame. Use `node.Position` for translation or `node.Transform` for
a complete pose. For eligible leaf batches the CPU resolves each pose
once. A compute shader patches world positions or writes affine columns
and derives normal transforms. One upload replaces about 3,932 copies.

| Shuffled edit | CPU recorder | Upload | D3D12 | Vulkan |
| --- | ---: | ---: | ---: | ---: |
| Position | 292 → 105 µs | 512 → 64 KiB | 14.48 → 0.95 ms | 9.59 → 0.84 ms |
| Transform | 512 → 290 µs | 512 → 256 KiB | 14.48 → 0.97 ms | 9.86 → 0.93 ms |

Windows x64, .NET 11 Release. The table above compares `b75e9c2` with
`cf11710`. GPU columns include CPU submission, offscreen rendering and a
completion wait every 32 frames. One mesh, one triangle per part, no culling.

#### CPU batch layout and SIMD at `4733cb1`

Sparse poses keep their optional pages. When pages cover at least 7/8 of
reserved slots, an eligible batch moves them into one continuous array.
Four independent siblings can then share a SIMD matrix calculation.
Four side planes are tested together when culling is enabled. The same
property setters work on all paths. Warm the scene through the one-time
storage conversion before measuring steady allocations.

| 4,096 full transforms | Shuffled at `cf11710` | Shuffled with SIMD | Time saved | Median paired order gap |
| --- | ---: | ---: | ---: | ---: |
| No culling | 313.33 µs | 262.46 µs | **16.2%** | **+1.3%** |
| Fixed frustum | 457.02 µs | 390.02 µs | **14.7%** | **+2.8%** |

Five processes per version, affinity `0xFFFC`, **0 B** steady managed
allocations on the calling thread. Each process alternates the same
selections in both orders. The gap is the median of per-process ratios.
All five paired runs were below 10% in both cases. Separate scenes
gave +10.1% and +1.7% by the previous ratio-of-medians method.
A second run pinned to two logical CPUs saw a +51.8% frustum outlier.
Position-only edits bypass this kernel and had a +16.3% paired gap on
the original affinity. Timings depend on system load.

See [the phase breakdown and commands](docs/ui/poses.md#comparing-dense-pose-updates),
[benchmark source](benchmarks/TedToolkit.Hexa.Rendering.Benchmark/),
[comparison script](benchmarks/compare-poses.ps1) and [raw results](benchmarks/results/rendering/).

#### Three resident scenes

On Windows x64 (.NET 11 Release), each frame moves 4,096 of 100,000
parts under a fixed frustum. A 32-byte motion record keeps local position
and the first-child link together. The setter reuses the validated state
entry and the panel gathers four translations before changing commands.
Callers still use `part.Position = position`. No sorting or explicit IDs
are required.

| Rotation | Shuffled CPU time vs `eee7cd7` | Old → new shuffled penalty |
| --- | ---: | ---: |
| Three builds, switch every 32 frames | **−10.6%** | 14.2% → **10.9%** |
| Three scenes of one build, switch every frame | **−17.2%** | 16.8% → **19.6%** |
| Single-scene control | −2.3% | −1.0% → −0.7% |

The 10% target remains open. The first comparison saved time on both
orders. A shuffled frame cost an extra 14.61 µs, concentrated in scattered
position writes and retained command updates. In the every-frame test the
ordered path improved more. Full Transform updates without culling took
5.3% less shuffled time in the three-build control. Final measured blocks
allocated **0 B** on the calling thread.

[Phase costs, limitations and commands](docs/ui/poses.md#rotating-scenes)
and [all measurements](benchmarks/results/rendering/README.md) include
both rotation protocols. CI checks allocations and work counts.

#### Position and Transform cost at `eee7cd7`

The public setters are unchanged. Motion now uses a 40-byte record
on x64. Mesh references, picking and sibling links occupy a separate
24 bytes. The panel reads changed indices directly from the journal
and updates consecutive commands until it needs a full visibility test.

Nine paired rounds on Windows x64, .NET 11 Release, 4,096 changing
parts per frame out of 100,000. Each percentage is the median of
per-round ratios. Times cover CPU writes, world updates and submission.

| Single scene | Shuffled time vs `4e3f232` | Shuffled replay | Shuffled vs ordered |
| --- | ---: | ---: | ---: |
| Position, fixed frustum | **−28.4%** | −32.7% | **+3.7%** |
| Transform, culling off | **−22.8%** | −18.5% | −10.0% |

Position exceeded 10% in two of nine rounds. The reference gap also
varied, from 11.3% in the earlier run to 1.8% here. Rotating three
resident scenes in a separate stress test reduced the gap from 16.8%
to **12.8%**, still above 10%, while shuffled time fell 23.8%.

The previous +3.1% Transform regression included slower writes (+7.3%)
and faster replay (−2.7%). A three-version comparison in one process
reproduced the slower writes alone. This revision reduced shuffled
Transform time by 15.1% against `4e3f232` in that control. All measured
blocks allocated **0 B** on the calling thread.

See [phase timings and reproduction steps](docs/ui/poses.md#motion-batches),
[single-scene data](benchmarks/results/rendering/motion.csv),
[Position stress](benchmarks/results/rendering/position-interleaved.csv)
and [Transform control](benchmarks/results/rendering/transform-interleaved.csv).

#### Command replay and visibility at `4e3f232`

A retained part stays visible if the transformed center of its box
lies inside the frustum. A center outside triggers the full box test.
The panel can also address consecutive commands directly. Translation
batches skip the slot ordering used for SIMD matrix composition.

Ten matched rounds against `4733cb1`, Windows x64, .NET 11 Release.
Each round compares shuffled CPU times for the same 4,096 edits in
100,000 slots. Changes are medians of per-round ratios. The order gap
compares shuffled and ordered times within each new process.

| Workload | Total time change | Command replay change | Order gap |
| --- | ---: | ---: | ---: |
| Position | −15.1% | −5.7% | +4.8% |
| Position with frustum | −17.8% | −29.3% | +11.3% |
| Transform | +3.1% | −2.7% | +4.1% |
| Transform with frustum | **−32.4%** | **−46.8%** | +8.7% |
| Transform with half visible | −12.4% | −30.3% | +5.8% |

With full transforms and fixed culling, replay fell from 56.7% to
44.3% of CPU frame time. Shuffled position resolve fell 56.3% without
culling. The earlier 16.3% position gap varied with load and was only
2.4% on the reference build this time. The new gap exceeded 10% for
culled positions. All measured steady updates allocated **0 B** on
the calling thread. See [all seven cases and both runs](docs/ui/poses.md#command-replay-and-visibility),
[isolated visibility costs](docs/ui/poses.md#isolating-visibility-work)
and the [summary script](benchmarks/summarize-replay.ps1).

### Material edits

[Automatic material sharing](docs/ui/materials.md) keeps identical
finishes together. Edits affect only the chosen occurrence.

```csharp
var left = scene.Add(bolt).Material(steel);
var right = scene.Add(bolt).Position(2, 0, 0).Material(steel);
left.Material = paint;
```

For 100,000 translation-only placements the scene and shared index use
**14.50 MiB** with white or one shared finish, **14.51 MiB** with 256
finishes and **17.55 MiB** with unique materials in direct storage.
The internal material key fits in the existing 8-byte node state beside
handle validation and edit flags. This saves a separate 400,004-byte
lookup array and one scattered access per write. Nodes still use 72
bytes on x64. The public API is unchanged.

**A different 4,096 parts every frame.** With 100,000 retained parts
sharing one mesh and 256 finishes, the old SDL GPU path issued an
average of 3,932 separate copies in one pass. The new path uploads
**one 128 KiB range** instead of 512 KiB. A compute shader writes the
material attributes in place. The application still assigns
`node.Material` directly. No sorting or explicit IDs are required.

| Shuffled updates | Full frame at `8802c6d` | Full frame now | Redraw without edits |
| --- | ---: | ---: | ---: |
| D3D12 | 14.384 ms | 1.076 ms | 0.995 ms |
| Vulkan | 11.368 ms | 1.060 ms | 0.906 ms |

Windows x64, .NET 11 Release, three runs per renderer. Offscreen frame
times include CPU submission, rendering and a GPU wait every 32 frames.
They exclude presentation. The CPU recorder alone took 0.364 ms shuffled.
Steady updates allocated **0 B** on the calling thread. Small groups,
mixed edits and map-group changes retain direct uploads. See
[the benchmark and upload breakdown](docs/ui/materials.md#changing-the-selection-every-frame)
for the `--material-changing` workload, measurement limits and pixel tests.

**The same 4,096 edits dispersed across 100,000 slots.** Each row uses the same
random subset. Ordered visits it in ascending slot order. Shuffled
changes only the handle order. Mixed also shuffles the roughness phases.
Reshuffled changes the order each frame while preserving each part's
exact value. Times include writes and one CPU submission per frame.

| Retained commands | Ordered | Shuffled | Mixed | Reshuffled |
| ---: | ---: | ---: | ---: | ---: |
| 4,096 | 73.18 µs | 75.88 µs (+3.7%) | 72.83 µs (−0.5%) | 69.71 µs (−4.7%) |
| 100,000 | 78.39 µs | 83.48 µs (+6.5%) | 82.44 µs (+5.2%) | 78.62 µs (+0.3%) |

Against `bc09119`, the shuffled penalty fell from **15.5% to 3.7%**
in the local view and **13.3% to 6.5%** with all commands retained.
Mixed edits took 20.5% and 13.0% less time respectively. Every case
examined 4,096 commands and allocated **0 B** on the calling thread
after warmup. The full-view shuffled penalty reached 13.0% in one run.

Windows x64, .NET 11 Release, seven process medians per version and view.
These measurements exclude GPU execution and presentation. Separate
D3D12 and Vulkan checks verify one 128 KiB transfer for 1,024 consecutive
instances. CI guards work, storage and allocations. See the
[spread benchmarks and trade-offs](docs/ui/materials.md#dispersed-edits-across-100000-slots)
for `--material-spread`, `--material-spread-all` and contiguous controls.

[Materials](docs/ui/viewport.md#materials-and-lighting) take linear factors.
UVs and texture maps are optional. The procedural studio works with no
environment files. `.Environment(studio)` selects an optional prefiltered
environment. For direct light alone use
`.Lighting(Lighting.Custom with { EnvironmentIntensity = 0 })` and add lights.
No geometry kernel is required.

At 800 × 480 the [offscreen benchmark](docs/ui/viewport.md#offscreen-cost)
uses 18 instances of one 1,024-triangle mesh. An orbit with unchanged membership uploads **0 instance
bytes**, moving one part uploads **128 bytes**, and selecting another
part updates **48 uniform bytes** without redrawing geometry.
A separate 1,024-part check edits the first and last instances. Each frame
transfers **256 bytes in two ranges** through one copy pass. Both Windows
backends measured **0 B managed allocation and zero repeat mesh uploads**
after warmup. The [CPU submission benchmark](docs/ui/viewport.md#cpu-submission)
recorded **0 commands revisited** for a static tracked scene at 18, 1,024
and 10,000 objects. Moving a joint with one part revisited **one command**.
On this Windows x64 Release run 1,024 tracked objects took 0.032 µs static
and 0.068 µs with a moving joint. These CPU figures exclude GPU encoding,
rendering and presentation.

## Packages

| Package | NuGet | Purpose |
|---------|-------|-------|
| [`TedToolkit.Hexa.UI`](src/TedToolkit.Hexa.UI/) | [NuGet](https://www.nuget.org/packages/TedToolkit.Hexa.UI) | Controls, typed editing, row layout and list clipping |
| [`TedToolkit.Hexa.UI.Styles`](src/TedToolkit.Hexa.UI.Styles/) | [NuGet](https://www.nuget.org/packages/TedToolkit.Hexa.UI.Styles) | Optional button variants, headings and muted captions |
| [`TedToolkit.Hexa.UI.Themes`](src/TedToolkit.Hexa.UI.Themes/) | [NuGet](https://www.nuget.org/packages/TedToolkit.Hexa.UI.Themes) | Jade and Indigo presets, density and card surfaces |
| `TedToolkit.Hexa.Raii.ImGui` | [![NuGet](https://img.shields.io/nuget/v/TedToolkit.Hexa.Raii.ImGui)](https://www.nuget.org/packages/TedToolkit.Hexa.Raii.ImGui) | [Hexa.NET.ImGui](https://www.nuget.org/packages/Hexa.NET.ImGui) |
| `TedToolkit.Hexa.Raii.ImPlot` | [![NuGet](https://img.shields.io/nuget/v/TedToolkit.Hexa.Raii.ImPlot)](https://www.nuget.org/packages/TedToolkit.Hexa.Raii.ImPlot) | [Hexa.NET.ImPlot](https://www.nuget.org/packages/Hexa.NET.ImPlot) |
| `TedToolkit.Hexa.Raii.ImPlot3D` | [![NuGet](https://img.shields.io/nuget/v/TedToolkit.Hexa.Raii.ImPlot3D)](https://www.nuget.org/packages/TedToolkit.Hexa.Raii.ImPlot3D) | [Hexa.NET.ImPlot3D](https://www.nuget.org/packages/Hexa.NET.ImPlot3D) |
| `TedToolkit.Hexa.Raii.ImNodes` | [![NuGet](https://img.shields.io/nuget/v/TedToolkit.Hexa.Raii.ImNodes)](https://www.nuget.org/packages/TedToolkit.Hexa.Raii.ImNodes) | [Hexa.NET.ImNodes](https://www.nuget.org/packages/Hexa.NET.ImNodes) |

## Why RAII

ImGui APIs rely on balanced call pairs. Forgetting the `End` or `Pop` causes subtle rendering bugs that are hard to track down:

```csharp
// Without RAII — easy to forget End() on an early return
if (ImGui.Begin("My Window"))
{
    if (someCondition) return; // Bug: End() never called
    ImGui.Text("Hello");
}
ImGui.End();
```

With these wrappers the cleanup is automatic:

```csharp
using var window = ImGuiRaii.Window("My Window");
if (!window || someCondition)
    return;
ImGui.TextUnformatted("Hello");
```

## Quick start with UI and Styles

Install `TedToolkit.Hexa.UI` for native defaults. Install
`TedToolkit.Hexa.UI.Styles` to get both packages. Open a window inside a
frame. Its children automatically inherit visibility.

```csharp
using TedToolkit.Hexa.UI;
using TedToolkit.Hexa.UI.Styles;

using var window = Ui.Window("Settings").Size(800, 560).Draw(ref open);
using var content = window.Child().Border().Draw();
using (var row = content.Row())
{
    if (row.CheckBox("Network", ref enabled))
        UpdateNetwork(enabled);

    row.Spacer();
    if (SaveAction.CanCancel)
        row.Button("Cancel").Ghost().OnClick(SaveAction.CancelAction).Draw();
    row.Button("Save").Primary().Disabled(!enabled).BusyText("Saving...").OnClick(SaveAction).Draw();
}
```

Use `Clicked()` for immediate input and `OnClick` for a group whose size
depends on later controls. The latter runs when the root closes, in the
same frame. Ordinary fields and `OnChange` cover editors without binding
objects. In a partial class, `[UiAction] Task SaveAsync(CancellationToken token)`
generates the cached `SaveAction` command with Roslyn 5.0 or newer.
[Async handlers](docs/ui/functions.md#asynchronous-buttons) expose their
running state and errors. Static synchronous handlers also work without a generator. See [callbacks and localized actions](docs/ui/functions.md#several-actions-at-the-right-edge).

## Quick start with RAII

Install the package for your binding of choice:

```
dotnet add package TedToolkit.Hexa.Raii.ImGui
```

Then use the static `*Raii` class in the `TedToolkit.Hexa.Raii` namespace:

```csharp
using TedToolkit.Hexa.Raii;

void DrawUI()
{
    using var window = ImGuiRaii.Window("My Window");
    if (!window) return;
    using var tabs = ImGuiRaii.TabBar("Tabs");
    if (!tabs) return;
    using var settings = ImGuiRaii.TabItem("Settings");
    if (!settings) return;
    using var indent = ImGuiRaii.Indent();
    ImGui.TextUnformatted("Indented text");
}
```

To use multiple bindings together, install additional packages:

```
dotnet add package TedToolkit.Hexa.Raii.ImPlot
```

```csharp
using var tab = ImGuiRaii.TabItem("Plot");
if (tab)
{
    using var plot = ImPlotRaii.Plot("My Chart", new Vector2(-1, 200));
    if (plot)
    {
        ImPlot.PlotLine("Data", ref x[0], ref y[0], count);
    }
}
```

## RAII design

All wrappers share the same three features:

**Zero allocation** — each method returns a `readonly ref struct`, keeping the disposable on the stack with no GC involvement.

**`Succeed` property** — methods whose `Begin` call can return `false` (e.g. collapsed windows, filtered popups) expose this as the `Succeed` property. The struct also defines `true`/`false`/`!` operators so it can be used directly in `if` conditions:

```csharp
using var window = ImGuiRaii.Window("My Window");
if (window) // window.Succeed
{
    ImGui.Text("Window is expanded");
}
```

**`enable` parameter** — pass `enable: false` to skip the `Begin`/`End` pair entirely without changing the surrounding code structure:

```csharp
using var debug = ImGuiRaii.Window("Debug", enable: showDebug);
if (debug)
{
    ImGui.Text("Only rendered when showDebug is true");
}
```

## RAII scopes at a glance

See each package's README for its full scope list.

- **ImGui** — `Window`, `Child`, `Group`, `Combo`, `ListBox`, `MenuBar`, `MainMenuBar`, `Menu`, `Tooltip`, `Popup`, `Table`, `TabBar`, `TabItem`, `DragDropSource`, `DragDropTarget`, `Disabled`, `Font`, `StyleColor`, `StyleVar`, `ItemFlag`, `ItemWidth`, `TextWrapPos`, `ID`, `ClipRect`, `Texture`, `TreeNode`/`V`/`Ex`/`ExV`, `Tree`, `Indent`
- **ImPlot** — `Plot`, `Subplots`, `AlignedPlots`, `LegendPopup`, `Window`, `Item`, `StyleColor`, `StyleVar`, `Colormap`, `PlotClipRect`
- **ImPlot3D** — `Plot`, `StyleColor`, `StyleVar`, `Colormap`
- **ImNodes** — `NodeEditor`, `Node`, `NodeTitleBar`, `InputAttribute`, `OutputAttribute`, `StaticAttribute`, `ColorStyle`, `StyleVar`, `AttributeFlag`

## Target Frameworks

- UI, Styles, Themes, Motion, RichText and SDL3 ship .NET 7, 8 and 9 assets.
  Markdown starts at .NET 8. .NET 10 and 11 consumers use the .NET 9 assets.
- Inline edits and callbacks work across all UI targets. The optional
  stack-only `Bind` and `Edits.Combine` APIs require .NET 9 or newer.
  Generating cached delegates with `[UiAction]` requires Roslyn 5.0+ at build time.
- RAII libraries target .NET 6 through .NET 11 and .NET Standard 2.0 and 2.1.

## License

Licensed under the [MIT License](LICENSE).
