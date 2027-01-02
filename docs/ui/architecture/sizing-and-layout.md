# 3. Sizing and constraints

[Architecture](README.md) · [Issue plan](issue-plan.md) · #55–#63

## One request per axis

| Request | Meaning |
| --- | --- |
| `Length.Auto` | Use intrinsic content size subject to limits. |
| `Width(240)` or `Length.Fixed(240)` | Request a logical dimension. |
| `Length.Fill(weight)` | Share surplus above the reserved minimum. Weight defaults to one. |

Apply the same model to both axes of controls, containers and custom leaves.
Explicit min and max constrain the request. A parent resolves the actual
bounds, then intersects them with the visible clipping area. Use finite
nonnegative dimensions, positive finite weights and ordered limits. Reject
invalid requests early. An unbounded axis has no surplus to distribute,
so Fill measures as content there. A bounded root can give a flexible
body the space remaining between header and footer.

```csharp
using var row = ui.Row().Gap(8).Overflow(Overflow.Stack);
using (var left = row.Column().Width(Length.Fill()).MinWidth(200).MaxWidth(320))
    Navigation(left.Content);
using (var right = row.Column().Width(Length.Fill(2)).MinWidth(400))
    Document(right.Content);
```

## Allocation order

1. Measure intrinsic minimum and preferred widths. Padding belongs inside
   the box. Deduct insets and inter-item gaps once. Empty groups leave no
   phantom gap. A themed card must account for its surface inset once.
2. Reserve constrained fixed and auto requests and flexible minimums.
   Divide the surplus by positive weight. A spacer has zero minimum.
   Freeze saturated items and redistribute until no eligible item remains.
   Apply alignment to unclaimed space. Round cumulative boundaries to avoid drift.
3. Resolve child widths top-down. Wrap text and calculate heights using the
   assigned width. A 16:9 image reports height `width * 9 / 16`. Preserve
   single-line fast paths. Never replay a view during measurement.
4. Distribute bounded vertical space, position layers, clip and submit.
   A clipped area cannot be activated outside its visible intersection.

| Available width | Left | Gap | Right | Reason |
| ---: | ---: | ---: | ---: | --- |
| 608 | 200 | 8 | 400 | Only the minima fit. |
| 848 | 280 | 8 | 560 | The surplus of 240 splits into 80 and 160. |
| 1208 | 320 | 8 | 880 | The left cap redirects all remaining space. |

Below 608 the example stacks the columns. Define policies per container.
Clip retains the request and restricts visibility and input. Shrink expressly
permits reducing below the minimum. Wrap breaks lines. Stack changes the
axis. Preserve the compact trailing action group in existing toolbars.
Keep scrolling an explicit container concern.

## Grids and scale

Allow mixed fixed, auto and weighted tracks. An auto label track takes
its width from contributing cells across rows. Resolve single-track needs
before distributing a spanning deficit. Keep equal and weighted grids.
Reserve `MinColumnWidth` for responsive column selection and `MinWidth`
for the grid box on the new surface. Legacy [Grid.MinWidth](../../../src/TedToolkit.Hexa.UI/LayoutOptions.cs)
controls column count and needs an explicit migration.

Use logical units in the proposed API, retain an explicit native-pixel
escape hatch and define one scale conversion boundary per host. Do not
scale host-adjusted font or style metrics twice. Verify fractional DPI,
localized labels, narrow nested cells, height changes and pointer targets.
See [theme metrics](themes-and-styles.md) and [current layout behavior](../composition.md).
