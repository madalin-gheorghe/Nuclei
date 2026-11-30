# GH2 attractor mode migration handover

Updated 2026-11-28 16:44 Europe/Bucharest

## Objective and constraints

- Task GH2-05: preserve saved GH1 Point, Curve and Mesh Attractor distance modes when a GH1 archive is converted to GH2.
- Follow `AGENTS.md`, `Nuclei-v4/AGENTS.md`, `docs/V4_PRESERVATION_CONTRACT.md` and `docs/ACTIVE_WORK.md`; current reviewed V4 remains authoritative.
- Keep Rhino/UI sessions short; the user asked for a five-minute desktop window and the current host shows both the GH1 Slime Intro and GH2 empty document. No further UI changes were made after noticing those open documents. No Git operations, installation or publication.
- Preserve all unrelated worktree modifications. Task-owned source is limited to the GH2 migration table and a new custom migrator; this handover and ACTIVE_WORK are documentation changes.

## Status and evidence

- Status: verifying.
- `Nuclei-v4/Nuclei4/Voxel_Attractor_Point.cs:83-109` serializes `Minimum`, `Maximum`, and `Average`; public fields at lines 512-514 default to true/false/false. Curve and Mesh use the same GH1 menu/serialization pattern.
- `Nuclei-v4/Nuclei4.GH2/Gh2VoxelAttractorComponents.cs:30,186,367` adds GH2 Distance Mode at input 5: 0 minimum, 1 maximum, 2 average. Process uses 1 for maximum and 2 for average.
- `Nuclei-v4/Nuclei4.GH2/NucleiV4Gh1MigrationTable.cs` now registers the three custom attractor migrators with five legacy inputs and four outputs mapped in order; the extra GH2 Distance Mode is supplied from GH1's three serialized flags.
- The V4 menu handlers keep the three modes exclusive. `VoxelAttractorOutputs.Write` emits only the selected distance value, and emits none if all three saved flags are false. The custom integer mode must preserve the all-false archive state as well as the three normal modes.
- Starting revision reported by `docs/ACTIVE_WORK.md`: `main` at `origin/main`; existing worktree already has many unrelated port edits. Do not reset or revert.

## Acceptance and verification

1. Replace the three identity rules with custom migrations mapping legacy inputs 0-4 and outputs 0-3 and setting GH2 input 5 from the legacy flags.
2. Preserve Minimum, Maximum, Average and no-selection states; normal V4 menu interactions are mutually exclusive.
3. Cover those four states in a focused host-independent check if the SDK permits; otherwise record the exact Rhino-hosted conversion gate.
4. Build `Nuclei-v4/Nuclei4.GH2/Nuclei4.GH2.csproj` serially in Release with Yak and `SkipGrasshopperInstall=true`; record logs in ignored `.codex-temp-gh2-reference/`.
5. Run existing plugin constructor and Slime Intro archive checks; keep whole-document wire/value conversion pending until the short Rhino-hosted probe can run.
6. Update this file and `docs/ACTIVE_WORK.md` with outcomes, limitations and next bounded action.

## Rollback and next action

- Rollback only task-owned edits: remove the new attractor migrator and restore the three `AddIdentity` calls in the migration table. Do not touch other source or generated package files.
- Implemented `NucleiGh1VoxelAttractorMigrator` and replaced the three identity registrations. It maps the five original inputs and four outputs and supplies the sixth GH2 input from the legacy `min` / `max` / `average` fields. Follow-up implementation maps all-false to mode -1 and skips distance output generation in all three GH2 attractors, preserving V4's no-distance state.
- Before the next build, command: `dotnet build Nuclei-v4/Nuclei4.GH2/Nuclei4.GH2.csproj -c Release -m:1 --no-restore -p:SkipGrasshopperInstall=true -p:BuildYakPackage=true -p:SkipGetTargetFrameworkProperties=true`; log `.codex-temp-gh2-reference/gh2-attractor-mode-empty-mode-build.log`.
- Initial serial Release+Yak build command failed during NuGet restore with `NU1301` because `https://api.nuget.org/v3/index.json` could not be reached. Full log: `.codex-temp-gh2-reference/gh2-attractor-mode-migration-build.log`.
- A serial local-cache restore succeeded: `dotnet restore Nuclei-v4/Nuclei4.GH2/Nuclei4.GH2.csproj --source "$env:USERPROFILE\.nuget\packages" -p:NuGetAudit=false -m:1 -p:SkipGetTargetFrameworkProperties=true`. It reports existing NU1608 GH/ RhinoCommon version mismatch from the GH1 reference. Local restore log: `.codex-temp-gh2-reference/gh2-attractor-mode-migration-local-restore.log`.
- Serial Release+Yak build succeeded with 0 errors and six existing compatibility warnings; log `.codex-temp-gh2-reference/gh2-attractor-mode-migration-no-restore-build.log`.
- GH2 PluginServer load and all 41 component constructors pass with `pwsh -NoProfile -File .codex-temp-gh2-reference/verify_gh2_component_constructors.ps1`; log `.codex-temp-gh2-reference/gh2-attractor-mode-migration-constructors.log`.
- Slime Intro archive opens with 10 GH2 components, 10 wires and 1000 particles; log `.codex-temp-gh2-reference/gh2-attractor-mode-migration-slime-archive.log`.
- Built RHP SHA-256: `93F075545E8E9E5496900805B5C0D33749F35408935D959C117B2C736B65CE2A`; Yak SHA-256: `13A49480F1E06153A8EC09E7044B4D644FC5D386BAEAE46F02E94A538C3472E7`.
- This package was superseded by the subsequent GH2 vector required-input build. Current package hashes are recorded in `docs/ACTIVE_WORK.md` and `docs/handovers/GH2_VECTOR_INPUT_REQUIREMENTS.md`; the attractor source remains included in that rebuild.
- Follow-up no-selection fix: the GH2 attractors now omit distance values for `distanceMode == -1`. Build log `.codex-temp-gh2-reference/gh2-attractor-mode-empty-mode-build.log`; the focused reflection probe verifies Minimum=0, Maximum=1, Average=2, None=-1 in `.codex-temp-gh2-reference/gh2-attractor-mode-empty-mode-runtime.log`. Refreshed constructor and archive logs: `.codex-temp-gh2-reference/gh2-attractor-mode-empty-mode-constructors.log` and `.codex-temp-gh2-reference/gh2-attractor-mode-empty-mode-slime-archive.log`. Current RHP/Yak SHA-256 `E3DC6A59DB5789B8C9A69DF7839CAFBBCE3BF71DBF2E90A39F1BBCD456DA233F` / `718426471ECFC89826C272F71F67263ADE10C1E9A2D0E8177AE2F11202F65F03`.
- Follow-up wrapper-level probe limitation: a standalone PowerShell attempt to construct the fresh GH1 Point Attractor failed loading `Grasshopper, Version=8.0.23304.9001` after Rhino 9/Grasshopper 2 assemblies were loaded. It did not touch Rhino UI/documents. The pure mapper test passes but does not validate reading flags through the real GH1 wrapper; use Rhino 9 `DocumentIO.Convert1` for that check.
- Immediate next action: resume Rhino only after the user's computer window is clear. Use a short Rhino 9 host session to convert representative GH1 Point/Curve/Mesh Attractor archives with each distance mode and verify serialized flag transfer plus wires. The current Rhino 9 test host has the GH1 Slime Intro and GH2 empty document open; do not alter either.
- Known limitation: hostless mode check exercises only the pure four-value mapper, not reflection over a GH1 component, archive saved flags or the whole-document `DocumentIO.Convert1` wire reconstruction; do not claim those gates complete.
