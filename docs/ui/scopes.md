# Layout scope lifetime

The public model is a [scoped layout](functions.md). The native window,
style and font must stay active until the root closes. Layout does not
invoke application handlers during measurement, predict hits from the
previous frame or replay a view to discover its size.

## Internal submission sequence

1. A layout factory such as `Row()` opens one scope. Configure it before the first result.
   A root rents reusable storage on the render thread. Each child shares
   the root and keeps its own descriptors, cursor, extent and position
   in the grid. Slots identify items by index and frame generation.
2. A control declaration appends a value descriptor. A terminal call such
   as `Clicked()`, `Changed(ref value)` or
   `CheckBox(label, ref value)` requests the native result immediately.
3. The first request captures available width, screen origin and ID scope.
   Measure pending siblings and submit them in declaration order. Remember
   the submitted count in each container. On the next request only the
   current branch may grow. Earlier buttons retain their rectangles and
   click bits. Only subscribed buttons query secondary clicks. A row that runs out of space starts a new line.
4. Write the changed value back before returning from the terminal call.
   The reference never enters a reusable list. Repeated button reads use
   the same click bit. The application decides when to act on it.
5. Child disposal closes its declarations. Root disposal finishes pending
   work once, dispatches callbacks and notifies
   components in child-first order. Results expire on the next frame.
   When using explicit edits, call `Submit(edits)` before disposal. It applies
   the edits before callbacks. Disposal then skips the completed root.
   A copied layout scope shares the same state. Dispose only the owner.

## Right-aligned actions

Configure button events with `OnClick` and `OnRightClick` in either order.
Finish each button with `Draw()`. Editors register a handler with `OnChange`.
Each control accepts one handler per event. A button stores its cached
`Action` or `AsyncAction` in its own slot with a registration number.
Only activated handlers enter the root queue. Editors and explicit-state
handlers keep their typed entries in that queue. The root reserves space
at submission so a first press within the warmed capacity can be queued
without allocating. First use and capacity growth can allocate. A handler
can access its own state. The layout retains no reference to a caller's local.
An immediate query such as `Clicked()` submits the current prefix without
dispatching registered handlers.

The root measures pending siblings using the current font, gap and
frame padding. A spacer distributes spare width. If a trailing group
does not fit next to the title, it moves below the title. A group that
still cannot fit stacks in source order along the right edge.

After native submission, the root applies explicit edits and invokes
handlers for activated or changed controls in registration order, then
notifies components. A child closing never dispatches handlers. Changes
are visible after the root closes. Register editors before a Save action
if that action reads their new values. Use `Changed(ref value)` when a
later declaration in this scope depends on the result immediately.

Cancellation discards pending handlers, including activations from an
earlier inline query. A throwing callback stops dispatch, clears the
list and propagates the exception. The root is already complete, so
another disposal cannot repeat earlier commands. Keep the layout
closed while handling actions. Do not mutate its controls from a callback.
See [cached actions](functions.md#cached-actions-and-ordinary-fields).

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
repeated explicit draws and reading bounds before item submission.
`button.Clicked()` requests submission once and reuses the captured result.
Every submitted sibling samples its own subscriptions, including when an
earlier sibling triggered submission. Explicit completion seals configuration.
Handler eligibility depends only on registration and the native interaction.

Register events on one or more declared buttons before the first
immediate query submits them. See [button events](fluent.md#button-events).

## Cost

Frame storage retains peak capacity. Initial use and growth may allocate.
Text changes can produce new strings. See [verification](verification.md)
for measured paths and the rendering-thread allocation boundary.
