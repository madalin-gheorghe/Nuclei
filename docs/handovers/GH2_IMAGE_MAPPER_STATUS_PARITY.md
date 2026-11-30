# GH2 Image Mapper Status and Severity Parity

Updated 2026-11-29 17:04 Europe/Bucharest

- Task: GH2-17 bounded follow-up; match Image Mapper status and runtime-message behavior to current V4.
- Source of truth: Nuclei-v4/Nuclei4/Voxel_ImageMapper.cs.
- Confirmed mismatch: GH1 labels successful mapping GPU Image Mapper or the stretched-aspect message; CPU fallback reports warning and Software Image Mapper/stretched status. Invalid value type, nonfinite target endpoints and mapping exceptions are Error-level in GH1. GH2 omitted the success/fallback labels and warning, and used warning-level validation in these error cases.
- Scope: GH2 adapter only, Nuclei-v4/Nuclei4.GH2/Gh2VoxelImageMapper.cs. No GH1 edits, image algorithm changes, archive schema changes, GitHub operations or installation/publication.
- Current state: GH2 matches V4 status labels and runtime-message levels for success, fallback and validation; unresolved field returns silently, and missing image uses V4 wording. Only the GH2 adapter was edited for this task.
- Acceptance: source review, Release+Yak build, shared GPU fixture, constructor coverage and Yak integrity pass. Installed GH2 Process fixtures cover missing image, invalid Type, normal GPU mapping, stretched mapping, 3D field rejection, empty active field, +Infinity target start, and Double.MaxValue target end. All solutions complete without faults; exact V4 labels/messages and warning/error levels pass. The fallback status branches are synthetically exercised by setting the reflected D3D mapper fallback flag after a successful GPU map; this proves GH2 labels/warnings only, not actual hardware-failure selection/WARP device behavior. Rhino UI remains open.
- Build: .codex-temp-gh2-reference/gh2-image-mapper-status-build.log (6 dependency compatibility warnings, 0 errors).
- Checks: gh2-image-mapper-d3d-check.log; gh2-image-mapper-status-constructors.log; gh2-image-mapper-status-yak-integrity.log (24 entries, no host assemblies, exact fresh GH1 reference).
- Slime Intro archive smoke: gh2-voxel-preview-enum-slime-archive.log (10 GH2 components, 10 wires, Count=1000).
- Preserve unrelated working-tree changes. No GitHub pull/push, commit, install or publication.

## Review refinement (2026-11-29 10:59 Europe/Bucharest)

- Current GH2 early validation branches set warning/error messages but leave Label empty, whereas V4's Report sets component Message before adding the runtime message. Set the GH2 Label to the exact V4 message on each corresponding reported early exit.
- V4 silently returns if VoxelFieldAccess.TryGet fails; GH2 currently emits a warning for a null VoxelField. Match the V4 silent return.
- On missing image with no stored decode error, V4 defaults to Double-click to choose an image; GH2 currently says Choose an image from the component context menu. Match the V4 text. A stored image decode error remains reported as its own text.
- Implement these narrow refinements in Gh2VoxelImageMapper.cs only. Then rerun the focused label/severity/error probe and build/package checks.

## Verification update (2026-11-29 11:06 Europe/Bucharest)

- Acceptance is partially met: code and package checks pass; dedicated component-level status assertions and Rhino UI checks are still open. See exact logs listed above.


- Latest combined build after Ant fix: .codex-temp-gh2-reference/gh2-image-mapper-ant-null-final-build.log (6 dependency compatibility warnings, 0 errors); current Yak integrity: gh2-image-mapper-ant-null-final-yak-integrity.log.


## Extended Process validation matrix (2026-11-29 17:04 Europe/Bucharest)

- Added `.codex-temp-gh2-reference/test_gh2_image_mapper_validation_matrix.ps1`, which reruns the existing four Process cases then covers true 3D (2×2×2), empty active domain (2×2×1), `+Infinity` Target Start, and finite but out-of-float-range `Double.MaxValue` Target End.
- Installed GH2 9.1 completes all cases without component faults and matches current V4 labels and severity: 3D and both endpoint cases are Error-level; empty field is Warning-level. Error/warning text matches the current V4 Report text exactly. Full log `.codex-temp-gh2-reference/gh2-image-mapper-validation-matrix.log` ends with all eight case markers passing, along with the original four missing-image/type/normal/stretched cases.
- No production source change was needed. The synthetic fallback status branches now pass, but hardware-failure selection and WARP execution are not induced; Rhino preview rendering remains unverified because the current CUA surface is mismatched.

## Synthetic fallback status branch (2026-11-29 17:12 Europe/Bucharest)

- Extended the same installed-GH2 Process matrix to set the D3D mapper's reflected `SoftwareFallback` property after each normal GPU mapping. Re-solving the two components exercises the GH2 fallback status branch without recomputing the map: normal status becomes `Software Image Mapper`, stretched status becomes the two-line `Software mapping` label, and both add exactly the V4 hardware-unavailable warning with no errors or faults. Log `.codex-temp-gh2-reference/gh2-image-mapper-validation-matrix.log` ends `SOFTWARE_FALLBACK_STATUS_PASS=1` and `SOFTWARE_STRETCHED_FALLBACK_STATUS_PASS=1`.
- Scope: this validates GH2 Process messaging only. It does not force `D3D11CreateDevice(Hardware)` failure or exercise WARP device selection.
