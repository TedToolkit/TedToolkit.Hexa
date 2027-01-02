# Hexa.UI architecture

**Phase 1 · Design and sequencing.** This is a design record for
[#22](https://github.com/TedToolkit/TedToolkit.Hexa/issues/22).
The [current guide](../fluent.md) and [scope contract](../scopes.md)
describe the shipped surface. Names and examples in the seven chapters are
design sketches unless explicitly marked **Current API**. A proposal here
does not imply an implementation or a package dependency.

## Start with a settings window

A window owns its preferences and a draft. A function receives a borrowed
`Ui` and the data it needs. It can run in a window or in a grid cell.
The function declares the form once. A complete root measures all controls,
submits them in source order and delivers changes before a later registered
Save action. A second window gets its own draft. Both can share the same
application service.

| Design question | Decision |
| --- | --- |
| [1. When is a click available?](execution-model.md) | Prefer cached delegates. Read local handles after submission. |
| [2. Where does a helper append controls?](ui-context.md) | One borrowed `Ui` names the destination. Owners close scopes. |
| [3. How large is a control?](sizing-and-layout.md) | Resolve width, wrap text, then measure height. |
| [4. How does a package add a widget?](widget-extension.md) | Use public measurement, interaction and event contracts. |
| [5. What does the last call do?](api-conventions.md) | `Draw` declares, `Begin` enters a native scope, `Submit` completes a root. |
| [6. Which style applies?](themes-and-styles.md) | Carry the effective theme from declaration through painting. |
| [7. Who owns a value between frames?](state-and-lifetime.md) | Typed application objects own state. The host can construct them directly or use dependency injection. |

## Boundaries

- Hexa.Raii manages native lifetimes. Hexa.UI handles composition, layout,
  interaction and events. Native rendering and host packages remain optional.
- Keep ordinary functions, application-owned data and stable native identity.
  No string lookup is required to retain state. A caption is display data.
- A host may use a DI scope per independent window or document. A frame,
  layout root or hidden panel does not start or end that scope.
- Keep warmed, unchanged UI draws allocation-free as a target. Report cold
  construction, capacity growth, application, host and renderer costs separately.
  Existing [verification results](../verification.md) cover the paths they name.

## Planning boundary

The [issue plan](issue-plan.md) maps 59 children of #22 to responsibilities,
dependencies and an ordered path through the work. Chapter 7 covers
typed state and optional host DI in #96–#105. The string-keyed state
store proposal has been withdrawn.

The next decision point is whether to authorize a small end-to-end validation.
This phase contains documentation and a dependency review only. No prototype,
migration, benchmark run or release is part of it.
