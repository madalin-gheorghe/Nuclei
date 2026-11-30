# GH2 Voxel Values Blend Runtime Handover

Updated 2026-11-27 12:30 Europe/Bucharest

- Task ID: GH2-43; status: GH2 component Process and V4 helper parity verified headlessly.
- Objective: run Voxel Values Blend through the installed GH2 9.1 solution and compare its output with the current freshly built GH1 implementation.
- Authorization: local Nuclei V4 to GH2 verification. No Rhino UI, install, GitHub operation, commit, or publication.
- Harness: `.codex-temp-gh2-reference/test_gh2_voxel_blend_component.ps1`; log `.codex-temp-gh2-reference/gh2-voxel-blend-component-headless.log`.
- Fixture: 3×2×1 field, scalar type 0, input values `0,0,1,0,0,0`; blend strength `0.8`, range 1, requested iterations 1, wrapping false. V4 normalizes strength to `0.4` and odd iterations to 2. The GH2 solution and component completed with no fault. The connected input was separately read by GH2 Extract Voxel Values and confirmed as `0,0,1,0,0,0`.
- Result: GH2 Process output was `0.1039999947,0.0255999975,0.4289999902,0.1055999920,0.1039999947,0.0255999975`. Invoking the private `PrecomputeWeights`/`RunAxisPass` helpers from the GH1 comparison assembly with V4's x/y pass order produced the same six values within 1e-7. The GH2 private helpers independently produced the same result. `VOXEL_BLEND_COMPONENT_HOSTLESS=PASS`.
- Fixture correction: an initial 3×1×1 oracle skipped V4's pass on a collapsed axis and appeared mismatched. The actual GH1 planar pass schedule includes that pass; the final 3×2×1 fixture avoids this ambiguity and uses the exact V4 planar schedule.
- Scope limit: helper parity is data/runtime evidence, not Rhino canvas or preview verification. No product source changed and no rebuild/package refresh was necessary.
