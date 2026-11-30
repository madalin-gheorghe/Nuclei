# GH2 Voxel Value Components Runtime Handover

Updated 2026-11-27 11:50 Europe/Bucharest

- Task ID: GH2-08; status: component Process verified through installed GH2 9.1 headless solution.
- Objective: verify GH2 Define Voxel Values and Extract Voxel Values execute and preserve V4 full-grid and active-voxel ordering.
- Authorization: local Nuclei V4 to GH2 port. No Rhino UI, install, GitHub operation, commit, or publication.
- Components: `Nuclei4.GH2.Gh2DefineVoxelValues` and `Gh2ExtractVoxelValues`; current GH1 reference and shared `VoxelGridData`/`VoxelField` source.
- Harness: `.codex-temp-gh2-reference/test_gh2_voxel_value_components.ps1`; log `.codex-temp-gh2-reference/gh2-voxel-value-components-headless.log`.
- Full-grid fixture: 3×2×1 grid, scalar type 13, values 10,20,30,40,50,60. Both GH2 components report `Completed` with no faults; Define Values stores those exact active values and Extract Values returns the same six values on `{0;0}`.
- Sparse fixture: active flat indices 0,2,5 in a 3×2×1 grid, scalar type 13, values 5,7,9. Both components complete; authored and extracted values stay in active-index order as 5,7,9 on `{0;0}`.
- Result: `VOXEL_VALUE_COMPONENTS_HOSTLESS=PASS` and `VOXEL_VALUE_COMPONENTS_SPARSE_HOSTLESS=PASS`. Existing reflection parity check `.codex-temp-gh2-reference/gh2-voxel-values-parity-check.log` compares image-row remapping against GH1 and verifies active dynamic extraction.
- Scope limit: installed GH2 9.1 `SolutionServer` executed the actual components headlessly, but no canvas or Rhino UI behavior was checked. No package rebuild was needed because product source did not change.
