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
See [package checks and performance limits](docs/ui/verification.md) before releasing.

## How to read the UI API

`Ui.Current` uses the current ImGui window or cell. `Ui.Window(title)`
configures a new window. Call this example once per frame. The caller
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

    using var row = child.Row().Draw();
    row.Text("Workspace").Spacer().Button("Save").Disabled(!sync).OnClick(save);
}
```

| Name or pattern | What it does |
| --- | --- |
| `Window`, `Child`, `Row`, `Grid`, `Column`, `Wrap`, `Stack` | Start configuring a container. Its `Draw()` enters a scope. Use `using` to close it. |
| `Grid(3)`, `Row(Alignment.End)` | Short forms of `Grid().Columns(3)` and `Row().Align(Alignment.End)`. Both return the same builders and accept further options. |
| `Size`, `Border`, `Columns`, `Gap`, `Align`, `Range`, `Disabled` | Set options before drawing. Keep the returned builder or continue the chain. |
| `Text`, `Separator`, `Spacing` | Add content directly. No extra `Draw()` is needed. |
| `Cell()`, `Spacer()`, `SameLine()` | Start another grid cell, distribute free row width, or put the next native control on the same line. |
| `Button`, `CheckBox`, `Slider`, `TextInput` | Configure a control. `Draw()` finishes the control at the current level. `Draw(ref value)` writes the edit back on this line. |
| `Clicked()`, `Changed(ref value)`, `Response()` | Request a result now. Pick one terminal call. Use `Response()` for details such as hover, focus or bounds. |
| `CaptureResponse()` | Ask a measured button to save its full native state without closing the group. Read its `Response` property after submission. |
| `OnClick`, `OnChange` | Register an action. Direct buttons run it on activation. A measured layout dispatches handlers in order after root submission in this frame. |
| `Key`, `VisibleRows` | Give changing items stable identity or enumerate only the visible portion of a fixed-height list. |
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
using (var row = child.Row().Draw())
{
    row.Text("Settings").Spacer()
       .Button("Cancel").OnClick(CancelAction)
       .Button("Save").OnClick(SaveAction);
}
```

Measured buttons keep clicks and layout bounds by default. For hover,
focus, right clicks or exact native bounds, use `var r = row.Button("Save").Response();`
and test `r.Clicked`. If you need details after the row closes, opt in with
`row.Button("Save").CaptureResponse()` before submission. Reading an
uncaptured full response after `Clicked()` or disposal now throws.
See [button results on demand](docs/ui/fluent.md#button-results-on-demand).

## Cost compared with direct ImGui

For a fixed toolbar, use `window.Button(label).Clicked()` and
`window.SameLine()`. Each plain button calls `ImGui.Button` once. Avoiding
a full `Response()` saves six item queries per enabled button, or 48 across
this toolbar. Use `Row(Alignment.End).Draw()` when the group needs
automatic placement, overflow handling and stable item IDs.

The direct control measurements below are from `bbea3f5`. This update
changes the measured layout path covered separately below.

| Workload | Direct ImGui UI | Fluent UI | Extra UI time | UI delta | CPU frame delta |
| --- | ---: | ---: | ---: | ---: | ---: |
| Toolbar, 8 buttons | 2.014 µs | 2.011 µs | +26 ns | +1.3% | −0.1% |
| Preferences, 8 checkboxes and 4 sliders | 3.388 µs | 3.326 µs | −31 ns | −1.0% | −0.4% |
| Documents, 10,000 selectable rows with clipping | 8.983 µs | 8.968 µs | −24 ns | −0.3% | −1.2% |

Each column is the median of five runs. Deltas are computed **within each
run** before taking the median, so subtracting the displayed medians can
give a different result. Small positive and negative differences fall
within run-to-run variation.

### Four right-aligned actions

A row reuses text measurements and takes a shorter submission path when
all its buttons fit. It still assigns native IDs, checks available space
and dispatches actions. Adding a spacer, requesting an immediate result
or running out of room selects the general path before drawing.

Five interleaved runs per build of `--responses 12` used the same executable
and a click-only native baseline that measures the labels each frame.
The median extra submission time fell from **592 ns to 314 ns per row**.

| Four enabled buttons | UI delta | CPU frame delta |
| --- | ---: | ---: |
| Previous default (`0c14b8a`) | +34.6% | +17.9% |
| `OnClick`, default | **+18.9%** | **+10.1%** |
| One `CaptureResponse()` | +21.2% | +11.0% |
| Four `CaptureResponse()` calls | +26.3% | +13.6% |

Five separate runs of `--layout 12` vary what the native code can assume.
Both modes alternate 160 pairs of 256 frames per scene.

| Layout comparison | Extra UI time | UI delta | CPU frame delta |
| --- | ---: | ---: | ---: |
| Fixed captions, native remeasures | +302 ns | +18.2% | +9.8% |
| Fixed captions, native knows total width | +456 ns | +30.5% | +15.9% |
| Switch English and German every frame | +438 ns | +24.9% | +13.5% |
| Alternate two and four actions | +355 ns | +24.1% | +12.2% |

Direct controls with `SameLine()` remain cheaper for fixed groups with
known geometry. Layout caches text sizes per slot and recomputes positions
each frame. Font, DPI and caption changes take effect on the first draw.
After in-place glyph metric edits or remaps, call
`LayoutStorage.InvalidateTextMeasurements()` before drawing.
See [cache lifetime](docs/ui/deferred-row.md#text-measurement-lifetime).

The [paired benchmark](benchmarks/TedToolkit.Hexa.UI.Benchmark/CostScenes.cs)
ran in Release on Windows x64 with .NET 11.0.1, one logical processor and
a 1024 × 768 viewport. UI time includes window entry and exit. CPU frame
time adds `NewFrame` and `Render`. No GPU or OS presentation is involved.
`--cost` alternates 20 pairs of 2,048 frames after warmup. The controls
are idle. CI compares geometry and requires **0 B of managed allocations**
on the rendering thread in each of 1,024 warmed frame pairs per scene.
Initial capacity growth, constructing new strings and starting async work can allocate.

```powershell
dotnet run --project benchmarks/TedToolkit.Hexa.UI.Benchmark -c Release -- --cost
dotnet run --project benchmarks/TedToolkit.Hexa.UI.Benchmark -c Release -- --responses
dotnet run --project benchmarks/TedToolkit.Hexa.UI.Benchmark -c Release -- --layout
```

See [method, CPU affinity and before/after results](docs/ui/verification.md#direct-imgui-comparison).

## Repository layout

| Directory | Contents |
| --- | --- |
| [src](src/) | RAII libraries and Fluent UI |
| [tests](tests/) | Offscreen interaction, layout and allocation checks |
| [benchmarks](benchmarks/) | RAII and [Fluent UI benchmarks](docs/ui/verification.md#button-and-layout-benchmarks) |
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
spacing controls and a theme switch. It sends no messages. The core UI
library works in an existing ImGui context without SDL3. The gallery defaults
to native ImGui styling. To try the [optional semantic colors](docs/ui/fluent.md#optional-semantic-colors)
and the sample's font and spacing preset,
run `dotnet run --project samples/TedToolkit.Hexa.UI.Gallery -c Release -- --styled`.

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
These four are outside the seven-package publication list.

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
using (var row = content.Row().Draw())
{
    if (row.CheckBox("Network", ref enabled))
        UpdateNetwork(enabled);

    row.Spacer();
    if (SaveAction.CanCancel)
        row.Button("Cancel").Ghost().OnClick(SaveAction.CancelAction);
    row.Button("Save").Primary().Disabled(!enabled).BusyText("Saving...").OnClick(SaveAction);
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
