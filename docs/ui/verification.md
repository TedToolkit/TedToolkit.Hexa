# UI package and performance checks

Run from the repository root with the .NET 11 SDK and PowerShell 7. Windows
x64 is the CI host for the offscreen ImGui checks. They need no SDL window.

```powershell
dotnet run --project build/TedToolkit.Hexa.Raii.Generator -c Release
dotnet build tests/TedToolkit.Hexa.UI.Checks -c Release
dotnet run --project tests/TedToolkit.Hexa.UI.Checks -c Release --no-build
dotnet build samples/TedToolkit.Hexa.UI.Gallery -c Release
./build/verify-ui-packages.ps1 -IncludeOptional
```

## Allocation budget

Each fixed workload warms up for 128 frames, then measures 1,024 samples with
`GC.GetAllocatedBytesForCurrentThread()`. Any positive managed byte count
fails the process. The tests cover the following paths.

- A local toolbar with a flexible spacer and a stable button.
- Editors, semantic colors, settings and fixed-height list clipping.
- The Gallery's composed views with native colors and again with semantic
  colors. Tests compile the same views without the SDL host or theme loader.
- The composition, functions and controls tabs with semantic colors.
- Nested grids, weighted spans, wrapping and overlapping buttons. The test
  resizes by one pixel and clicks through a pointer-transparent text label.

A separate variable-size workload records first-use allocation, requires
zero bytes on the next frame, then reserves capacity and checks the first
reserved submission. It alternates 1 and 257 labels for 1,024 frames with
a zero-byte budget on each frame. It also exercises an editor handle across
list growth. Stale handles, premature passive property reads and a second explicit draw must fail.

Four more workloads measure the same 1,024 warmed frames individually.
They cover switching two identical component instances between positions,
bound numeric and UTF-8 inputs, and the method-based preferences in Jade
and Indigo. Interaction checks release a press over a replacement and then
follow a moving instance. The tests also check post-order notifications,
single activation, duplicate mounts, JSON settings, style restoration and
repeat application of DPI scaling.

[Scope checks](../../tests/TedToolkit.Hexa.UI.Checks/ScopeChecks.cs)
combine immediate checkbox write-back, a right-aligned save button, a
nested row, wrapping tags, overlapping layers and two-column editors.
Native input verifies one action per release, disabled behavior, Chinese
text entry and a slider in the second column. The same warmed allocation
gate covers the entire sequence. Guard tests cover cancellation, closed
children, early reads, sealed stacks and repeated disposal.

Another 1,024-frame allocation check alternates available widths,
button captions and a conditional third action. It exercises first-frame
right alignment, wrapping without overlap and the left-to-right batch
form. Native pointer checks activate Save and Cancel independently.

[Callback checks](../../tests/TedToolkit.Hexa.UI.Checks/CallbackChecks.cs)
exercise generated instance and static delegates, native mouse and Tab
order, mixed conditional controls with alternating languages, nested
editors, cancellation and exceptions. Three 1,024-frame workloads enforce
zero managed allocations after warmup. Package verification checks the
generator and its build-only dependencies and rejects compiler settings
injected into consuming projects.

[Window and action checks](../../tests/TedToolkit.Hexa.UI.Checks/WindowActionChecks.cs)
measure 1,024 warmed frames each for nested hidden and visible scopes and
for pending async buttons. They cover closed windows, native collapse and
clipping, parent restoration, actual mouse clicks, busy caption measurement,
cancellation cleanup, faults, retries, completion wakeups and host shutdown.
First use of a generated cache and actually starting or completing a task
can allocate. The pending path has no per-frame continuation or polling task.

Nine additional [function workloads](functions.md) check immediate grid,
row, wrap and stack, a loop alternating 2 and 257 checkboxes, nested
deferred cells, a spacer row, typed editors and a flexible row input.
Each uses the same warmed zero-byte gate. The suite checks native scope
cleanup on exceptions and rejects incomplete binding sets before drawing.

Additional interaction checks open the calendar at both DateOnly limits,
open and close popups and modals, and verify toast expiry and page fade state.
The suite also checks animation retargeting, CJK line breaks and native links.
The allocation budget covers stable frames. Changing dates and parsing or
rendering third-party Markdown are outside that budget.

The measured region is control submission on the rendering thread. It
excludes frame setup, view construction, input changes, string creation by
the application, renderer work, native memory and other threads. Editing
text may produce a new string. The checks do not measure idle CPU, GC
collections or frame times.

The generator already hints inlining for small RAII operations. UI hints
short builder factories, ID forwarding and palette lookup. The JIT decides
what to inline. Large layout, editing and rendering routines have no forced
inline policy. This is independent of the allocation budget.

The fluent chain check draws a sequence of immediate controls, verifies
that only `Cell()` advances a native row or table, and checks the same
allocation budget on every measured frame.

## Package contract

Release builds use the same NuGet props as the RAII packages. Each UI package
has its own README, icon, description and assembly. The package check reads
the archive and verifies its ID, repository URL, content, assemblies,
dependency groups and matching internal versions for every target.
The packages include net7.0, net8.0 and net9.0 assets except Markdown,
whose ktsu dependencies start at net8.0. Later runtimes can consume the
net9.0 assets. Generic math in the sliders requires .NET 7. Only the
optional stack-only bindings need .NET 9 support for by-ref-like generics.

| Install | Direct dependencies |
| --- | --- |
| TedToolkit.Hexa.UI | TedToolkit.Hexa.Raii.ImGui and Hexa.NET.ImGui |
| TedToolkit.Hexa.UI.Styles | TedToolkit.Hexa.UI |
| TedToolkit.Hexa.UI.Themes | TedToolkit.Hexa.UI.Styles |
| TedToolkit.Hexa.UI.RichText (preview) | UI |
| TedToolkit.Hexa.UI.Motion (preview) | UI |
| TedToolkit.Hexa.UI.SDL3 (preview) | UI, Hexa.NET.SDL3 and Hexa.NET.ImGui.Backends.SDL3 |
| TedToolkit.Hexa.UI.Markdown (preview) | UI, ktsu.ImGui.Markdown and ktsu.ImGui.SyntaxHighlighting |

All use the repository version. Styles is optional and has a one-way
dependency on UI. The published RAII libraries remain independent of all three.

## Delivery

The [workflow](../../.github/workflows/build.yml) passes the same seven package
paths to the shared build and publication actions. The four preview packages
are built and inspected in Windows CI only for validation. The Windows `ui-checks`
job gates release PR automation on development and publication on main.
Branch protection is managed separately in GitHub. A failed workflow and
a required merge check are distinct settings.

Before the first release after a repository rename, confirm the NuGet
[Trusted Publishing policy](https://learn.microsoft.com/en-us/nuget/nuget-org/trusted-publishing)
matches TedToolkit/TedToolkit.Hexa and the build.yml workflow for the
publishing account. Only the main workflow signs in and publishes.
