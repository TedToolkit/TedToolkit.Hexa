# 1. Execution and event timing

[Architecture](README.md) · [Issue plan](issue-plan.md) · #47, #51, #68, #78

## Decision

Run each view once per declaration. Prefer cached delegates for actions
that can wait for the complete layout. A result handle supports a local
decision after the root finishes. Keep current-frame native hit testing.

The [current execution guide](../execution-model.md) explains the
right-aligned Cancel/Save counterexample, the CPUI comparison and the two
patterns available today. The [scope contract](../scopes.md) remains
authoritative for existing callers.

## Proposed root sequence

1. Collect controls, value snapshots, typed bindings and event subscriptions.
   Closing a child ends its declarations. Its parent can still affect geometry.
2. Measure, resolve width, wrap, compute heights and arrange. A measurement
   may run again. It cannot consume input, emit events or replay view code.
3. Submit visible native controls once in declaration order, with the final
   clip, identity and theme. Record responses per mount. Bound state can
   update at submission. Emitting an event records its payload.
4. Apply explicit edits. Mark the root complete before dispatch. Invoke
   activated handlers in registration order. Notify components children first.
   If a handler throws, stop dispatch, clear pending callbacks and propagate.
5. Schedule a later draw when a change affects earlier content. A second
   disposal cannot replay effects. Cancellation discards pending work and
   cannot undo a native call or application state already changed.

For a Save handler that reads the form, register value updates before Save.
For the proposed same-editor change and commit pair, capture the final
typed value once. Deliver Change before Commit even if configured in reverse.
One candidate for #78 is to order the pair within its two reserved positions,
leaving unrelated callback positions unchanged. A test with an intervening
handler must settle the observable order before that rule becomes public.

## Two ways to consume a result

```csharp
using var root = window.BeginUi();
var ui = root.Content;
ui.Button("Save").OnClick(save).Draw();
ui.Button("Preview").Draw(out var preview);
root.Submit();
if (preview.Clicked) OpenPreview();
```

Use one owner for each side effect. A handle observes the same recorded
response on repeated reads. A new property read never commits a prefix.

| Handle state | Proposed observation |
| --- | --- |
| Pending | `IsReady` is false. A value read reports premature access. |
| Ready | Read activation, final value or bounds without further submission. |
| Cancelled | Report cancellation. Never manufacture a successful edit. |
| Expired | Detect stale frame or generation. A reused slot cannot supply the next frame's data. |

Legacy `Clicked()` and `Changed(ref value)` can complete a pending prefix
on the calling line. Keep their behavior explicit during migration. Test
wide, wrapped and stacked toolbars, keyboard navigation, release after
reordering, disabled items, explicit submission plus disposal and failures.
