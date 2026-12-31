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
After a spacer, test buttons from the right edge inward. Save stays on
the right even if the Open action is conditional or its label changes.

```csharp
using (var row = new Ui().Row())
{
    row.Text("Project");
    row.Spacer();
    if (row.Button("Save").Disabled(!canSave).Clicked())
        Save();
    if (row.Button("Open").Clicked())
        Open();
}
```

If several buttons are already declared at the first request, measure
that group together in declaration order. See [both examples](functions.md#several-actions-at-the-right-edge).

## Ownership and sequence

1. A local readonly `ref struct` borrows a reusable list of value descriptors.
   A descriptor holds the label, flags, weight or measured width and the
   resulting native item state. A stack-only handle stores a slot index and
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
   For a narrow row that cannot fit the fixed content and gaps, stack real
   items vertically and omit spacers. A single inline action following a
   spacer keeps its right anchor even on the next line. Very wide individual items follow
   native window clipping. An empty or spacer-only row submits nothing.
4. Submit each real item once in declaration order. The renderer owns balanced
   RAII scopes. Native buttons handle press, release, keyboard navigation and
   disabled state. Capture their return value and item rectangle immediately.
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
sources first, as required by the existing solution. The UI library targets
net9.0 for this experiment. The check executable follows the net11.0 console
sample. Neither choice commits the public package to a support matrix.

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
