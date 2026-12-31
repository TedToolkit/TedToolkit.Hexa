# First-frame layout for a native ImGui row

Design experiment for [#22](https://github.com/TedToolkit/TedToolkit.Hexa/issues/22).
This slice targets a toolbar in an existing ImGui frame. The [Fluent API](fluent.md)
extends this original design with single-line input and styling. The UI project is a
non-packable prototype. It depends on the existing RAII package and ImGui.
The RAII packages keep their targets and do not reference UI.

## Decision

Keep immediate submission for native controls. Allow a short sequence of
measurable items to defer submission until the end of **one row**. An application
cannot know where to hit-test a button after a spacer until the last conditional
sibling has been declared. Returning a synchronous boolean earlier would require
foreknowledge, speculation or replay. Make the boundary visible in C#.

```csharp
using var window = ImGuiRaii.Window("Files");
if (!window)
    return;

var ui = new DeferredRow(gap: 8);
ui.Text("Project");
ui.Spacer();
var open = ui.Button("Open###open");
var save = ui.Button("Save###save", disabled: !canSave);
ui.Draw();

if (open.Clicked)
    Open();
if (save.Clicked)
    Save();
```

The response belongs to this draw. Read it repeatedly, even after submitting
another native item. Changes made by handlers can affect the next row in this
frame. They cannot change siblings already submitted in this one. Split the
row at a dependency or use immediate ImGui if a control must affect how later
siblings are declared. Never replay a view to discover its size.

## Ownership and sequence

1. A local mutable `ref struct` owns an inline buffer of 16 value descriptors.
   A descriptor borrows an existing immutable label and holds flags, a weight
   or measured width and the resulting native item state. A stack-only handle
   refers to that slot. Keep one local owner, pass by `ref` to helpers and
   never copy, overwrite or reuse it while handles are live. A fresh local per
   row avoids a heap list, a pool lease and a persistent ID map.
2. Declaration has no ImGui side effects. Before drawing, measure text and
   button labels with the current font, hidden ID suffix rules and frame
   padding. Freeze all widths before the first native item. The caller must
   use the same visible window throughout the draw.
3. Use the current available width. With N nodes reserve N−1 gaps, including
   both sides of a spacer. Reserve three frame heights for each editor.
   Split extra space by positive weights. An editor has weight one.
   Round cumulative boundaries to avoid accumulating fractional-pixel errors.
   For a narrow row that cannot fit the fixed content and gaps, stack real
   items vertically and omit spacers. Very wide individual items follow
   native window clipping. An empty or spacer-only row submits nothing.
4. Submit each real item once in declaration order. The renderer owns balanced
   RAII scopes. Native buttons handle press, release, keyboard navigation and
   disabled state. Capture their return value and item rectangle immediately.
   Use stable native IDs (`###` suffixes for translated labels and an outer
   `ImGuiRaii.ID` for repeated rows). No second hit map or shifted draw vertices.
5. Only a completed draw exposes results. Fail on premature reads, overflow,
   repeated draws or late additions. A failed draw must never replay a prefix.
   Leaving before Draw discards the row. Dispose never draws or invokes user code.

## Relationship to prediction

[CPUI 0.4.3](https://github.com/DEEIX-AI/cpui/blob/v0.4.3/crates/cpui/src/ui.rs#L1419-L1422)
models a spacer as empty flexible content. Its
[layout passes](https://github.com/DEEIX-AI/cpui/blob/v0.4.3/crates/cpui/src/layout.rs#L543-L557)
and [frame loop](https://github.com/DEEIX-AI/cpui/blob/v0.4.3/crates/cpui/src/context.rs#L1231-L1286)
are separate. Here we reuse the sizing idea on a bounded horizontal sequence.
The row is exact on a cache miss, on resize and when actions appear or change
labels. Prediction is unnecessary inside it. A future outer layout can cache
intrinsic sizes of opaque siblings, recompute against current width and request
a bounded follow-up frame on a mismatch. Such a path cannot promise exact cold
placement for arbitrary immediate code. Keep it outside this experiment.

Use raw ImGui before or after the row. A raw call between declarations would
run before the entire row. Editors with borrowed `ref` data, wrapping text,
nested layouts, arbitrary callbacks, host services and cross-frame prediction
are outside this slice. A single-line editor stores the string value and
reports edits after submission. Never store a managed pointer in a queued descriptor.

## Run the offscreen checks

From the repository root with the .NET 11 SDK, generate the ignored RAII
sources first, as required by the existing solution. The UI library targets
net9.0 for this experiment. The check executable follows the net11.0 console
sample. Neither choice commits the public package to a support matrix.

```powershell
dotnet run --project tools/TedToolkit.Hexa.Raii.Generator -c Release
dotnet run --project TedToolkit.Hexa.UI.Checks -c Release
```

## Evidence required

Use a real offscreen ImGui context. Check cold geometry, dynamic siblings,
weighted space, overflow, stable IDs, press and release, disabled activation,
empty rows, scope balance and one-shot guards. Measure warmed managed bytes on
the submitting thread for fixed labels separately from frame setup, native
allocations and application string construction. Report the tested environment.
The design makes no allocation claim for cold runtime initialization.
