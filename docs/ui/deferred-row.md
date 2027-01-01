# First-frame layout for a native ImGui row

Design experiment for [#22](https://github.com/TedToolkit/TedToolkit.Hexa/issues/22).
This slice targets a toolbar in an existing ImGui frame. The [Fluent API](fluent.md)
extends this original design with single-line input. Core UI depends on
the existing ImGui RAII package and Hexa.NET.ImGui. Styles depends on UI.
The RAII packages keep their targets and do not reference UI.

## Decision

Declare a group in a `using` scope. Result methods submit the pending
controls immediately. Disposal submits whatever remains. Each request
uses current-frame widths and input, as described in [scope lifetime](scopes.md).
Register handlers on the current controls to measure the entire group
together. The root dispatches them once after native submission.

```csharp
using (var row = Ui.Current.Row())
{
    row.Text("Project");
    row.Spacer();
    row.Button("Open").OnClick(OpenAction).Draw();
    row.Button("Save").Disabled(!canSave).OnClick(SaveAction).Draw();
}
```

See [cached actions and dynamic captions](functions.md#several-actions-at-the-right-edge).

## Simplicity and consistency

Keep ordinary declarations short. Close containers with `using`. Enter
windows and children with `Draw()` after configuration. Enter layouts
directly and configure their shared state before requesting results.
Every callback uses an `On...` name. Keep a synchronous query only when
the next statement needs its answer. Never require a response snapshot
to handle an event. See the [API principles](fluent.md#design-principles).

## Compatibility rule

Every supported declaration must work whether or not an optimization applies.
Choose the path internally before the first native item. Preserve item IDs,
hit rectangles, keyboard order and exactly one submission per control.
Never replay application code, wait for the next frame or require a caller
to opt out when a spacer, conditional sibling or width change appears.

- `Spacer()` shares the remaining width. It introduces no event queue.
  `Clicked()` and `Changed(ref value)` submit the pending
  prefix and return the native result on that line.
- After a spacer the first immediate button can claim the right edge.
  Another immediate button then uses space to its left or wraps below.
  Later declarations cannot move an item that already handled input.
- For a trailing group in source and Tab order, register `OnClick` handlers
  as above. The root measures the declared group, submits in order and runs
  activated handlers once when it closes in the same frame.
- A fresh flat row of buttons uses [direct submission](../../src/TedToolkit.Hexa.UI/LayoutScope.cs)
  only after all widths fit. Mixed, nested, decorated, partially submitted
  and overflowing rows use the general layout path. Both use the same button
  submission code. [Transition checks](../../tests/TedToolkit.Hexa.UI.Checks/TextMeasurementChecks.cs)
  press on one path and release on the other, in both directions.

## Text measurement lifetime

Each position keeps up to four measured captions. All entries compare
string references and the literal or hidden-ID mode. Reuse resource
strings across frames. A new string instance with identical characters
is a miss and is measured on that draw. No string hashing or content
comparison is needed to reject a new caption. A miss replaces the next
entry in circular order. The native button uses the selected entry,
including on a return to an earlier language.

The base capacity covers one entry per reserved position. The extra entry
storage is bounded by **4 KiB per layout** beyond that base array, excluding
the strings themselves. A small group can reuse spare capacity. When the
item count needs more of that storage, the cache reduces the number of
entries per position and invalidates the old offsets. A large list can
use just one entry per position. This affects reuse and leaves the item
count unrestricted.

A different context, font, bake, effective size, density, DPI scale,
fallback character or atlas texture generation invalidates all entries.
Text with a local font size override is always measured under that override.
The layout recomputes padding, gaps, widths, positions and visibility each time.

Each entry reserves 64 bytes including a terminating zero. This limit
applies only to reusing encoded bytes. A button or checkbox can use
the current baked font's advances for a caption of any length. The scan
stops measuring at the first `##`. Loading a missing advance, encountering
a control character or reading a UTF-16 surrogate delegates the full
measurement to ImGui. The scan never retains the advance table across a
native call. Literal text still uses native measurement.

For short ASCII captions the scan copies bytes as it measures. Non-ASCII
captions and hidden suffixes use a single bounded UTF-8 conversion when
the text might fit. The 63-byte budget includes the entire hidden ID.
Only a completed conversion can be reused. On overflow, submission uses
the original string through Hexa.NET. This preserves all visible text and
the full ID even if the buffer ended inside a multibyte character. The
buffer is pinned only during use.

When updating Hexa.NET.ImGui, check the pinned Dear ImGui 1.92.2b
[advance calculation](https://github.com/ocornut/imgui/blob/v1.92.2b/imgui_draw.cpp#L5019-L5095),
[hidden labels and rounding](https://github.com/ocornut/imgui/blob/v1.92.2b/imgui.cpp#L5522-L5544)
and [font scale](https://github.com/ocornut/imgui/blob/v1.92.2b/imgui.cpp#L8188-L8191).
Run the first-use checks with native geometry before accepting an upgrade.

Clipped text contributes the assigned width to the native group even when
the full text would extend past the right edge.

After editing glyph metrics or remapping glyphs in place with unchanged
font identity, call `LayoutStorage.InvalidateTextMeasurements()` on the
render thread before drawing. `LayoutStorage.Reserve()` can preallocate
storage. Retained label references are bounded by peak slot capacity.
Call `LayoutStorage.Release()` before destroying the context.

## Ownership and sequence

1. A local readonly `ref struct` borrows a reusable list of value descriptors.
   A descriptor holds the label, flags, weight or measured width and the
   resulting click or edit state. A stack-only handle stores a slot index and
   generation. Pass the row by value to helpers. Copies share the same submission.
   See [frame storage](composition.md#frame-storage) for lifetime and growth.
2. Declaration has no ImGui side effects. Before drawing, measure text and
   button labels with the current font, hidden ID suffix rules and frame
   padding. Resolve widths for the current set of pending siblings. The caller must
   use the same visible window throughout the draw.
3. Use the current available width. With N nodes reserve N−1 gaps, including
   both sides of a spacer. Reserve three frame heights for each editor.
   Split extra space by positive weights. An editor has weight one.
   Round cumulative boundaries to avoid accumulating fractional-pixel errors.
   When a row cannot fit, move trailing controls below the title. Stack
   them at the right edge when necessary. Very wide individual items follow
   native window clipping. An empty or spacer-only row submits nothing.
4. Submit each real item once in declaration order. The renderer owns balanced
   RAII scopes. Native buttons handle press, release, keyboard navigation and
   disabled state. Keep their return value and the layout rectangle.
   Query a secondary press only for [registered events](fluent.md#button-events).
   Use stable native IDs (`###` suffixes for translated labels and an outer
   `ImGuiRaii.ID` for repeated rows). No second hit map or shifted draw vertices.
5. Keep prior results stable. Request a result with `Clicked()` or
   `Changed(ref value)`. End the scope to submit remaining controls.
   A failed submission must never replay a prefix.

## Relationship to prediction

[CPUI 0.4.3](https://github.com/DEEIX-AI/cpui/blob/v0.4.3/crates/cpui/src/ui.rs#L1419-L1422)
models a spacer as empty flexible content. Its
[layout passes](https://github.com/DEEIX-AI/cpui/blob/v0.4.3/crates/cpui/src/layout.rs#L543-L557)
and [frame loop](https://github.com/DEEIX-AI/cpui/blob/v0.4.3/crates/cpui/src/context.rs#L1231-L1286)
are separate. Here we reuse the sizing idea on a bounded horizontal sequence.
Only declared siblings can contribute to width. Later items cannot
move an earlier hit rectangle. Put raw ImGui calls outside the scoped
layout, or use a measured native component for custom content.

## Run the offscreen checks

From the repository root with the .NET 11 SDK, generate the ignored RAII
sources first, as required by the existing solution. The check executable
targets net11.0. See the [package contract](verification.md#package-contract)
for the library targets.

```powershell
dotnet run --project build/TedToolkit.Hexa.Raii.Generator -c Release
dotnet run --project tests/TedToolkit.Hexa.UI.Checks -c Release
```

## Evidence required

Use a real offscreen ImGui context. Check cold geometry, dynamic siblings,
weighted space, overflow, stable IDs, press and release, disabled activation,
empty rows, scope balance and one-shot guards. Measure warmed managed bytes on
the submitting thread for fixed labels separately from frame setup, native
allocations and application string construction. Report the tested environment.
The design makes no allocation claim for cold runtime initialization.
