# Issue ownership and implementation order

[Architecture](README.md) · [Parent #22](https://github.com/TedToolkit/TedToolkit.Hexa/issues/22)

This planning snapshot covers 59 issues, #47 through #105.
The dependency column transcribes each issue body's **Depends on** line.
The order below is one valid sequence. Group headings are recommendations.
Read each row independently to find work that can overlap.

## Resolve overlapping responsibilities

| Concern | Primary decision | Apply or verify elsewhere |
| --- | --- | --- |
| Event timing | #47 owns the root sequence. | #68 carries typed payloads. #78 names observations and resolves same-editor Change and Commit order. #79 covers write-back. |
| Context and lifetime | #48 defines the receiver. #49 owns submission rights. | #50 restricts scope operations. #77 names terminal calls. #53 and #70 divide native boundaries and drawing. |
| Builders | #51 unifies built-in paths. #69 supplies generic external builders. | #74–#76 set shared calling conventions. #81 migrates complex controls. #82 diagnoses misuse. |
| Persistent state | #96 defines [typed ownership](state-and-lifetime.md). #97 covers binding and #98 covers optional host DI. | #99–#102 cover multiple instances, identity, retention and reuse. #103–#105 cover teardown, redraw and verification. |
| Measurement | #55–#58 own requests, allocation and ordering. | #59–#62 handle spacing, grid, overflow and scale. #65 exposes the inputs. #86–#88 supply consistent theme metrics. |
| Extension boundary | #64 defines what a package can provide. | #67 handles input. #71 verifies a consumer. #72 evaluates real packages. #73 is optional. |
| Styles | #84 sets package boundaries. #89 defines typed style access. | #90 resolves tones and variants. #91 bridges native state. #92 migrates presets. #93 handles configuration. |
| Evidence | #54 owns Gallery usage and baseline scenarios. | #63 checks layout. #71 checks consumers. #83 checks API compatibility. #94 presents theme comparisons. #95 measures them. |

### State-specific clarifications

1. **#49, #96, #98 and #99.** A root borrows data for one frame. A typed
   owner can live across many frames. Show direct construction and optional
   host DI with two independent panels and a deliberately shared draft.
2. **#52, #69, #80 and #100.** Integer or mapped domain IDs identify native
   mounts. Existing `Key(string)` and hidden label suffixes are compatibility
   topics. Application data lives in typed owners, independent of native IDs.
3. **#66, #79, #97, #101 and #102.** Distinguish frame-local results,
   editor write-back, reusable objects and the application's draft policy.
   A hidden or virtualized widget can release capture while retaining data.
4. **#83 and #103–#105.** Check actual session close, async completion,
   redraw ownership and native resource teardown separately from scope exit.
   Keep service resolution outside the render loop.

### Before future implementation

Capture current API signatures and performance baselines for #54, #63,
#83, #95 and #105 before touching hot paths. Their rows below indicate final
validation. Discussing scenarios is part of planning. Collecting baselines,
building prototypes and changing packages are later work.

## Ordered issue map

### 1. Establish ownership and terminology

Decide where a view appends, who ends it, when events fire and how native identity survives reorder. Establish application ownership alongside the frame contract.

| Issue | Depends on |
| --- | --- |
| [#47 Define the UI execution and event submission contract](https://github.com/TedToolkit/TedToolkit.Hexa/issues/47) | — |
| [#48 Unify Ui as the composition context](https://github.com/TedToolkit/TedToolkit.Hexa/issues/48) | #47 |
| [#49 Separate layout ownership from UI composition](https://github.com/TedToolkit/TedToolkit.Hexa/issues/49) | #47, #48 |
| [#96 Define typed UI state ownership and lifetime](https://github.com/TedToolkit/TedToolkit.Hexa/issues/96) | #47, #49 |
| [#98 Document optional host DI for window and document sessions](https://github.com/TedToolkit/TedToolkit.Hexa/issues/98) | #96 |
| [#74 Define Hexa.UI public API conventions](https://github.com/TedToolkit/TedToolkit.Hexa/issues/74) | #47, #48 |
| [#75 Standardize control entry points and argument placement](https://github.com/TedToolkit/TedToolkit.Hexa/issues/75) | #74 |
| [#50 Introduce typed layout scopes](https://github.com/TedToolkit/TedToolkit.Hexa/issues/50) | #48, #49 |
| [#52 Establish hierarchical widget identity](https://github.com/TedToolkit/TedToolkit.Hexa/issues/52) | #48, #49 |
| [#99 Support independent same-type panel state through explicit owners](https://github.com/TedToolkit/TedToolkit.Hexa/issues/99) | #96, #48, #52 |
| [#53 Define native interoperability boundaries](https://github.com/TedToolkit/TedToolkit.Hexa/issues/53) | #47, #49, #52 |
| [#77 Standardize Draw, Begin and Submit semantics](https://github.com/TedToolkit/TedToolkit.Hexa/issues/77) | #74, #49, #53 |

### 2. Resolve sizing and define the extension boundary

Use a nested form to specify assigned geometry and widget context. Place #55–#58 ahead of #51 to agree on width and sizing names before builder migration.

| Issue | Depends on |
| --- | --- |
| [#55 Introduce unified sizing primitives](https://github.com/TedToolkit/TedToolkit.Hexa/issues/55) | #48, #50 |
| [#56 Separate intrinsic measurement and layout resolution](https://github.com/TedToolkit/TedToolkit.Hexa/issues/56) | #55 |
| [#57 Implement constrained weighted space distribution](https://github.com/TedToolkit/TedToolkit.Hexa/issues/57) | #55, #56 |
| [#58 Resolve widths before wrapping and height measurement](https://github.com/TedToolkit/TedToolkit.Hexa/issues/58) | #56, #57 |
| [#59 Unify container padding and spacing](https://github.com/TedToolkit/TedToolkit.Hexa/issues/59) | #55, #57 |
| [#62 Define logical sizing and DPI scaling](https://github.com/TedToolkit/TedToolkit.Hexa/issues/62) | #55, #56 |
| [#51 Unify control builders and result handles](https://github.com/TedToolkit/TedToolkit.Hexa/issues/51) | #47, #48, #49 |
| [#64 Define the public Widget extension contract](https://github.com/TedToolkit/TedToolkit.Hexa/issues/64) | #47, #48, #52, #56 |
| [#65 Introduce MeasureContext and WidgetContext](https://github.com/TedToolkit/TedToolkit.Hexa/issues/65) | #64, #58, #62 |
| [#66 Implement reusable generic widget storage](https://github.com/TedToolkit/TedToolkit.Hexa/issues/66) | #64, #49 |
| [#102 Reuse complex widget state through typed owners and factories](https://github.com/TedToolkit/TedToolkit.Hexa/issues/102) | #96, #98, #99 |
| [#103 Define resource ownership and teardown for UI sessions](https://github.com/TedToolkit/TedToolkit.Hexa/issues/103) | #96, #98, #53, #66 |

### 3. Align behavior across built-ins and packages

Settle ordering, state write-back, input ownership, typed options and constrained geometry before integration. Mixed grid tracks and overflow can proceed independently of builder work.

| Issue | Depends on |
| --- | --- |
| [#67 Expose shared interaction primitives](https://github.com/TedToolkit/TedToolkit.Hexa/issues/67) | #65, #52, #53 |
| [#68 Integrate typed widget events and result handles](https://github.com/TedToolkit/TedToolkit.Hexa/issues/68) | #64, #66, #47, #51 |
| [#69 Provide reusable generic widget builders](https://github.com/TedToolkit/TedToolkit.Hexa/issues/69) | #64, #66, #68, #51, #55 |
| [#76 Standardize builder composition and declaration timing](https://github.com/TedToolkit/TedToolkit.Hexa/issues/76) | #74, #75, #51, #69 |
| [#78 Standardize events and result naming](https://github.com/TedToolkit/TedToolkit.Hexa/issues/78) | #74, #47, #68 |
| [#79 Consolidate editor state and binding patterns](https://github.com/TedToolkit/TedToolkit.Hexa/issues/79) | #74, #78, #51 |
| [#97 Unify explicit UiState binding and write-back semantics](https://github.com/TedToolkit/TedToolkit.Hexa/issues/97) | #96, #79 |
| [#80 Unify identity, labels and common modifiers](https://github.com/TedToolkit/TedToolkit.Hexa/issues/80) | #74, #76, #52 |
| [#100 Separate stable widget IDs from persistent item state](https://github.com/TedToolkit/TedToolkit.Hexa/issues/100) | #96, #52, #80 |
| [#101 Define state retention, draft reset and removal semantics](https://github.com/TedToolkit/TedToolkit.Hexa/issues/101) | #96, #99, #100 |
| [#104 Coordinate state changes with host redraw requests](https://github.com/TedToolkit/TedToolkit.Hexa/issues/104) | #97, #103, #47 |
| [#70 Introduce Canvas and native drawing scopes](https://github.com/TedToolkit/TedToolkit.Hexa/issues/70) | #65, #67, #53, #62 |
| [#60 Support mixed Grid track sizing](https://github.com/TedToolkit/TedToolkit.Hexa/issues/60) | #57, #58, #59 |
| [#61 Define layout overflow and constrained behavior](https://github.com/TedToolkit/TedToolkit.Hexa/issues/61) | #57, #58, #59 |

### 4. Resolve visual roles and native integration

Define theme contracts as soon as #64 and #74 allow. Verify dimensions and appearance share the same effective scope before preset migration.

| Issue | Depends on |
| --- | --- |
| [#84 Define the theme and style architecture](https://github.com/TedToolkit/TedToolkit.Hexa/issues/84) | #48, #64, #74 |
| [#85 Introduce semantic colors and color utilities](https://github.com/TedToolkit/TedToolkit.Hexa/issues/85) | #84 |
| [#86 Introduce theme metrics and spacing scales](https://github.com/TedToolkit/TedToolkit.Hexa/issues/86) | #84, #55, #59, #62 |
| [#87 Establish typography roles and font resolution](https://github.com/TedToolkit/TedToolkit.Hexa/issues/87) | #84, #58, #62 |
| [#88 Implement scoped theme inheritance](https://github.com/TedToolkit/TedToolkit.Hexa/issues/88) | #84, #85, #86, #87, #49 |
| [#89 Introduce typed widget styles and overrides](https://github.com/TedToolkit/TedToolkit.Hexa/issues/89) | #88, #65, #69 |
| [#90 Separate semantic tones from visual variants](https://github.com/TedToolkit/TedToolkit.Hexa/issues/90) | #85, #89, #76 |
| [#91 Integrate themes with native ImGui styling](https://github.com/TedToolkit/TedToolkit.Hexa/issues/91) | #88, #89, #90, #53, #70 |

### 5. Check consumers and migration boundaries

Review public consumers, controls, diagnostics and package compatibility together. Native integration findings from #72 can feed back into the public surface before release.

| Issue | Depends on |
| --- | --- |
| [#54 Migrate Gallery and establish performance baselines](https://github.com/TedToolkit/TedToolkit.Hexa/issues/54) | #50, #51, #52, #53 |
| [#63 Establish layout correctness and performance benchmarks](https://github.com/TedToolkit/TedToolkit.Hexa/issues/63) | #58, #59, #60, #61, #62 |
| [#71 Validate third-party widgets in an external assembly](https://github.com/TedToolkit/TedToolkit.Hexa/issues/71) | #67, #68, #69, #70, #63 |
| [#81 Align complex controls with the shared API](https://github.com/TedToolkit/TedToolkit.Hexa/issues/81) | #77, #78, #79, #80 |
| [#82 Expand API usage analyzers and code fixes](https://github.com/TedToolkit/TedToolkit.Hexa/issues/82) | #76, #77, #78, #79 |
| [#83 Establish public API compatibility and migration tests](https://github.com/TedToolkit/TedToolkit.Hexa/issues/83) | #80, #81, #82, #54, #71 |
| [#105 Validate state isolation, lifecycle and warmed allocation costs](https://github.com/TedToolkit/TedToolkit.Hexa/issues/105) | #97, #100, #101, #102, #103, #104, #54, #83 |
| [#72 Migrate RichText and evaluate Viewport integration](https://github.com/TedToolkit/TedToolkit.Hexa/issues/72) | #71, #53 |

### 6. Complete preset migration and evidence

Compare current and proposed presets and collect final compatibility, readability and allocation evidence.

| Issue | Depends on |
| --- | --- |
| [#92 Migrate Jade, Indigo and existing semantic styles](https://github.com/TedToolkit/TedToolkit.Hexa/issues/92) | #90, #91, #83 |
| [#93 Extend theme configuration and validation](https://github.com/TedToolkit/TedToolkit.Hexa/issues/93) | #85, #86, #87, #89, #92 |
| [#94 Build theme comparison and widget gallery](https://github.com/TedToolkit/TedToolkit.Hexa/issues/94) | #92, #54, #71 |
| [#95 Establish theme correctness and performance checks](https://github.com/TedToolkit/TedToolkit.Hexa/issues/95) | #91, #92, #93, #94, #63 |

### Optional investigation

Decide whether generation adds value after a handwritten external consumer works. It gates no other issue.

| Issue | Depends on |
| --- | --- |
| [#73 Explore optional Widget source generation](https://github.com/TedToolkit/TedToolkit.Hexa/issues/73) | #69, #71 |

## First future review point

Before expanding the migration, check one settings form in a window and
in two independent grid cells. It should keep delegated actions in order,
support one post-submit decision, respect assigned width and theme,
accept an externally defined switch and retain typed state across frames.
Compare direct construction with host DI. Check unchanged-frame allocations,
keyboard focus and native cleanup. This is a proposed acceptance scenario,
not a completed test.
