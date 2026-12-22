# GH2 example layout rules

Current user-approved rules, updated 3 December 2026 with preview-state and opening-view requirements. Use the saved examples under `examples/v4/gh2/` as references. The user's original edited Compact reference is retained locally under `.local-work/retired-gh2-layouts/02_Transport_Networks_Layout_Review/`. Keep an untouched baseline before applying these rules elsewhere.

## Connections and spacing

- Check the wires entering the solver and each preview component, including wires from other processing components. Align actual outlet and inlet heights wherever the branches fit, keep controls with their component, and verify the endpoint heights again after reopening.
- Keep the solver in the upper right, just before Preview. In examples 10–13 the upper voxel branch sets the solver inlet height. Adjust the solver and its controls locally and keep the lower branches in their original rows.

- Use compact, balanced spacing. Align related components in columns and snap the main flow to actual port rows. Avoid both cramped clusters and large gaps.
- **A single slider or other single-purpose control must have a truly horizontal wire when feasible.** Read `Attributes.Outlet` and the receiving parameter's `Attributes.Inlet` after layout and again after reopening. Do not infer the outlet from the control bounding-box centre.
- In this GH2 build a 22-unit-high number slider's outlet is 10 units below its top, not 11. The earlier centre-based approximation left a one-unit error. Use actual port coordinates instead of a hard-coded offset.
- A one-pixel error is not an accepted horizontal alignment. For feasible slider-to-input alignment, target equal Y coordinates (floating-point epsilon only, such as 0.01 canvas units). The previous 1.1-unit tolerance is insufficient. If host rounding makes an exact alignment impossible, document the specific exception rather than calling it exact.
- Preserve slider dimensions, cluster right-edge alignment, consistent row spacing, GH1 branch order, control values/ranges and shared inputs. Prioritize individual controls that can align exactly; dense multi-input stacks may require short angled wires to avoid overlapping controls.

## Value lists

- **Display value lists in multiple-items style**, showing the available entries rather than a single-item cycling control. In the current archive schema the user's edit changes `Mode` from 0 to 1.
- Size each list to show every item and the longest label in full, including selection markers and padding. Value lists do not have to share the sliders' uniform width. Resize surrounding groups and reposition consuming previews when necessary.
- Preserve entry order, expressions/values and selected items. Changing the presentation must not check extra entries or change the values being sent downstream.

## Solver controls — mandatory for every delivered definition

- **Every solver must have an explicit Boolean Run toggle connected to its Run input.** Reset is a separate control. An unconnected Run port or an implicit migrated timer mode does not satisfy this rule.
- Name the toggle **Run**, based on its connected input; duplicating a Reset toggle must not leave the copied control named Reset. Keep Run immediately after Reset in the control order and beside its actual input.
- User explicitly authorized this interface addition for all example definitions on 2 December 2026. If a source lacks Run, adding the toggle and its one wire is an intentional, documented exception to layout-only identity preservation. Keep all other values and wiring unchanged. New Run toggles normally start off unless the user's saved reference or example calls for another state; record the chosen state.
- Inventory every solver in an example, not only the first one. Verify each Run source and label after reopening.

## Preview flags and opening canvas — mandatory from 3 December 2026

- Enable preview only on the intended preview-producing canvas objects. Explicitly turn it off on every other canvas object with a preview flag, including components that cannot themselves draw geometry, controls, standalone helper parameters and groups. Preserve the individual input/output port flags; their effective preview follows their owning component. Enable the connected dedicated voxel, particle and trail previews intended by the example. Do not copy stale hidden flags onto these output components. Particle Trail Settings must always have preview off. Verify real geometry after bounded simulation steps; checking flags or the canvas alone is insufficient.
- Save the canvas at the extents of the complete definition, with a small margin. Reopen the saved file and verify the whole definition is visible in the actual canvas viewport; an exported overview or coordinate-only check is insufficient.
- Apply these rules to every future review. The user explicitly requested updated copies of all approved definitions01–06; preserve prior review files and GH1 originals. Definitions07–18 remain behind their existing review gates.

## Colours, preservation and review gates

- Follow the corresponding GH1 category colours through native GH2 families. Use **Yellow** for slime particles and related settings (the user rejected greener Lime), Violet for voxel operations/settings, Green for ant groups, Teal/mint for preview, and neutral helpers as authored.
- Preserve useful groups and annotations. Remove only verified empty or orphaned conversion groups, retaining any useful instruction elsewhere. Put all dedicated preview components in the same **Preview** group, including hidden and disconnected ones. Include their exclusive controls. Verify membership and each component's intended visibility after reopening.
- Save separate review copies. Preserve GH1 originals, earlier reviews, user saves and packaged starter. Compare identities, parameter order, ordered sources, values/ranges, control states, assets and declared exceptions after reopening. Inspect actual rendered overview and reading views; coordinate checks alone are not a visual pass.
- Do not overwrite the user's reference while analysing it. Continue to stop at the current review gate until the user authorizes the next definition. Adding a rule for all definitions is not a request to batch-edit paused examples.

## Concrete corrections learned from the user's saved 02

- Iterations slider: Y 779 → 780, aligning outlet Y 790 with Solver Iterations inlet Y 790.
- Trail Settings component: Y 1360 → 1359, aligning its inlet with the existing Trail Size slider outlet Y 1359.
- Voxel Value Type list: single-item → multiple-items display, full bounds about 266 × 162.
- Voxel Preview Type list: single-item → multiple-items display, full bounds about 343 × 262. The preview group and its components were rearranged to fit.
- Added one false Boolean toggle wired to Solver Run. The saved copied toggle is still named Reset; leave the user's file unchanged, but correctly name future Run controls and record this observed mismatch.

Analysis evidence: `.codex-temp-gh2-reference/user-layout-corrections-20261202/`. The source has 69 primary objects versus the assistant's 68; there are no removals. Existing value-list selections and all slider values/ranges are unchanged. The solver's new `Reset / Iteration: 0` caption records the user's session, not a layout change or a new simulation run by the agent.

