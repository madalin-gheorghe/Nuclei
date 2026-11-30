# GH2 Planar Voxel Preview Scale Handover

Updated 2026-11-27 18:07 Europe/Bucharest

- Task ID: GH2-55; status: complete.
- Objective: make the GH2 dynamic planar voxel preview request the same safe
  density-texture scale as the current GH1 `Preview_Voxel` implementation.
- Authorization: user requested completion of the full local GH2 port, with V4
  behavior as the source of truth. Keep Rhino UI sessions short; no UI is needed
  for this source-scoped task. No GitHub operations, commits, installs or
  publication. Preserve all unrelated worktree changes.
- Contract: root and `Nuclei-v4/AGENTS.md`, `CODING_GUIDE.md`,
  `REVIEW_GUIDE.md`, `docs/V4_ARCHITECTURE.md`,
  `docs/V4_PRESERVATION_CONTRACT.md`,
  `docs/V4_VOXEL_PREVIEW_GOLDEN_MASTER.md`; actual reviewed V4 source takes
  precedence where the older appearance note differs.
- Evidence: current GH1 `Preview_Voxel.GpuDensityPreviewScale` calls
  `safeGpuDensityPreviewScale`, which uses a 10x planar texture scale only when
  the scaled dimensions fit 16384 per axis and 33,554,432 pixels; 3D and invalid
  dimensions use scale 1. GH2 `Gh2VoxelPreviewComponent.Process` currently
  always asks its GPU provider for scale 1. Sources:
  `Nuclei-v4/Nuclei4/Preview_Voxel.cs` and
  `Nuclei-v4/Nuclei4.GH2/Gh2VoxelPreviewComponent.cs`.
- Scope/ownership: coordinator owns only the GH2 component method/callsite,
  this handover and the GH2-55 row in `docs/ACTIVE_WORK.md`. Do not edit GH1,
  shared backend, renderer/shader constants, GH2 archive examples or unrelated
  worktree files.
- Acceptance: use the same planar-axis mapping, 10x factor and exact size caps
  as current GH1; retain scale 1 for 3D/invalid/oversized grids. Focused checks
  cover XY, XZ, YZ, 3D, dimension edges/caps. Build GH2 Release against offline
  assets, verify the existing RHP/Yak integrity as applicable, append results.
- Independent preview audit also identified a separate planar CPU fallback
  mismatch: current GH1 draws a background plane and `PlanarVoxelTexture`, while
  GH2 currently draws a capped point cloud. GH1's optional High Resolution
  menu setting is also not yet represented in GH2. These are recorded as
  adjacent GH2-04 follow-up gaps, outside this scale-only patch.
- Starting revision: `main` at `origin/main` per current active handover; the
  worktree already has numerous unrelated GH1/shared/display/adapter changes.
- Implementation: `Gh2VoxelPreviewComponent.Process` now passes a computed
  `GetDensityPreviewScale` value to the provider. The helper mirrors GH1 planar
  axis mapping, 10x multiplier, 16384-per-axis cap and 33,554,432-pixel cap.
- Exact checks: build the adapter/package with
  `dotnet build Nuclei-v4/Nuclei4.GH2/Nuclei4.GH2.csproj -c Release -m:1 --no-restore -p:ProjectAssetsFile=C:\Nuclei\.codex-temp-gh2-reference\obj\project.assets.json -p:BuildProjectReferences=false -p:BuildYakPackage=true`
  (log `.codex-temp-gh2-reference/gh2-planar-preview-scale-yak-build.log`),
  then build/run the compiled focused scale fixture under
  `.codex-temp-gh2-reference/LegacyVoxelProbe` (logs
  `.codex-temp-gh2-reference/gh2-planar-preview-scale-probe-build.log` and
  `.codex-temp-gh2-reference/gh2-planar-preview-scale-probe.log`).
- Results: adapter Release+Yak build succeeded with 0 warnings/errors.
  Compiled reflected tests passed XY/XZ/YZ scale 10, 3D/degenerate scale 1,
  16384 edge cap and 33,554,432 pixel cap. Yak integrity: 24 entries, exact
  embedded RHP, fresh GH1 reference hash
  `517FBF0095274A7B60AD2819A0240318EFAC68200890BC8EF94D960F04F6A47F`, and no
  RhinoCommon/Grasshopper/Grasshopper2/Eto host DLLs. RHP/Yak SHA-256:
  `6635FAD6541E551268382006D48AD9F488CA582655D1C20B6402543B2018DF33` /
  `680FA9AFB6F844A03E7A0AB313F0D5A6AA487D73462D024222D22850AFFE9DE9`.
- Next action: source-review and port the current V4 planar CPU texture/background
  fallback, tracked separately under GH2-56. GH2-04 same-frame viewport and
  performance checks remain an interactive Rhino gate.
- Rollback: revert only the GH2 helper/callsite added for this task; do not
  reset or revert any pre-existing edits.
