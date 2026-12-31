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

Each workload warms up for 128 frames, then measures 1,024 samples with
`GC.GetAllocatedBytesForCurrentThread()`. Any positive managed byte count
fails the process. The tests cover the following paths.

- A local toolbar with a flexible spacer and a stable button.
- Editors, semantic colors, settings and fixed-height list clipping.
- The Gallery's composed views with native colors and again with semantic
  colors. Tests compile the same views without the SDL host or theme loader.
- The composition and controls tabs with semantic colors.
- Nested grids, weighted spans, wrapping and overlapping buttons. The test
  resizes by one pixel and clicks through a pointer-transparent text label.

Additional interaction checks open the calendar at both DateOnly limits,
open and close popups and modals, and verify toast expiry and page fade state.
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

## Package contract

Release builds use the same NuGet props as the RAII packages. Each UI package
has its own README, icon, description and assembly. The package check reads
the archive and verifies its ID, repository URL, net9.0 assembly, content,
dependency list and matching internal release versions.

| Install | Direct dependencies |
| --- | --- |
| TedToolkit.Hexa.UI | TedToolkit.Hexa.Raii.ImGui and Hexa.NET.ImGui |
| TedToolkit.Hexa.UI.Styles | TedToolkit.Hexa.UI |
| TedToolkit.Hexa.UI.SDL3 (preview) | UI, Hexa.NET.SDL3 and Hexa.NET.ImGui.Backends.SDL3 |
| TedToolkit.Hexa.UI.Markdown (preview) | UI, ktsu.ImGui.Markdown and ktsu.ImGui.SyntaxHighlighting |

All use the repository version. Styles is optional and has a one-way
dependency on UI. The published RAII libraries remain independent of both.

## Delivery

The [workflow](../../.github/workflows/build.yml) passes the same six package
paths to the shared build and publication actions. The two preview packages
are built and inspected in Windows CI only for validation. The Windows `ui-checks`
job gates release PR automation on development and publication on main.
Branch protection is managed separately in GitHub. A failed workflow and
a required merge check are distinct settings.

Before the first release after a repository rename, confirm the NuGet
[Trusted Publishing policy](https://learn.microsoft.com/en-us/nuget/nuget-org/trusted-publishing)
matches TedToolkit/TedToolkit.Hexa and the build.yml workflow for the
publishing account. Only the main workflow signs in and publishes.
