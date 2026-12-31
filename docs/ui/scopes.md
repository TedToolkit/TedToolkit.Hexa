# Layout scope lifetime

The public model is a [scoped layout](functions.md). The native window,
style and font must stay active until the root closes. Layout does not
invoke an application delegate, predict hits from the previous frame or
replay a view to discover its size.

## Internal submission sequence

1. A root rents reusable storage on the render thread. Each child shares
   the root and keeps its own descriptors, cursor, extent and position
   in the grid. Slots identify items by index and frame generation.
2. A control declaration appends a value descriptor. A terminal call such
   as `Clicked()`, `Response()`, `Changed(ref value)` or
   `CheckBox(label, ref value)` requests the native result immediately.
3. The first request captures available width, screen origin and ID scope.
   Measure pending siblings and submit them in declaration order. Remember
   the submitted count in each container. On the next request only the
   current branch may grow. Earlier controls retain their rectangles and
   their native responses. A row that runs out of space starts a new line.
4. Write the changed value back before returning from the terminal call.
   The reference never enters a reusable list. Repeated button reads use
   the same captured response. The application decides when to act on it.
5. Child disposal closes its declarations. Root disposal finishes pending
   work once, applies any explicit edits passed to Draw and notifies
   components in child-first order. Results expire on the next frame.
   A copied scope shares the same state. Dispose only the owner.

## Right-aligned actions

The [incremental generator](../../src/TedToolkit.Hexa.UI.Generator/RowGenerator.cs)
uses semantic symbols to recognize the fixed-caption pattern in the
[function guide](functions.md#several-actions-at-the-right-edge). It uses
[Roslyn interceptors](https://github.com/dotnet/roslyn/blob/main/docs/features/interceptors.md)
to substitute only the call to `Spacer()`. The generated method forwards
the row and weight and supplies a static array of later captions. The
package enables interception in `TedToolkit.Hexa.UI.Generated` and carries
the analyzer under `analyzers/dotnet/roslyn4.14/cs`. No Roslyn assembly
is required by the rendering application.

At the spacer, the UI measures those captions using the active font,
frame padding, current row gap and ImGui hidden-label rules. At the first
click request the row subtracts this reservation from available width.
Each subsequent button occupies its own position through normal forward
submission. Oversized groups stack in source order. This works on the
first frame, after a resize and inside a grid cell.

No hit is predicted. The generated code does not evaluate handlers,
conditions, styles or editor state. Unsupported patterns retain the
ordinary spacer. Without a known reservation, consecutive inline requests
fill its unused space from the right. A group declared before querying
any action is always measured together in declaration order.

## Limits

A stack needs the final layer order to distinguish covered and exposed
regions. A painted surface needs the final bounds to paint its background.
The first inline result inside either completes that group. Finish the
declarations before testing the buttons. Once the next sibling starts,
read a prior child's queued results after the root closes. Use separate
roots for raw ImGui commands that depend on the current cursor.

`using` also disposes on return and exception. If a declaration fails,
call `Cancel()` inside the scope before rethrowing to discard pending
work. Previous edits, native submissions and application side effects
remain effective. A native submission failure cancels the remainder
automatically to avoid replaying a partial tree.

The runtime checks reject stale handles, configuration after submission,
repeated explicit draws and reading the older passive result properties
before item submission. The method `button.Clicked()` requests a result.
The compatibility property `button.Clicked` only reads an already submitted item.

## Cost

Frame storage retains peak capacity. Initial use and growth may allocate.
Text changes can produce new strings. See [verification](verification.md)
for measured paths and the rendering-thread allocation boundary.
