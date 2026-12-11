# GH2 Voxel Selection Components Runtime Handover

Updated 2026-11-27 12:05 Europe/Bucharest

- Task ID: GH2-09; status: component Process verified through installed GH2 9.1 headless solution.
- Objective: verify Union, Intersection and Difference GH2 components execute on sparse `VoxelField` inputs and preserve active flat indices.
- Authorization: local Nuclei V4 to GH2 port. No Rhino UI, install, GitHub operation, commit, or publication.
- Harness: `.codex-temp-gh2-reference/test_gh2_voxel_selection_components.ps1`; log `.codex-temp-gh2-reference/gh2-voxel-selection-components-headless.log`.
- Input fixture: 3×2×1 fields with A active flat indices `{0,2}` and B active indices `{2,5}`. Inputs were connected as actual GH2 generic parameters; Merge Mode was set to Average (0).
- Actual component outputs: Union `0,2,5`; Intersection `2`; Difference `0`. Each component and its GH2 solution reported `Completed`, no fault, and expected active flat indices.
- Result: `VOXEL_SELECTION_COMPONENTS_HOSTLESS=PASS`. Existing `.codex-temp-gh2-reference/gh2-dynamic-merge-migration-check.log` also covers 18/18 hostless Union/Intersection port-count and Average/Minimum/Maximum mode mapping cases.
- Scope limit: no Rhino canvas interaction, GH1 archive conversion, or Rhino-native mesh/geometry was involved. This exercises actual GH2 component `Process`, not the interactive port editing UI or migrated-document wire preservation.
