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
