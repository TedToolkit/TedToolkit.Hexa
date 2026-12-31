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

## Direct ImGui comparison

Run the [scene pairs](../../benchmarks/TedToolkit.Hexa.UI.Benchmark/CostScenes.cs)
on a quiet machine. An optional zero-based logical processor after
`--cost` pins only the benchmark process on Windows or Linux. Choose a
processor available to your process. Omit the number to leave scheduling
to the OS.

```powershell
dotnet run --project benchmarks/TedToolkit.Hexa.UI.Benchmark -c Release -- --cost 12
```

The [runner](../../benchmarks/TedToolkit.Hexa.UI.Benchmark/CostRunner.cs)
uses one offscreen ImGui context with native styling, fixed inputs and the same
labels. It checks the draw-list count, index count and every vertex's position,
UV and color before timing. The list uses native clipping on both sides.
The native action bar recalculates text widths, padding and gaps every frame.
Its four buttons fit. It has no narrow-window fallback or deferred callback
queue. The comparison covers an idle frame with a visible window. Input,
activation, callbacks and overflow are tested separately.

A shared warmup of at least two seconds lets the runtime optimize all scenes.
Four additional discarded pairs precede 20 measured pairs of 2,048 frames per
scene. Each pair reverses the order of the preceding pair. Each batch reports
mean nanoseconds for window submission and for the full CPU frame. The
frame includes setup, the submission timer and generation of ImGui draw data.
The runner fails on any measured managed allocation. It takes the median
of the batch means per implementation and computes the relative difference
as `Fluent / native - 1`. Timer resolution and scheduling limit precision.
[CI checks](../../tests/TedToolkit.Hexa.UI.Checks/CostChecks.cs) run the same
scenes and gate visual geometry and managed allocation independently of timings.

### Window builders

```powershell
dotnet run --project benchmarks/TedToolkit.Hexa.UI.Benchmark -c Release -- --windows 12
```

The native and Fluent sides set the same initial size, disable resizing
and supply the close flag by reference. The window scene submits no
controls. The child scenes add a bordered child with horizontal scrolling,
one checkbox and one integer slider. The direct version uses a named
native child. The Fluent version generates a scoped ID automatically.
Both include native Begin and End in the timing. The preflight compares
geometry across all parent and child draw lists.

| Scene | Median extra UI time | UI delta | UI range | CPU frame delta |
| --- | ---: | ---: | ---: | ---: |
| Window | +8 ns | +1.1% | −0.8% to +1.8% | +0.0% |
| Child, inline | +38 ns | +2.3% | +2.3% to +3.3% | +0.9% |
| Child, reused | +43 ns | +2.7% | +2.3% to +4.7% | +1.5% |

The runner uses the same short pairs as the event benchmark below.
[Builder checks](../../tests/TedToolkit.Hexa.UI.Checks/BuilderChecks.cs)
bound value sizes to 24 B for a window and 16 B for a child on x64.
[Native interaction checks](../../tests/TedToolkit.Hexa.UI.Checks/WindowBuilderChecks.cs)
exercise an actual close-button press and release, resize persistence,
native content immediately after Draw, hidden subtrees, empty children,
independent configuration copies and a helper borrowing a builder via
`scoped in`. A separate 1,024-frame loop alternates the close flag,
requiring zero managed bytes on every warmed iteration.

### Scope and event costs

```powershell
dotnet run --project benchmarks/TedToolkit.Hexa.UI.Benchmark -c Release -- --events 12
dotnet run --project benchmarks/TedToolkit.Hexa.UI.Benchmark -c Release -- --layout 12
```

On Windows x64, .NET 11 Release, logical processor 12, the row and grid
handles each measured 16 B. The previous option values measured 80 B
and 104 B. The native window owner is 16 B including its copy guard.
These are value sizes, not allocation counts or bytes copied by the JIT.

The table reports five runs per mode, interleaving windows, events, layout, dynamic and cost.
The event and layout modes use 160 alternating pairs of 256 frames per run.
The event benchmark compares eight direct buttons and four right-aligned
buttons. Both sides check right presses on the same items. This replaces
the earlier primary-only native baseline. Timing includes Fluent registration
and native input checks. The pointer stays
outside, so the handlers do not execute during timing.

| Mode and scene | Median extra UI time | UI delta | UI range | CPU frame delta |
| --- | ---: | ---: | ---: | ---: |
| Events, direct toolbar | +117 ns | +5.6% | +3.6% to +10.2% | +3.2% |
| Events, primary only | +161 ns | +9.3% | +8.6% to +14.3% | +5.2% |
| Events, one secondary | +152 ns | +8.7% | +8.6% to +9.9% | +5.0% |
| Events, four secondary | +183 ns | +10.7% | +10.4% to +13.3% | +5.7% |
| Layout, remeasured | +171 ns | +9.6% | +7.8% to +12.9% | +5.2% |
| Layout, known native width | +316 ns | +20.1% | +19.7% to +22.1% | +10.1% |
| Layout, alternating translations | +113 ns | +5.8% | +5.0% to +6.4% | +3.3% |
| Layout, alternating sibling count | +159 ns | +9.3% | +8.5% to +10.3% | +4.8% |

[Event checks](../../tests/TedToolkit.Hexa.UI.Checks/ButtonEventChecks.cs)
exercise real presses on two predeclared buttons and in the gap between
them, including duplicate labels, disabled controls, wrapping, and disposal
of copied handles. They also verify a primary release and secondary press in
the same frame, including explicit state and reversed registration order.
A further 1,024 warmed frames alternate press and release
and check zero managed bytes on each frame. Busy and hidden scopes have
separate coverage. Direct controls and layout submission are compared
in the [README](../../README.md#cost-compared-with-direct-imgui).

### Dynamic row comparison

```powershell
dotnet run --project benchmarks/TedToolkit.Hexa.UI.Benchmark -c Release -- --dynamic 12
```

On Windows x64, .NET 11.0.1 Release, logical processor 12, run the same
benchmark binary with the UI assemblies from `ffb8ffa` and this revision.
Alternate build order across five passes. Each run compares 160 pairs
of 256 frames per scene after warmup. Direct ImGui measures the visible
labels each frame. Both paths use the same prebuilt strings and primary
actions. Percentages are medians of within-run deltas. The two overlapping
scenes in `--layout` above were timed separately.

| Scene | UI delta at `ffb8ffa` | UI delta now | Current UI range | Extra UI time now | CPU frame delta now |
| --- | ---: | ---: | ---: | ---: | ---: |
| Translated | +15.9% | +6.0% | +4.5% to +10.1% | +104 ns | +3.2% |
| Conditional | +14.3% | +9.4% | +8.2% to +10.8% | +154 ns | +4.9% |
| Combined | +16.0% | +6.3% | +5.4% to +7.3% | +108 ns | +3.3% |
| Rotating | +15.4% | +4.1% | +0.2% to +4.4% | +77 ns | +1.5% |
| Churn | +17.1% | +17.0% | +15.5% to +18.1% | +314 ns | +9.3% |

- Translated alternates four English and four German labels.
- Conditional hides Reset and Apply every other frame. Cancel and Save
  changes move to the first two slots, replacing the previous measurements
  in a single-entry cache. The fixed layout work also accounts for a larger
  fraction of the two-button frame.
- Combined cycles through four English, two German, four German and two
  English actions. Four entries per position cover this sequence.
- Rotating changes all four labels between English, German and French.
- Churn cycles eight distinct sets of four labels. Every return is a miss.
  The near-identical medians show the limit of caching in this workload.

The [cache](deferred-row.md#text-measurement-lifetime) checks the active
caption by value and earlier translations by reference. A miss measures
the current label before submission. The first parent in each frame also
uses an inline ordinal, and root layouts skip the nested append path.

Before timing, each scene compares the first draw of every transition and
the return to its initial state against native counts, vertex positions,
UVs and colors. The allocation gate covers 1,024 warmed frame pairs per
scene, including Churn. Building new strings in the application is outside
this measurement. Timing ratios are diagnostic and depend on the host.

### Four-button regression check

```powershell
dotnet run --project benchmarks/TedToolkit.Hexa.UI.Benchmark -c Release -- --row-stages 12
```

The original +18.2% at `8db799d` measured primary handlers. The original
+26.2% at `21f1c84` measured primary and secondary handlers on every
button. In the older report even the dual-event row (+23.0%) used
a primary-only native baseline. Comparing those percentages directly
mixes a workload change with a regression.

To compare equivalent work, use the `ffb8ffa` `--events` runner, the same
labels, native width calculation and click queries for each revision.
For `8db799d`, register the secondary event first on the row handle and
finish with its original terminal `OnClick`. The direct toolbar uses the old
two-handler overload. For `21f1c84` and the optimized build, use identical
benchmark binaries with the corresponding UI assembly. Alternate the
order of the three builds between passes. Each cell below is the median
of five within-run differences against that run's own native control.

| Revision | Primary only | Both on all four | CPU frame delta with both |
| --- | ---: | ---: | ---: |
| `8db799d` | +284 ns (+19.1%) | +329 ns (+22.1%) | +12.1% |
| `21f1c84` | +359 ns (+22.7%) | +396 ns (+26.8%) | +14.4% |
| `ffb8ffa` | +138 ns (+9.0%) | +144 ns (+9.4%) | +5.1% |

[RowStages](../../benchmarks/TedToolkit.Hexa.UI.Benchmark/RowStages.cs)
keeps timestamps outside the paired runner. It measures inside an open
window and draws four right-aligned buttons with no handlers, primary
handlers or both. Rent includes storage reset. Declare includes the Fluent
chain and `Draw()`. Close includes text measurement, positioning, native
submission and dispatch. Three processes per build each warmed up for at
least two seconds and reported five means over 32,768 frames. The table
shows medians of the 15 means in nanoseconds per row. This diagnostic
includes timer overhead. Use the paired runner for end-to-end deltas.

| Registration | Rent, before → after | Declare, before → after | Close, before → after |
| --- | ---: | ---: | ---: |
| None | 67 → 62 | 187 → 83 | 794 → 724 |
| Primary | 65 → 63 | 252 → 113 | 798 → 727 |
| Both | 68 → 63 | 314 → 137 | 830 → 731 |

Four buttons with both events pass through 16 configuration and lifetime
checks before the row closes. The optimized checks still compare context,
frame, generation and submission state. They read the live context's frame
number in place of a separate native call. On .NET 8 and later the list
exposes an already cleared slot for initialization. .NET 7 appends a
default item. Only slot indices survive list growth.

The previous path wrote eight callback records even while idle. Ordinary
button handlers now use the two references already present on the builder.
The root reserves queue capacity once per submission. Only fired button
events enter the queue, in subscription order, alongside typed editor and
explicit-state registrations. Short captions reuse the same UTF-8 bytes
for measuring and drawing. Each text entry reserves 64 extra bytes for
this cache. Longer captions take the full string path. Positioning, ID
scopes, clipping and changing captions still cost time. The stage timings
measure these changes together and cannot isolate one instruction's saving.

### Cached text and button rows

Historical measurements at `4e0fd30` follow. Use that revision for the
retired snapshot benchmark. Current benchmarks use `--events`.

```powershell
dotnet run --project benchmarks/TedToolkit.Hexa.UI.Benchmark -c Release -- --layout 12
```

On Windows x64 with .NET 11.0.1, five runs per build alternated the same
`--responses 12` executable from `0c14b8a` with the previous and updated UI
assemblies. The benchmark measures the same four enabled buttons at the
right edge. Each run uses the warmup and short pairs described below.
Percentages and time differences are medians of within-run comparisons.

| Capture policy | Median extra UI time | Median UI delta | UI range | Median CPU frame delta |
| --- | ---: | ---: | ---: | ---: |
| Previous default | 592 ns | +34.6% | +33.6% to +35.2% | +17.9% |
| Default | 314 ns | +18.9% | +18.2% to +22.7% | +10.1% |
| One snapshot | 345 ns | +21.2% | +20.2% to +21.9% | +11.0% |
| Four snapshots | 428 ns | +26.3% | +25.5% to +26.8% | +13.6% |

Five additional runs of the updated executable used `--layout 12`.
The native loop normally measures every caption. `KnownWidth` lets it
reuse the total width of an invariant group, including padding and gaps.
`Translated` switches prebuilt English and German strings every frame.
`Conditional` alternates two and four visible buttons. The geometry check
compares the initial frame, the first change and the switch back.

| Scene | Median extra UI time | Median UI delta | UI range | Median CPU frame delta |
| --- | ---: | ---: | ---: | ---: |
| Actions | 302 ns | +18.2% | +17.1% to +20.2% | +9.8% |
| KnownWidth | 456 ns | +30.5% | +29.9% to +33.5% | +15.9% |
| Translated | 438 ns | +24.9% | +24.6% to +26.8% | +13.5% |
| Conditional | 355 ns | +24.1% | +23.5% to +26.5% | +12.2% |

The results describe the combined optimization. They do not isolate the
gain from either change. The [measurement checks](../../tests/TedToolkit.Hexa.UI.Checks/TextMeasurementChecks.cs)
compare native rectangles under different advances, DPI scales, English
and Chinese strings, hidden IDs, changing padding, gaps and overflow.
They switch paths between mouse press and release in both directions.
The portable checks use the default font and its fallback glyphs. When
Microsoft YaHei is installed, a separate check switches Chinese to English
and back on the Gallery font. No font is bundled with the checks.
The allocation gate checks each of 1,024 warmed iterations in this test
and each of the nine paired scenes. See the [cache contract](deferred-row.md#text-measurement-lifetime).

### Measured button response cost

The following measurements record the earlier change at `0c14b8a`.

```powershell
dotnet run --project benchmarks/TedToolkit.Hexa.UI.Benchmark -c Release -- --responses 12
```

This mode compares four enabled actions at the right edge with zero, one
or four full snapshots. The direct baseline asks only for clicks, even when
the Fluent side requests extra data. The scenarios isolate the cost of opting
in relative to that common baseline. The idle pointer stays outside the row.
Each requested snapshot queries hover, focus, active state and both bounds.
The right-click query runs only when hovered. Tooltips may query hover and
keyboard navigation separately.

A run uses 160 alternating pairs of 256 frames after warmup. The total
of 40,960 frames per implementation matches `--cost`. Shorter batches
reduce the impact of occasional long scheduling pauses on the median.
Five runs per build were interleaved on each processor. The previous build
used the assembly from `bbea3f5` with the four-button action scene.
Each delta compares UI submission or CPU frame time against the direct
baseline within that run. The ranges show all five UI deltas.

| Processor | Snapshot policy | Median UI delta | UI range | Median CPU frame delta |
| --- | --- | ---: | ---: | ---: |
| 12 | Previous, always captured | +39.8% | +38.3% to +45.1% | +21.8% |
| 12 | Default, clicks only | +34.6% | +31.9% to +39.9% | +18.4% |
| 12 | One snapshot | +37.0% | +33.1% to +43.2% | +20.4% |
| 12 | Four snapshots | +42.3% | +40.6% to +49.5% | +22.6% |
| 26 | Previous, always captured | +68.7% | +66.7% to +71.9% | +38.6% |
| 26 | Default, clicks only | +58.9% | +58.2% to +61.0% | +32.3% |
| 26 | One snapshot | +63.4% | +62.5% to +63.9% | +35.1% |
| 26 | Four snapshots | +71.4% | +67.4% to +72.4% | +39.3% |

The older `--cost` executable was also run with each UI assembly on
processor 12. Across five runs per build the median UI delta changed
from +44.9% to +36.7%. The ranges overlapped substantially (+19.7% to
+77.6% and +24.7% to +48.1%). Raw elapsed times varied with load.
Timings are diagnostic. Capturing every item can cost more than the earlier
build because requested snapshots now use a separate reusable list.
The default path avoids those lookups and keeps a click bit and layout
bounds. Both paths still measure current captions and maintain native IDs.
CI checks matching geometry and zero managed allocations for all three
response policies. See [migration examples](fluent.md#button-events).

### Earlier optimization results at `bbea3f5`

The previous direct-control comparison used five
runs of `bbea3f5` on logical processor 12. Five runs with the
same benchmark and the UI assembly from `0b57062` were interleaved with them.
Compare each build against its own direct baseline to account for drift.
These are medians of the per-run UI deltas. Ranges show all five optimized runs.

| Scene | Previous delta | Optimized delta | Optimized range |
| --- | ---: | ---: | ---: |
| Toolbar | +9.2% | +1.3% | −0.1% to +9.2% |
| Preferences | +4.4% | −1.0% | −3.5% to +9.3% |
| Documents | −6.4% | −0.3% | −5.3% to +0.3% |
| Actions | +60.8% | +43.8% | +36.4% to +44.9% |

The toolbar and action bar were the targets. Direct buttons skip unused
item queries. Measured rows write button configuration directly into the
reused list, reuse the current style and avoid a redundant pair of native
clip calls for each button that fits at its measured width. Narrow buttons
and overlapping layers retain explicit clipping. A full-size button can now
show the native antialiasing along its rounded edge. At that point all row buttons
retained a full response. List clipping is
unchanged. Small timing differences do not establish a speedup.

## Button and layout benchmarks

```powershell
dotnet run --project benchmarks/TedToolkit.Hexa.UI.Benchmark -c Release -- --filter '*' --job short --inProcess --artifacts artifacts/bench-ui
dotnet run --project benchmarks/TedToolkit.Hexa.UI.Benchmark -c Release -- --profile
```

[ButtonBenchmarks](../../benchmarks/TedToolkit.Hexa.UI.Benchmark/Program.cs)
prints the managed value size. `Configure` returns a configured button and
includes the value transfer. `EmptyWindow` measures the ImGui frame and window.
`Row` adds one measured button with a palette and tooltip. `Rows` draws 16
visible rows in one frame and reports time per row. `Nested` covers window,
child, grid, cells, ref editing and row alignment. All cases run offscreen
without a renderer. Keep the same runtime, CPU affinity and workload order
when comparing builds. Repeat in reverse order to check for drift.

[`--profile`](../../benchmarks/TedToolkit.Hexa.UI.Benchmark/RowProfile.cs)
separates frame and window entry, row rental, control declaration, submission
and frame exit. Each of five samples measures 32,768 frames after three
warmup passes and fails on any managed allocation. Timings include the
timestamp calls. Compare the same stage across runs. `Configure` in the
profile includes appending the row slot and updating it by reference.

[Tooltip checks](../../tests/TedToolkit.Hexa.UI.Checks/TooltipChecks.cs)
compare native active window counts against a button without help text.
An implicit focus ID must leave the count unchanged. Pointer hover, hover
on a disabled button and visible keyboard focus must open a tooltip. The
visible keyboard case also runs through the warmed allocation gate.

### Local comparison

The Windows x64 Release run used .NET 11.0.1, the same ImGui binary and
a fixed logical processor. Four interleaved runs per variant yielded
20 sample means per column. Values below are medians in microseconds.
Independent medians need not sum to the frame total.

| One button with a tooltip, pointer outside | Begin frame and window | Declare button | Submit row | Whole frame |
| --- | ---: | ---: | ---: | ---: |
| Previous API (`5c1a04f`, 72 B) | 3.688 | 0.437 | 3.056 | 7.622 |
| Fluent builders (48 B) | 3.555 | 0.244 | 2.936 | 7.290 |
| Fluent builders with the tooltip fix alone | 3.572 | 0.241 | 1.511 | 5.841 |
| Final including layout cleanup | 3.594 | 0.240 | 1.506 | 5.872 |

Before the fix, both APIs opened an extra window on all 32,768 idle
frames in a separate count check. After the fix, the count matched a
button without a tooltip on every frame. Most of the measurable saving
came from skipping that window. The remaining layout changes have no
clear independent timing benefit in this run. Do not extrapolate the
per-frame saving to every row in a list. Frame entry and implicit focus
on the first button are shared costs.

[Builder checks](../../tests/TedToolkit.Hexa.UI.Checks/BuilderChecks.cs)
enforce a size budget of five references, a packed palette and four flags.
On x64 the budget grew from 48 to 64 bytes for the two event references.
`ConfigureEvents` measures returning the configured value. The 24-byte
`RowButton` still contains only a slot. Row modifiers acquire a fresh reference by
index for each update, so growing a list cannot invalidate a retained ref.
The same checks cover scope copies, eagerly copied weights, responsive
column limits, independent gaps and row alignment over 1,024 warmed frames.
Timing is informational. The per-frame managed allocation gate runs in CI.

## Button analyzer

```powershell
dotnet run --project tests/TedToolkit.Hexa.UI.AnalyzerChecks -c Release
```

The Roslyn 5.0 fixture compiles a consumer against the real UI assembly.
It checks discarded chains in statements, expression bodies and explicit
discards, including a style extension after a handler. It applies each
HEXUI001 fix, compares comments and whitespace, and recompiles. Stored
builders, unrelated methods and completed declarations stay diagnostic-free.
The diagnostic ships with the generator. Only the IDE fix uses Workspaces.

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
