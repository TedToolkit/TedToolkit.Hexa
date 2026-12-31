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
using (var row = Ui.Current.Row().Draw())
{
    row.Text("Project");
    row.Spacer();
    row.Button("Open").OnClick(OpenAction);
    row.Button("Save").Disabled(!canSave).OnClick(SaveAction);
}
```

See [cached actions and dynamic captions](functions.md#several-actions-at-the-right-edge).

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
   Only query additional native state for [requested snapshots](fluent.md#button-results-on-demand).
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
