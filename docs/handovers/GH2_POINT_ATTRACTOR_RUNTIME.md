# GH2 Point Attractor Runtime Handover

Updated 2026-11-27 11:52 Europe/Bucharest

- Task ID: GH2-13; status: verifying.
- Objective: execute the actual GH2 Point Attractor component against a sparse field in installed GH2 9.1 and assert selection, center, distance and active-ordinal output.
- Authorization: local Nuclei V4 to GH2 port; no Rhino window/UI, package installation, GitHub operations or publication.
- Source contract: current reviewed V4 `VoxelAttractorRange`, `VoxelAttractorBand`, `VoxelAttractorOutputs` and GH1 point-attractor semantics; GH2 `Gh2VoxelAttractorPoint`.
- Harness/log: `.codex-temp-gh2-reference/test_gh2_voxel_extractors_process.ps1` and `.codex-temp-gh2-reference/gh2-voxel-extractors-process.log`.
- Fixture: sparse 3x2x1 field, voxel size 2, active flat indices 0,2,5; point attractor at `(1,1,1)`; default normalized distance range.
- Result: GH2 solution and Point Attractor component complete with no fault. Selected flats are `0,2`; selected positions count is 2; distances are `0,2`; output active ordinals are `0,1`; one output branch. Marker `VOXEL_POINT_ATTRACTOR_PROCESS_HOSTLESS=PASS`.
- Limitation: this is an actual GH2 Process check in the installed solution API outside interactive Rhino. Curves/meshes, GH1-converted path behavior, visual canvas labels and live preview remain unverified.
- Next action: continue hostless checks for other data-only nodes; schedule geometry-heavy attractor and archive migration comparisons for the short Rhino-host session.

## V4 voxel-count remark parity (2026-11-29 18:39 Europe/Bucharest)

- The Point, Curve and Mesh GH2 attractor Process implementations now add V4's `Voxels: N` Remark after output creation, and report zero for missing/invalid/empty inputs. This uses the same remark text and description as the GH1 `VoxelAttractorOutputs` path.
- Verified the installed GH2 Point Attractor with the existing sparse 3x2x1 fixture: selected flats `0,2`, two positions, completed without fault, exact remark `Voxels: 2`. Log `.codex-temp-gh2-reference/gh2-attractor-status-parity.log`; harness `.codex-temp-gh2-reference/verify_point_attractor_status_message.ps1`.
- Release+Yak build passed with 9 existing dependency compatibility warnings and no errors. 41/41 constructors and Yak integrity pass. Build/package hashes and logs are recorded in `docs/ACTIVE_WORK.md`.
- Curve/Mesh Process fixtures and interactive Rhino canvas/preview remain unverified.

## Attractor failure severity parity (2026-11-29 18:43 Europe/Bucharest)

- GH2 Point/Curve/Mesh attractor invalid ranges now use `AddError`, matching V4 `VoxelAttractorRange.TryNormalize` error severity. Function Attractor invalid custom formula/surface, non-finite scale/iso, invalid ranges, excessive effective range, and GPU exceptions also use `AddError`, matching `Voxel_PeriodicSurface`.
- Hostless installed-GH2 probes: Point Attractor negative range and Function Attractor infinite scale each complete with exactly one Error and zero Warnings, no component fault. Default and explicit Function Attractor selections still match V4 at 168 and 143 selected voxels. Logs: `.codex-temp-gh2-reference/gh2-attractor-function-error-severity.log`, `.codex-temp-gh2-reference/gh2-function-attractor-valid-regression.log`.
- Release+Yak build passes (9 dependency compatibility warnings, no errors); 41 constructors and Yak integrity pass. Artifact hashes are in `docs/ACTIVE_WORK.md`.
- Function Attractor forced GPU-failure severity, live Rhino UI, and Curve/Mesh runtime remain unverified.

### Function Attractor error severity matrix (2026-11-29)

The installed GH2 process probe now verifies invalid surface, infinite iso, negative minimum range, and finite maximum range beyond float precision in addition to invalid scale. Each completes without component fault and produces one Error, zero Warnings, with exact V4 text. The probe is `.codex-temp-gh2-reference/test_gh2_attractor_error_severity.ps1`; results are in `.codex-temp-gh2-reference/gh2-attractor-function-error-severity.log`. GPU failure is still not forced, and invalid custom-formula compilation remains untested.
