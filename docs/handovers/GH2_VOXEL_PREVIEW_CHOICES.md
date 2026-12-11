# GH2 Voxel Preview Type Choices

Updated 2026-11-29 10:53 Europe/Bucharest

- Task: GH2-56 follow-up; restore V4's usable Type selector in the GH2 Voxel Preview.
- V4 behavior: `Preview_Voxel` installs `VoxelTypeChoices.Create()` as a connected dropdown value list during `SolutionStart` when the Type input is unwired. It includes V4 field IDs 0–11 plus Ant Food ID 13, with the matching display labels. Existing saved/user-selected values are preserved by `VoxelTypeChoices.SelectStoredValue`.
- Before this fix, `Gh2VoxelPreviewComponent.AddInputs` exposed a plain integer with default 0. GH2 `AddEnum<T>` sorted presets numerically, which put Ant Food (13) last instead of matching V4 order. The component now adds integer presets explicitly in V4 order while preserving the exact numeric IDs.
- Implementation scope: GH2 adapter only; preserve numeric IDs and default 0. Do not alter V4 behavior or migration of existing GH1 definitions.

## Hostless verification

- The 13 presets match V4 labels, display order, numeric IDs (0–11 and 13), and default 0. Probe: `.codex-temp-gh2-reference/verify_gh2_voxel_preview_enum.ps1`; log: `.codex-temp-gh2-reference/gh2-voxel-preview-enum-presets.log`.
- Serial Release+Yak build passes with 0 warnings/0 errors: `.codex-temp-gh2-reference/gh2-voxel-preview-enum-build.log`.
- All 41 component constructors pass: `gh2-voxel-preview-enum-constructors.log`.
- Slime Intro restores 10 GH2 components, 10 wires, Particle Count 1000: `gh2-voxel-preview-enum-slime-archive.log`.
- Yak integrity passes: 24 entries, no Rhino/GH host assemblies, embedded GH1 matches the fresh reference: `gh2-voxel-preview-enum-yak-integrity.log`.

## Remaining acceptance

Rhino canvas preset rendering/order, voxel/particle/trail viewport parity, and synchronized frame-time regression remain open. This source change does not claim viewport acceptance. Preserve unrelated workspace edits; no GitHub operation, commit, publication, or GH1 modification.
