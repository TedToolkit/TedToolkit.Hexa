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

[TreeView checks](../../tests/TedToolkit.Hexa.UI.Checks/TreeViewChecks.cs)
exercise duplicate captions, release after reorder, filtering, hidden
parents and keyboard traversal. A reveal from a collapsed root must focus
the last row of a 10,000-item tree. At 600 × 320 the checks require fewer
than 40 submitted rows. Separate 1,024-frame zero-allocation checks cover
the warmed tree and the entire model browser alternating wide and narrow
layouts. These budgets exclude creating snapshots and editing filter text.

[Variable-row checks](../../tests/TedToolkit.Hexa.UI.Checks/VariableRowChecks.cs)
track a message by key and screen coordinate through prepend, removal,
remeasurement, width and font-scale changes. They also check end following
and early exit. Each 10,000-entry run measures only the enumeration and
wrapped text submission in a 300 × 320 window at 1.5× font scale. The warm
case, alternating prebuilt tail strings and alternating widths have separate
timings. The zero-byte managed budget applies to each case. Timings exclude
snapshot creation, editing, explicit invalidation, Markdown parsing, native
frame setup and GPU work. CI imposes no timing threshold.

The height index keeps a layout generation per entry (four extra bytes
per row). A width or scale change advances the generation. Lookups and
measurements initialize touched blocks from the estimated pitch. Changing
the key snapshot still takes linear time.

For the viewport, run `dotnet run -c Release --project tests/TedToolkit.Hexa.Rendering.Checks`.
The camera check warms a 10,000-part assembly for 128 fits, then times
1,024 fits of the same root alternating aspect ratios. This excludes
scene creation and the first bounds traversal. Add `-- --gpu direct3d12`
on a supported host to check pixel output and time retirement of a source
mesh with 4,096 additional borrowed ranges. This measures CPU disposal,
including the release calls to SDL, without a GPU completion fence.

### Assembly editing and selection

The rendering checks also run the linked tree and inspector at two widths
for 1,024 warmed frames. The D3D12 path submits a real axis drag and a
rectangle, checks the sibling instance and camera, and verifies mesh upload
counts and 128 subsequent allocation-free selection overlay frames.

[Selection checks](../../tests/TedToolkit.Hexa.Rendering.Checks/SelectionChecks.cs)
place 10,000 instances of one mesh on a 100 × 100 grid. Local Release
medians across three processes on the same Windows host were as follows.

| CPU operation | Before | After |
| --- | ---: | ---: |
| Alternate two rectangles with 100 hits each | 107.162 µs | 9.330 µs |
| Validate unchanged selection of 10,000 parts | 81.790 µs | 0.019 µs |
| Toggle all 10,000 parts, alternating remove/add | 5.930 ms | 0.501 ms |

These are warm selection operations, excluding frame drawing, initial
index construction and capacity growth. The three loops use 64/256,
128/1,024 and 4/16 warmup/measured operations respectively. Validation
checks only revision counters on an unchanged scene. Visibility, membership,
pick mode or resource retirement triggers revalidation. Each measured loop
requires zero managed allocation. Wall time varies with hardware and load.

Large sparse queries reuse the scene BVH. The first such query may build
the index and an additional hierarchy-order array (four bytes per slot).
Up to 256 candidate keys are sorted on the stack to preserve the order
of the original scene walk. Dense queries use the ordered walk directly
or fall back to it before editing membership. Toggling a range compacts
the ordered selection once after the query.

[Property grid checks](../../tests/TedToolkit.Hexa.UI.Checks/PropertyGridChecks.cs)
exercise object switches during a press, Tab navigation, enum selection,
numeric bounds, a Z-axis drag, read-only rows, invalid input, cancellation
and keyed undo. The grid alternates 640- and 140-pixel windows for 1,024
warmed frames with a zero-byte managed allocation budget. The model browser
check also includes the complete inspector and its action buttons.

A separate variable-size workload records first-use allocation, requires
zero bytes on the next frame, then reserves capacity and checks the first
reserved submission. It alternates 1 and 257 labels for 1,024 frames with
a zero-byte budget on each frame. It also exercises an editor handle across
list growth. Stale handles, premature bounds reads and a second explicit draw must fail.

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
short builder factories, row event registration, ID forwarding and palette lookup. The JIT decides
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
| Window | +10 ns | +1.8% | +1.5% to +2.4% | +0.8% |
| Child, inline | −4 ns | −0.3% | −0.7% to +0.9% | −0.2% |
| Child, reused | −3 ns | −0.2% | −1.1% to +1.0% | −0.5% |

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

The `00518c2` table reports five runs per mode, interleaving windows,
events, layout, dynamic and cost.
The event and layout modes use 160 alternating pairs of 256 frames per run.
The event benchmark compares eight direct buttons and four right-aligned
buttons. Both sides check right presses on the same items. This replaces
the earlier primary-only native baseline. Timing includes Fluent registration
and native input checks. The pointer stays
outside, so the handlers do not execute during timing.

| Mode and scene | Median extra UI time | UI delta | UI range | CPU frame delta |
| --- | ---: | ---: | ---: | ---: |
| Events, direct toolbar | +94 ns | +6.1% | +5.3% to +6.3% | +2.8% |
| Events, primary only | +103 ns | +7.7% | +6.6% to +9.1% | +4.1% |
| Events, one secondary | +100 ns | +7.5% | +6.4% to +8.1% | +4.0% |
| Events, four secondary | +120 ns | +9.0% | +7.5% to +9.9% | +4.6% |
| Layout, remeasured | +80 ns | +6.1% | +5.5% to +7.3% | +3.3% |
| Layout, known native width | +213 ns | +18.3% | +16.9% to +19.4% | +9.1% |
| Layout, alternating translations | +40 ns | +2.8% | +2.6% to +4.1% | +1.6% |
| Layout, alternating sibling count | +81 ns | +6.9% | +6.3% to +8.1% | +3.5% |

[Event checks](../../tests/TedToolkit.Hexa.UI.Checks/ButtonEventChecks.cs)
exercise real presses on two predeclared buttons and in the gap between
them, including duplicate labels, disabled controls, wrapping, and disposal
of copied handles. They also verify a primary release and secondary press in
the same frame, including explicit state and reversed registration order.
A further 1,024 warmed frames alternate press and release
and check zero managed bytes on each frame. Busy and hidden scopes have
separate coverage. Direct controls and layout submission are compared
in the [README](../../README.md#cost-compared-with-direct-imgui).

### First glyphs and streaming

```powershell
dotnet run --project benchmarks/TedToolkit.Hexa.UI.Benchmark -c Release -- --cold 12
dotnet run --project benchmarks/TedToolkit.Hexa.UI.Benchmark -c Release -- --stream 12
```

Both commands use Microsoft YaHei (`msyh.ttc`) by default. Set
`HEXA_CJK_FONT` to a local font covering the sample Chinese text on other
hosts. The [scenes](../../benchmarks/TedToolkit.Hexa.UI.Benchmark/StreamScenes.cs)
exercise a visible 640 × 768 window with native wrapping. This isolates
the UI cost of a changing reply. It excludes network reads, string creation
by the application, DevAgents' own Chinese line breaking and message list,
font file I/O, native allocations, GPU atlas uploads and presentation.

**Cold glyphs.** The [runner](../../benchmarks/TedToolkit.Hexa.UI.Benchmark/StreamRunner.cs)
uses independent contexts and font atlases for the two sides of every pair.
Two Latin-only frames initialize the window and reusable layout storage.
After `NewFrame` the test requires each target Han character to exist in
the font and to be absent from the current baked glyphs. It times submission
through `Render`, verifies the new glyphs are loaded immediately, then
compares draw counts and every vertex's position, UV and color. The growing
case appends one previously unseen Han character to the UTF-8 buffer per
frame, draws the entire prefix and averages 25 frames per sample. Each
scene discards four pairs and measures 25 pairs, alternating which path
runs first. Maximum observed managed allocations were 0 B in these timed
regions. Context creation and first buffer allocation occur before timing.

**Warm glyphs, changing text.** A reply grows for 128 frames to 1,376 UTF-8
bytes. The fixture mixes Chinese, English, punctuation, Markdown markers,
line breaks, `%` and `##`. For every prefix, each Fluent path must match the
geometry of the complete string drawn with native `TextUnformatted` and
`PushTextWrapPos(0)`. Reusing the buffer for a shorter message checks the end
pointer. All paths redraw the visible prefix. The two delta paths append to
a pre-sized buffer, then pass a bounded UTF-8 span or the corresponding
native pointer range. The string delta path encodes only the new chunk.
The snapshot path takes prebuilt strings. After two seconds of warmup,
64 alternating pairs per mode measure 128-frame means from frame setup
through `Render`, including appends. Any managed allocation fails a batch.

CI checks each preview mode for 1,024 warmed frames with a **0 B** limit
on every frame. If the host lacks a CJK font, the checks report the skipped
cold cases and still verify preview geometry and allocations with fallback
glyphs. Both timing commands require the font file.

**Five runs.** Windows x64, .NET 11.0.1 Release, logical processor 12,
16 px Microsoft YaHei. Each run compares the medians of the two paths.
The [README](../../README.md#first-chinese-glyphs-and-streaming-replies)
shows independent medians for time and relative overhead. Small positive
and negative differences are within the observed variation.

| Case | Median overhead | Range across runs |
| --- | ---: | ---: |
| One new Han glyph | +2.73% | +0.33% to +10.60% |
| Four buttons, 17 new Han glyphs | +1.48% | −4.80% to +2.34% |
| Wrapped reply, 41 new Han glyphs | +1.07% | −0.78% to +4.51% |
| Growing reply with 25 new Han glyphs | +0.46% | −1.55% to +2.76% |
| Existing string snapshot | 0.00% | −0.15% to +0.15% |
| UTF-8 chunk | −0.09% | −0.45% to +0.54% |
| String chunk | +0.02% | −0.28% to +0.25% |

**Formatted output.** The last two lines of `--stream` compare direct
ktsu.ImGui.Markdown 4.1.2 with `MarkdownView`, using the same config and
checking geometry before timing. After two seconds of warmup and four
discarded pairs, 24 alternating pairs measure 128 frames each. Both paths
parse each changed prefix. Both reuse the parsed document for the completed
case. Drawing the final, longest reply every frame costs more here than
drawing the average growing prefix. The comparison does not isolate parse
time. These allocations are outside the preview budget.

| Case | Direct ktsu | MarkdownView | Median overhead | Managed B/frame on each side |
| --- | ---: | ---: | ---: | ---: |
| Changed prefix | 19.715 µs | 19.928 µs | −0.14% | 29,224 |
| Reused full document | 29.101 µs | 29.015 µs | −0.11% | 43,552 |

### Chinese and long captions

```powershell
dotnet run --project benchmarks/TedToolkit.Hexa.UI.Benchmark -c Release -- --captions 12
```

The [scenes](../../benchmarks/TedToolkit.Hexa.UI.Benchmark/CaptionScenes.cs)
load Microsoft YaHei (`msyh.ttc`) at 16 px by default. Set `HEXA_CJK_FONT`
to a local font path to test a different typeface. Timing requires a font
covering every character in the workload. The allocation and geometry suite
can run with fallback glyphs on machines without a Chinese font and reports
that condition. The measurements below used Microsoft YaHei.

Windows x64, .NET 11.0.1 Release, logical processor 12. Five passes
alternated the order of the same executable with the `9e5dece` and updated
UI assemblies. Each scene uses 160 alternating pairs of 256 frames per
pass. Each percentage is relative to that run's native implementation.
Ranges include all five runs. UI time covers window submission. CPU frame
time also includes frame setup and draw data generation.

| Scene | UTF-8 bytes | Old UI delta | Old range | New UI delta | New range | Extra UI time now | CPU frame delta now |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Chinese | 13–18 | +58.7% | +1.7% to +62.3% | +2.7% | +2.1% to +4.1% | +60 ns | +1.6% |
| Mixed | 12–23 | +60.0% | +3.1% to +63.4% | +4.1% | +2.2% to +4.7% | +92 ns | +2.8% |
| LongChinese | 67–84 | +14.1% | +8.2% to +14.5% | −8.3% | −8.6% to −7.6% | −374 ns | −6.3% |
| LongMixed | 64–71 | +15.0% | +8.9% to +16.1% | −6.2% | −7.0% to −5.8% | −284 ns | −4.9% |
| LongEnglish | 64–69 | +15.4% | +9.2% to +16.1% | +1.3% | +0.6% to +2.1% | +49 ns | +0.9% |
| VeryLong | 166–192 | +11.5% | +5.5% to +11.8% | −12.5% | −13.4% to −12.2% | −600 ns | −9.7% |

Every button cycles eight distinct strings in the same position. Even on
return, the four-entry caption history misses. The font already has the
glyphs during timing. The 3840 × 768 viewport fits four labels, or two
in VeryLong. All bytes belong to visible text. The two longest labels
describe workspace synchronization and recovery in Chinese and mixed text.
The same prebuilt strings and primary callbacks are used on both sides.
The direct implementation measures each caption every frame.

**Runtime sensitivity.** The old short-caption measurements split into
widely separated groups. In one separate diagnostic pass with
`DOTNET_TieredCompilation=0`, Chinese and Mixed measured +3.5% and +4.2%
at the checkpoint, then +4.4% and +5.0% after the change. This suggests
sensitivity to JIT compilation. It does not isolate a single cause.
The five-pass table uses default runtime settings throughout.

**Measurement and encoding.** Previously a label over 63 UTF-8 bytes
went straight to native measurement. The updated scan uses available
glyph advances across the whole visible string regardless of buffer size.
It no longer counts UTF-8 bytes in a separate pass. If a bounded encoding
does not fit, submission uses the complete original string. The cache size
is unchanged. The negative deltas apply to this specific baseline.
A caller with precomputed widths or encoded text has a different cost.

Preflight compares the vertices, UVs, colors and draw counts on each
transition and return. [First-use checks](../../tests/TedToolkit.Hexa.UI.Checks/TextMeasurementChecks.cs)
draw before querying native widths, including 63 and 64 UTF-8 bytes,
long visible text, hidden IDs and fractional sizes. Each of the six
scenes requires zero managed bytes on every warmed pair for 1,024 pairs.

### Dynamic row comparison

This historical comparison is for the short-caption implementation at
`00518c2`. See the [current dynamic rows](../../README.md#dynamic-rows)
for the latest run.

```powershell
dotnet run --project benchmarks/TedToolkit.Hexa.UI.Benchmark -c Release -- --dynamic 12
dotnet run --project benchmarks/TedToolkit.Hexa.UI.Benchmark -c Release -- --row-stages 12
```

On Windows x64, .NET 11.0.1 Release, logical processor 12, we used the
same benchmark executable with the UI assemblies from `f3a8965` and
`00518c2`. The builds alternated order across five passes. Each run compares
160 pairs of 256 frames per scene after warmup. Direct ImGui measures the
visible labels each frame. Both paths use the same prebuilt strings and
primary actions. Percentages are medians of within-run deltas. The two
overlapping scenes in `--layout` above were timed separately.

| Scene | UI delta at `f3a8965` | UI delta now | Current UI range | Extra UI time now | CPU frame delta now |
| --- | ---: | ---: | ---: | ---: | ---: |
| Translated | +6.1% | +3.4% | +1.1% to +4.1% | +49 ns | +1.7% |
| Conditional | +9.6% | +6.9% | +5.3% to +7.6% | +82 ns | +3.6% |
| Combined | +6.6% | +3.8% | +2.0% to +4.5% | +49 ns | +1.9% |
| Rotating | +5.0% | +2.3% | +0.9% to +3.1% | +35 ns | +1.3% |
| Churn | +18.6% | +8.2% | +7.3% to +10.2% | +113 ns | +4.4% |
| Accented | +14.7% | +5.2% | +4.2% to +7.2% | +79 ns | +3.0% |
| HiddenId | +16.9% | +8.7% | +6.6% to +10.3% | +122 ns | +4.8% |

- Translated alternates four English and four German labels.
- Conditional hides Reset and Apply every other frame. The other two
  buttons move to the first two positions.
- Combined cycles through four English, two German, four German and two
  English actions. Rotating cycles through English, German and French.
- Churn, Accented and HiddenId each rotate eight sets of four labels,
  exceeding the four-entry history on every lookup. Churn uses ASCII,
  Accented uses French labels and HiddenId preserves each `###` suffix
  while changing the visible caption. The font is warm during timing.

The [earlier five-scene comparison](https://github.com/TedToolkit/TedToolkit.Hexa/blob/f3a8965/docs/ui/verification.md#dynamic-row-comparison)
measured +17.0% for Churn. The expanded benchmark reran both builds.
The new paired baseline is +18.6%. Median extra UI time dropped from
256 ns to 113 ns, and CPU frame overhead fell from +10.0% to +4.4%.

#### What changed on a miss

The row stage probe times work inside an open window. The following values
are medians of five 32,768-frame means per build, in ns per row. Each
column includes timer overhead. Use the paired comparison for total cost.

| Four primary handlers | Rent | Declare | Close |
| --- | ---: | ---: | ---: |
| Fixed at `f3a8965` | 54 | 97 | 648 |
| Churn at `f3a8965` | 58 | 100 | 838 |
| Fixed now | 59 | 98 | 641 |
| Churn now | 61 | 101 | 742 |

The gap between fixed and changing labels was concentrated in Close,
which measures, places and submits the row. The [measurement path](deferred-row.md#text-measurement-lifetime)
now reads live advances for short captions and compares string references.
A four-button row with all glyphs available avoids four explicit native
`CalcTextSize` calls on a full miss. ImGui still measures text internally
when drawing each button.

The flat row also avoids six native queries for the parent ID, cursor,
style, font bake, font size and frame height. It reads the current ID seed,
cursor and font state after validating the frame. Native ID scopes, groups,
cursor placement, button submission and event checks remain in place.
These call counts describe the managed call sites. They exclude work
inside ImGui and the native fallback for unavailable glyphs.

Before timing, each scene checks the first draw of every transition and
the return to its initial state against native counts, vertex positions,
UVs and colors. [First-use tests](../../tests/TedToolkit.Hexa.UI.Checks/TextMeasurementChecks.cs)
also submit the Fluent row **before** asking ImGui for a reference width.
They cover cold and loaded glyphs, fractional sizes, single and double
hashes, CJK, accents, surrogate pairs and control characters. Each paired
scene requires zero managed bytes in each of 1,024 warmed iterations.
Creating new application strings is outside this measurement.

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
A second fixture verifies diagnostic locations for async callbacks, discarded
Task and ValueTask results, unused options and layout cells (HEXUI002–004).
All diagnostics ship with the generator. Only the IDE fix uses Workspaces.

The event checks also simulate a primary release and a secondary press on
the same frame while another button triggers submission. They cover both
registration orders, explicit-state callbacks, disabled buttons, repeated
labels and wrapping. A reflection check compares public `Ui` instance
signatures with window and child shortcuts outside the measured loop.
`--events` includes `SiblingRead` and `EditorEvents`. The CI allocation
check runs these same workloads and compares native geometry before timing.

## Mesh viewport

The pose batch and frustum replay checks first exercise 128 frames on a
disposable scene and report warmup allocations. A second scene starts with
new panel buffers and the same random seed. After eight setup frames the
checks require zero bytes on each of 1,024 frames. Failures report the frame
and separate managed bytes for edits and submission. Both runs validate
the results with and without hardware intrinsics.

The [rendering checks and benchmarks](viewport.md#checks) cover mesh
lifetime, change detection, stable allocation and optional GPU pixels.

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
| TedToolkit.Hexa.Rendering (preview) | .NET only |
| TedToolkit.Hexa.Rendering.SDL3 (preview) | Rendering and Hexa.NET.SDL3 |
| TedToolkit.Hexa.UI.Viewport (preview) | Rendering.SDL3 and UI.SDL3 |

All use the repository version. Styles is optional and has a one-way
dependency on UI. The published RAII libraries remain independent of all three.

## Delivery

The [workflow](../../.github/workflows/build.yml) passes the same seven package
paths to the shared build and publication actions. The seven preview packages
are built and inspected in Windows CI only for validation. The Windows `ui-checks`
job gates release PR automation on development and publication on main.
Branch protection is managed separately in GitHub. A failed workflow and
a required merge check are distinct settings.

Before the first release after a repository rename, confirm the NuGet
[Trusted Publishing policy](https://learn.microsoft.com/en-us/nuget/nuget-org/trusted-publishing)
matches TedToolkit/TedToolkit.Hexa and the build.yml workflow for the
publishing account. Only the main workflow signs in and publishes.
