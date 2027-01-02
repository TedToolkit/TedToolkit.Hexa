# UI execution and event timing

**Status** The design principles below guide future work. The examples use
today's API. The roadmap is a proposal. The [scope contract](scopes.md)
remains the reference for existing applications.

See the [architecture index](architecture/README.md) for the seven design
decisions and [the target execution contract](architecture/execution-model.md)
for the proposed root sequence. Persistent state stays with
[typed application owners](architecture/state-and-lifetime.md).

## Design principles

1. **Use ordinary C# functions.** A view can accept a UI context and use
   normal control flow. Component classes and view models are optional.
2. **Make views portable across containers.** Aim for one public `Ui`
   parameter for a function used in a window, a row or a grid cell. Today
   a measured cell takes `Layout`. A common context must still respect
   the lifetime of its owner.
3. **Give custom widgets the same capabilities as built-ins.** Both should
   participate in sizing, stable identity, clipping, focus, styling and
   interaction results through public APIs.
4. **Keep layout declarative and interaction predictable.** A complete
   group should preserve source order and keyboard traversal. Reading a
   result should make its timing clear.
5. **Keep state explicit and interoperate with ImGui.** Applications own
   persistent state. Preserve immediate-mode authoring, RAII scopes, native
   escape hatches and zero managed allocation for warmed, unchanged draws.
   See the [measurement boundaries](verification.md).

## When can a button answer?

Consider a row with a title, a flexible spacer, Cancel and a conditional
Save. Cancel must end at the right edge when it stands alone. With Save
present, Cancel must move left by the width of Save plus the gap.

At the line `if (row.Button("Cancel").Clicked())`, both versions of the
program have declared exactly the same controls. The next statement might
even decide whether to show Save based on the result of Cancel. A pointer
at the right edge can therefore belong to two different buttons.

With a single execution of the caller, an ordinary C# boolean must be known
before that branch runs. If ImGui must hit-test the final current-frame
rectangle, all siblings that can affect it must already be known. Moving
the pixels later cannot repair a click already delivered to the application.
This limitation applies to layout-dependent results. A button in a known
fixed rectangle can answer immediately.

## How CPUI keeps inline conditionals

This comparison uses CPUI revision `18308d38`, the reference in
[composition](composition.md#layout-contract). A **pass** builds one
description of the UI. A displayed frame can contain several passes.

1. At the start of an input frame, CPUI [checks the previous hit regions](https://github.com/DEEIX-AI/cpui/blob/18308d381af0814898cd6e10f7ba81a16f57d48e/crates/cpui/src/context/pointer.rs#L111-L131)
   with the current pointer. A press captures the hot ID. For an ordinary
   primary click the [release checks that ID again](https://github.com/DEEIX-AI/cpui/blob/18308d381af0814898cd6e10f7ba81a16f57d48e/crates/cpui/src/context/pointer.rs#L520-L525).
   This happens [before the new view is built](https://github.com/DEEIX-AI/cpui/blob/18308d381af0814898cd6e10f7ba81a16f57d48e/crates/cpui/src/context.rs#L1593-L1670).
2. During declaration, [the button obtains its ID and response](https://github.com/DEEIX-AI/cpui/blob/18308d381af0814898cd6e10f7ba81a16f57d48e/crates/cpui/src/ui/button.rs#L427-L455).
   The [response checks the current enabled state and the stored click ID](https://github.com/DEEIX-AI/cpui/blob/18308d381af0814898cd6e10f7ba81a16f57d48e/crates/cpui/src/ui.rs#L2282-L2314).
   The caller can branch now. The input is fresh, while the hit regions
   describe the UI the user saw. There is no mandatory extra display frame
   before the branch runs. [Key changing lists](https://github.com/DEEIX-AI/cpui/blob/18308d381af0814898cd6e10f7ba81a16f57d48e/crates/cpui/src/ui.rs#L1330-L1349)
   so the same logical item keeps its identity.
3. CPUI [builds the view, resolves widths, wraps text and resolves heights](https://github.com/DEEIX-AI/cpui/blob/18308d381af0814898cd6e10f7ba81a16f57d48e/crates/cpui/src/context.rs#L1499-L1526).
   It [records clipped hit regions and layers](https://github.com/DEEIX-AI/cpui/blob/18308d381af0814898cd6e10f7ba81a16f57d48e/crates/cpui/src/context.rs#L2009-L2028)
   for subsequent input processing.
4. When state, focus or hover needs another pass, CPUI can call the
   application view again. It [clears transient click state](https://github.com/DEEIX-AI/cpui/blob/18308d381af0814898cd6e10f7ba81a16f57d48e/crates/cpui/src/context.rs#L1538-L1565)
   before rebuilding. A separately bound action is queued for the next
   pass, distinct from the button's inline click bit. The [pass loop](https://github.com/DEEIX-AI/cpui/blob/18308d381af0814898cd6e10f7ba81a16f57d48e/crates/cpui/src/context.rs#L1386-L1440)
   has a [limit of four](https://github.com/DEEIX-AI/cpui/blob/18308d381af0814898cd6e10f7ba81a16f57d48e/crates/cpui/src/context.rs#L75-L76) in this revision.
   Unsettled work can request another frame. [Painting follows the loop](https://github.com/DEEIX-AI/cpui/blob/18308d381af0814898cd6e10f7ba81a16f57d48e/crates/cpui/src/context.rs#L1307-L1337).

These are two independent choices. Prior geometry makes the early answer
possible. Rebuilding lets earlier declarations reflect a later state
change. Clearing the click flag does not make arbitrary code in a view
safe to repeat.

## Choosing a pattern in Hexa today

| Need | Pattern | When the result is available |
| --- | --- | --- |
| A later statement needs a decision about an already placed control | Direct `Ui` call or inline `Layout` query | On the calling line. An inline layout query commits the pending prefix. |
| A complete group must align, wrap or stack together | Register `OnClick` or `OnChange`, finish with `Draw()` and avoid early queries within the group | The root dispatches handlers after native submission. |
| A complete group must align and the caller wants ordinary `if` statements | Keep local handles, finish the root, then read the results | In the same frame, after the complete group was submitted. |

### Use a handler for an action

```csharp
static void Actions(Ui ui, bool canSave, Action cancel, Action save)
{
    using var row = ui.Row();
    row.Text("Settings");
    row.Spacer();
    row.Button("Cancel").OnClick(cancel).Draw();
    row.Button("Save").Disabled(!canSave).OnClick(save).Draw();
}
```

Use cached handlers in hot paths. The advantage here is that both captions
are available at measurement time. The delegate is one way to defer the
work. A direct `Ui.Button` invokes its handler during native submission.
A layout handler waits for the root, even when an inline query submits
some controls earlier.

### Use local handles for a decision

```csharp
enum SettingsAction { None, Cancel, Save }

static SettingsAction ReadActions(Ui ui, bool canSave)
{
    using var row = ui.Row();
    row.Text("Settings");
    row.Spacer();
    var cancel = row.Button("Cancel");
    var save = row.Button("Save").Disabled(!canSave);

    row.Submit();
    if (cancel.Clicked()) return SettingsAction.Cancel;
    if (save.Clicked()) return SettingsAction.Save;
    return SettingsAction.None;
}
```

Here `row` is the root. Only a root can call `Submit()`. An explicit
submit makes the boundary visible and subsequent disposal does no work.
The first `Clicked()` can also submit the pending group if all siblings
have already been declared. A nested group that depends on later siblings
of its parent needs to wait for the enclosing layout as well.

### Keep one owner for each side effect

- A layout button stores its click bit. Repeated reads return the same
  result. Calling Save in two branches, or in a branch and a registered
  handler, can save twice. Use one path for the action.
- `Changed(ref value)` writes back before returning. Explicit bound edits
  are applied by `Submit(edits)` before callbacks. Root callbacks run in
  registration order. Components receive `OnDrawn` children first.
- `Cancel()` discards pending work and callbacks. It cannot undo native
  submissions or application effects that already happened. A throwing
  callback stops dispatch. Disposal does not replay completed work.
- Do not keep a layout handle across frames. Use stable keys for moving
  items and keep raw ImGui calls outside unfinished measured groups.

See [result reads](../../src/TedToolkit.Hexa.UI/LayoutStorage.cs#L312-L344),
[prefix submission](../../src/TedToolkit.Hexa.UI/LayoutScope.cs#L24-L52),
[root completion](../../src/TedToolkit.Hexa.UI/Layout.cs#L223-L273) and
[explicit edits](../../src/TedToolkit.Hexa.UI/LayoutBindings.cs#L74-L88).

## Proposed direction

1. **Make the boundary observable.** Keep current inline queries compatible.
   Teach complete-group declarations first for dependent siblings. Use the
   Gallery toolbar as a regression case. Consider a diagnostic for an
   early query followed by another right-aligned action. Avoid warning on
   every inline query.
2. **Separate placement from reading.** Let an eventual shared response
   expose a completed result without implicitly submitting more controls.
   Distinguish pending, submitted and expired handles. Keep immediate
   decisions explicit. Preserve a delegate-free path for local decisions.
   Do not silently change the meaning of existing `Clicked()` calls.
3. **Unify composition on that contract.** Give functions a common context
   across containers. Resolve width before wrapped height. Test the same
   response, sizing and identity rules with an external widget before
   migrating built-ins.
4. **Evaluate previous-layout input separately.** If inline decisions
   before unknown siblings are essential, prototype a keyed button group
   in isolation. Define who owns input, focus and capture. Suppress duplicate
   native activation. Keep ordinary application functions single-execution
   by default. Any repeatable build phase needs an explicit side-effect
   policy and a bounded cost.

### Acceptance cases for a prototype

- Compare a complete row using callbacks with the same row using handles.
  Check first appearance, translated labels, conditional Save, narrow
  widths, DPI changes, tab order and actual release targets.
- Press one item, then reorder, disable, hide or remove it before release.
  A replacement at the old location must never inherit the press. Check
  clipping, overlapping layers and a control with no prior hit region.
- Verify one dispatch per activation, repeatable reads, cancellation and
  exception paths. Exercise keyboard activation and native controls in
  adjacent scopes. Measure cold cost, steady-state allocations and the
  number of view builds per frame independently.
