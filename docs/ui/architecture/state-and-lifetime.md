# 7. State ownership and lifetime

[Architecture](README.md) · [Issue plan](issue-plan.md) · #96–#105

## Decision

A view takes a typed state object or ordinary arguments. Its caller chooses
the owner. A host that already uses dependency injection (DI) can construct
that owner once per window or document. The same view works when a caller
constructs the object with `new`.

Retire the proposed string-keyed `ui.State` and `ui.Remember` APIs and the
implicit state store. Looking up a single instance by type on `Ui` also
leaves two editors of the same type ambiguous. Hexa.UI has no need for a
service locator, container dependency, call-order state slots or a global
state dictionary. The host can use its existing DI setup.

| Lifetime | Owner | Example | End or reset |
| --- | --- | --- | --- |
| Application | Application or shared service | Persistent settings repository | Host shutdown |
| Document | Document session | Model, undo history, unsaved changes | User closes the document |
| Window or pane | View instance or typed state | Search filter, layout preference, selected tab | Owner closes or explicitly resets it |
| Logical item | Item model or application collection | Expanded state of a device in a virtual list | Item removal under application policy |
| Native interaction | ImGui and UI input handling | Focus, capture, caret, IME composition | Interaction ends or its target disappears |
| Declaration and result | Layout root and frame | Borrowed `Ui`, widget context, edit handle | End of the borrow or frame as specified by the handle |

## Start with a field

**Current API.** This example uses the existing measured checkbox and
[`UiState<T>`](../../../src/TedToolkit.Hexa.UI/LayoutComponent.cs). The
caller creates the panel once. Only the layout is opened per frame.

```csharp
using TedToolkit.Hexa.UI;

public sealed class PreferencesState
{
    public UiState<bool> ShowAdvanced { get; } = new(false);
    public UiState<bool> ShowHints { get; } = new(true);
}

public sealed class PreferencesPanel
{
    private readonly PreferencesState _state;

    public PreferencesPanel(PreferencesState state) => _state = state;

    public void Draw(Ui ui)
    {
        using var form = ui.Column();
        form.CheckBox("Advanced options").Draw(_state.ShowAdvanced);
        if (_state.ShowAdvanced.Value)
            form.CheckBox("Show hints").Draw(_state.ShowHints);
    }
}
```

Construct `new PreferencesPanel(new PreferencesState())` once per panel
outside the draw loop. The two booleans have different field names and the
same value type. Renaming the caption cannot exchange them. A static view
function can accept `PreferencesState` directly. Ordinary fields with
cached `OnChange` delegates remain the first choice for business edits.
A `UiState<T>` is convenient when the only edit operation is assignment.

The measured checkbox writes its bound value during native submission.
The branch above reads the value available during declaration. A toggle
changes the branch on the next draw. A host that sleeps while idle should
schedule a redraw after a relevant edit. Keep the view single-execution.
[Current binding paths](../../../src/TedToolkit.Hexa.UI/LayoutEditors.cs)
and [host wakeup](../fluent.md#idle-and-wakeup-ownership) describe the
separate responsibilities.

## Optional host DI

**Host integration sketch.** A host using
[TedToolkit.DependencyInjection](https://github.com/TedToolkit/TedToolkit.DependencyInjection)
can annotate the two concrete classes above with `[Scoped]` and call its
generated registration method once at startup. For a project named
`Example.App` the call is `services.AddExampleAppModule()`. Another host
can register both with `AddScoped<T>()`. Choose one registration path.
The attributes, provider and service resolution stay in the application.

```csharp
// Host code with Microsoft.Extensions.DependencyInjection in scope.
// The scope encloses the window's entire session, including every frame.
using var windowScope = scopeFactory.CreateScope();
var panel = windowScope.ServiceProvider.GetRequiredService<PreferencesPanel>();
RunWindow(panel);
```

Here `RunWindow` stands for the host loop until the window actually closes.
A host that interleaves several windows keeps the scope with each live
window and releases it on close. Resolve at creation, never during each
`Draw`. Inject concrete dependencies into a constructor. Do not inject a
borrowed `Ui`, keep it across an await, or let a singleton capture a window
scope. DI manages object construction and lifetime. Saving or restoring
settings across application restarts remains an application operation.

### Multiple instances of the same type

- **Two windows.** Open two independent scopes for isolated drafts. Close
  one and the other still has its original state.
- **Two editors in one window.** Resolving the same scoped service twice
  shares it. Give the owner distinct `Left` and `Right` fields, each built
  with a fresh state, or inject a typed factory. Share a state object
  deliberately when two views edit the same draft. Avoid keyed services
  for field names and a DI scope per list row.
- **One document in two windows.** Pass the same document session explicitly
  and separate view state for each window. Decide who closes the document
  when the last view disappears. Independent scopes do not imply a shared
  document.
- **Dynamic rows.** Keep item state on the model or in an owner collection
  indexed by a domain ID such as `DeviceId`. Supply the stable native item
  ID separately. Remove owned state when the item is permanently deleted.
  Filtering or scrolling past it does not imply deletion.

## Identity, editing and cleanup

A native ID disambiguates submissions and preserves input routing. A field
or object reference decides which persistent value is edited. Keep them
separate. A new instance can reuse a caption, and the same state can be
shown in two cells with distinct native IDs. Use existing integer IDs or
an explicit domain-to-native mapping for moving items. Legacy `Key(string)`
and ImGui label suffixes belong to native compatibility. No user-supplied
string key is required for state, DI, styles or per-frame result lookup.

Hiding a panel, changing theme or reopening a layout root leaves its
owner intact. On disappearance release stale interaction capture. On an
object switch the application decides whether to apply, discard or retain
a draft. The [Gallery inspector](../../../samples/TedToolkit.Hexa.UI.Gallery/Views/PartInspector.cs)
chooses to discard it. Root cancellation cannot roll back earlier writes.

On actual close, stop scheduling work for the owner, cancel or drain its
pending operations and guard against late callbacks. Dispose resources
exactly once through the owning scope or explicit owner. Use async disposal
when required. The host must coordinate thread-affine native teardown while
the device and context are still alive. Do not let a widget dispose a
borrowed service. A process-wide store or per-frame eviction policy is
unnecessary.

## Checks for future work

Verify plain construction and DI produce the same edits, two same-type
panels remain independent, a shared draft is intentional, and reorder,
localization, hide/show and virtualization preserve the expected values.
Check close/reopen resets only the intended state, capture never transfers
to a replacement and a late completion cannot update a closed view.
Measure warmed draws separately from scope creation. The [plan](issue-plan.md)
connects #96–#105 to scope ownership (#49), native identity (#52 and #80),
per-frame storage (#66), binding (#79) and compatibility checks (#83).
