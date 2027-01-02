# 2. One borrowed Ui

[Architecture](README.md) · [Issue plan](issue-plan.md) · #48–#54, #77

## Decision

Use the same `Ui` parameter for a window root, a row, a grid cell and an
external helper. It identifies the receiving layout node and carries its
root, effective theme and native identity. The application passes lasting
data separately. See [state ownership](state-and-lifetime.md).

| Owner or borrow | Responsibility |
| --- | --- |
| `WindowScope` | Match native window or child entry and exit, even if hidden. |
| `UiRoot` | Own a default column, submission, cancellation and automatic completion. |
| Typed layout scope | Configure a row, column, grid, wrap or stack and close its declarations. |
| `Ui` | Borrow a destination, append controls and open children. No ownership or service lookup. |

## One function, several destinations

```csharp
static void Setting(Ui ui, string title, UiState<bool> enabled)
{
    ui.Text(title);
    ui.CheckBox("Enabled").Draw(enabled);
}

using var root = window.BeginUi();
var ui = root.Content;
Setting(ui, "Notifications", preferences.Notifications);
using (var grid = ui.Grid(2))
{
    Setting(grid.Cell(key: network.Id), network.Name, network.Enabled);
    Setting(grid.Cell(key: audio.Id), audio.Name, audio.Enabled);
}
ui.Text("End of settings");
```

Here each ID is a stable integer from the application. Each value is
owned by a typed object. A cell contributes one child column. Passing
`row.Content` appends siblings directly. Passing `row.Cell()` groups the
same declarations in one column. End a child before declaring the next
sibling. A cell borrow ends at the next sibling or parent close.

## Ownership and compatibility

- A borrowed `readonly ref struct` may be passed by value. Copies do not
  acquire disposal rights. Reject writes after closure or generation reuse.
  Closing a hidden scope balances native entry without adding child items.
- `Draw` returns the originating `Ui`. Chaining in a nested cell must
  never jump to `Ui.Current`. Scope forwarding is a convenience. Use
  `scope.Content` for third-party extensions so C# resolves the actual receiver.
- Row alone exposes weighted spacers, Grid owns columns and spans, and
  Stack owns layer anchors. Prefer type errors for unsupported options.
- Keep native calls between completed roots or in a measured native leaf.
  A raw cursor operation cannot depend on unfinished sibling geometry.
  The [native integration guide](../composition.md) covers current components.

Today `Ui` uses the active native context and `Layout` represents measured
content. Preserve these entry points through a documented migration. A
conversion alone cannot reconcile their callback timing or cursor behavior.
Verify one helper across root, row, column, grid, wrap and stack, plus
nested calls under two owners with identical captions.
