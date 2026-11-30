# GH2-04 Particle Preview Disconnect Lifecycle Handover

Updated 2026-11-28 17:16 Europe/Bucharest

## Objective and authorization

Fix stale particle preview state if the required Particle Group connection is removed, while preserving the current reviewed V4 behavior and GH1 compatibility. This is a local GH2-only task; no GitHub operations, commits, publication, or Rhino document edits are authorized by this handover.

## Current task

- ID: GH2-04, bounded subtask: required Particle Group disconnect lifecycle.
- Status: verifying.
- Expected behavior: removing the final connection from Particle Preview's required input must promptly clear its cached display frame and unregister its D3D preview. Adding/removing one of multiple sources must not clear a still-valid preview. Keep `Particle Group` as `Requirement.MustExist`, matching GH1.
- Owner file: `Nuclei-v4/Nuclei4.GH2/Gh2ParticlePreviewComponent.cs`. Add a focused probe under ignored `.codex-temp-gh2-reference/` only if needed. Update `docs/ACTIVE_WORK.md` and this handover with results.
- Exclusions: changing GH1, relaxing requiredness, renderer/shader appearance changes, whole-archive conversion, or claiming viewport pixel/performance parity.

## Evidence and immediate next action

The GH2 Particle Preview sets input 0 to `Requirement.MustExist`, and `Process` calls `ClearFrame()` if it receives a null group. However, a missing required input may prevent `Process` from running. Current GH1 `Preview_Particle.SolveInstance` calls `DA.GetData` and clears/registers state on each solution. A focused typed GH2 9.1 harness confirms input 0's `Inputs.ParameterRemoved` callback occurs after the source count updates: 2 → 1 on the first removal, then 1 → 0 on the final removal. Evidence: `.codex-temp-gh2-reference/particle-preview-disconnect-events.log`.

Implementation: both constructors subscribe to the first input's `Inputs.ParameterRemoved`. When its remaining source count reaches zero, `ClearFrame()` clears the cached display frame and unregisters the D3D preview. A component-level test seeds a synthetic frame, removes one of two sources and confirms it remains, then removes the final source and confirms it clears. The event is emitted after the connection collection is mutated.

## Acceptance and verification

1. **Pass:** typed GH2 connection test proves events and source count on add, removing one of multiple sources, and removing the last source. Log: `.codex-temp-gh2-reference/particle-preview-disconnect-events.log`.
2. **Pass:** component-level test seeds a synthetic frame, confirms one-source removal retains it, then confirms final disconnection clears `displayFrame`. Renderer unregister is covered by the shared `ClearFrame()` path in source.
3. **Pass:** serial Release+Yak build, all 41 component constructors, Slime Intro archive restore (10 components/10 wires/Count=1000), and Yak integrity (24 entries, no host assemblies, matching RHP and fresh GH1 SHA). Logs: `.codex-temp-gh2-reference/particle-preview-disconnect-build.log`, `particle-preview-disconnect-constructors.log`, `particle-preview-disconnect-slime-archive.log`, and `particle-preview-disconnect-yak-integrity.log`.
4. **Open:** no viewport pixel or frame-time parity is claimed by a headless event test. Same-frame Rhino preview and removal behavior remain part of GH2-04 acceptance. Read-only Rhino window inventory found GH1 Slime Intro and an empty GH2 child editor, but `performSecondaryAction("Raise")` failed with `failed to activate captured window`; no Rhino command or definition was changed.

## Current build identity

- RHP SHA-256: `C3FAA44CF277163F73E12820ED16B39E10523DD53B549C313D0BDDC3FFC27F18`.
- Yak SHA-256: `924ABBB11682B81F80C02CFEA994DCA9252F3BFB0DBE791990B7EAC82E501908`.
- No Rhino command or definition was changed. The attempted GH2 window activation was read-only and failed.

## Existing state to preserve

- `Gh2ParticlePreviewComponent` currently requires Particle Group; Point Size is optional with persistent default 2.
- Baseline task results and historic package hashes are in `docs/handovers/GH2_PARTICLE_PREVIEW_INPUT_REQUIREMENT.md`; rebuild before relying on any older hash.
- Preserve all existing unrelated working-tree changes. No rollback except this bounded task's own edits.
- Starting point: `main` at `origin/main` was previously recorded in `docs/ACTIVE_WORK.md`; the initial provenance of current modifications was not captured. Existing working-tree state contains many unrelated GH1/V4/GH2 changes; preserve all of them.
- No separate backup was needed; rollback is limited to removing the two constructor subscriptions and the `OnParticleSourceRemoved` method introduced for this task.
- Contract references: `docs/V4_PRESERVATION_CONTRACT.md`, `docs/V4_VOXEL_PREVIEW_GOLDEN_MASTER.md`, `Nuclei-v4/AGENTS.md`, `Nuclei-v4/CODING_GUIDE.md`, and `Nuclei-v4/REVIEW_GUIDE.md`.

## Remaining sequence

After this bounded check, retry a short GH2 Rhino session only when its child editor is targetable; check preview refresh after disconnect and same-frame V4 comparison. Then continue GH2-04 lifecycle/parity and resume the current open archive conversion task GH2-31 from `docs/handovers/GH2_ARCHIVE_WIRES.md`. Keep the overall goal active; this handover does not redefine or narrow completion.

## Exact commands and results

- Event/lifecycle probe: `dotnet run --project .codex-temp-gh2-reference/particle-disconnect-event/particle-disconnect-event.csproj -c Release` — pass.
- Build/package: `dotnet build Nuclei-v4/Nuclei4.GH2/Nuclei4.GH2.csproj -c Release -m:1 --no-restore -p:ProjectAssetsFile=C:\Nuclei\.codex-temp-gh2-reference\obj\project.assets.json -p:BuildProjectReferences=false -p:BuildYakPackage=true` — pass, 0 warnings/0 errors.
- Required-input contract: `pwsh -NoProfile -ExecutionPolicy Bypass -File .codex-temp-gh2-reference/verify_gh2_particle_preview_requirement.ps1` — pass; Particle Group MustExist, Point Size MayBeMissing/default 2.
- Constructor, archive and Yak checks: `verify_gh2_component_constructors.ps1` (41/41), `verify_gh2_slime_intro_current.ps1` (10 GH2 components/10 wires/Count=1000), and `verify_gh2_yak_integrity.ps1` (24 entries/no host assemblies/matching RHP and exact fresh GH1 SHA) — pass. Logs are in `.codex-temp-gh2-reference/particle-preview-disconnect-*.log`.
- Whitespace check: `git diff --check -- Nuclei-v4/Nuclei4.GH2/Gh2ParticlePreviewComponent.cs docs/ACTIVE_WORK.md docs/handovers/GH2_PARTICLE_PREVIEW_DISCONNECT.md` — pass.
