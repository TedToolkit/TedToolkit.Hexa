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

When a request submits a single button immediately after a spacer, retain
the spacer's left boundary. For subsequent buttons, subtract the style gap
and the current measured width from the last button's left edge. If there
is insufficient room, resume at the right edge below the tallest item.
A non-button ends the sequence. No prior frame, guessed width, callback
or additional control pass is involved. The same calculation runs inside
grid cells. Native Tab order follows submission order. A group declared
before the first request keeps its ordinary left-to-right layout.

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
