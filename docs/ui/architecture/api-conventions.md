# 5. Public API conventions

[Architecture](README.md) · [Issue plan](issue-plan.md) · #74–#83

## Read a call from left to right

Put labels, display content and required dependencies at entry. Configure
optional appearance and behavior on the builder. Register handlers and
pass the current editable value to the terminal call.

| Family | Proposed call | Effect |
| --- | --- | --- |
| Simple content | `ui.Text(title)` | Append directly |
| Configurable content | `ui.Label(title).Wrap().Draw()` | Append one label |
| Display | `ui.ProgressBar(progress).Draw()` | Display a supplied value |
| Command | `ui.Button("Save").OnClick(save).Draw()` | Register an action |
| Editor | `ui.Slider("Volume").Range(0, 100).OnChange(setVolume).Draw(volume)` | Register a typed edit |
| Layout | `using var grid = ui.Grid(2)` | Own an open container |
| Native owner | `using var window = Ui.Window(title).InitialSize(800, 600).Begin()` | Own the native scope |
| Root | `using var root = window.BeginUi()` | Own submission and dispatch |

`Draw` on the proposed widget builder appends once and returns the
originating `Ui`. `Submit` is root-only. Automatic completion on disposal
remains available. Existing window `Draw` and initial-only `Size` retain
their documented meaning during migration. See [today's guide](../fluent.md).

## Configuration and results

- Creating or copying a builder reserves no layout slot. Independent value
  copies can be styled separately. A skipped terminal call leaves no gap,
  identity change or callback. Document this change from today's measured
  button, which reserves a slot when constructed.
- Keep optional settings available after registration. A slider range may
  establish its numeric type. After that, width, disabled state, styling
  and registration can be composed in either order. Repeated explicit
  settings on one dimension use the last value. Diagnose duplicate handlers
  for the same event where only one is supported.
- Use `OnClick/Clicked` for primary activation including keyboard input,
  `OnRightClick/RightClicked` for secondary input, `OnChange/Changed` for
  a new value and `OnCommit/Committed` for confirmation. Activating an
  already selected tree node can raise `OnActivate` without a change.
  See [event order](execution-model.md).
- Prefer cached delegates. Use `Draw(value, out var edit)` and read
  `edit.Value` after submission for a decision, or `Draw(typedState)` for
  assignment. An ignored editable value deserves a diagnostic. Preserve
  explicit ref write-back and stack-bound edits on their documented paths.
- A label is display content. Use stable application IDs for moving items.
  Existing string IDs and hidden suffixes are native compatibility inputs.
  Never use the label, a string or call order to retrieve persistent values.
  See [ownership](state-and-lifetime.md).
- Use `Disabled()` to prevent interaction. `ReadOnly()` preserves applicable
  selection and copy behavior. A normal C# conditional can omit a widget.

## Compatibility review

DatePicker keeps a typed calendar owner distinct from a selected date.
TreeView retains multi-selection, activation and virtualization. PropertyGrid
can lend a labeled cell to a third-party editor. Test forwarding from a nested
cell, stored builders, nullable values, named arguments, overload inference
and a consumer without a generator. Keep diagnostics for a discarded chain
or provably premature result separate from performance suggestions. An
automatic fix must preserve evaluation order, identity and event timing.
