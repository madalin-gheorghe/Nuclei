# GH2 Preview Lifecycle Handover

Updated 2026-11-27 20:24 Europe/Bucharest

- Task ID: GH2-28; status: investigating.
- Objective: source-review and close clear preview lifecycle and wiring gaps while reusing V4 D3D voxel, particle, and trail renderers.
- Authorization: user requested parallel agents for the active local V4-to-GH2 port. User previously asked to stop computer control; do not use Rhino UI. No GitHub operations, commit, install, or publication.
- Contracts/source: root and `Nuclei-v4/AGENTS.md`, `CODING_GUIDE.md`, `REVIEW_GUIDE.md`, `docs/V4_ARCHITECTURE.md`, `docs/V4_PRESERVATION_CONTRACT.md`, `docs/V4_VOXEL_PREVIEW_GOLDEN_MASTER.md`, current GH1 `Preview_Voxel.cs`, `Preview_Particle.cs`, trail preview and display conduits.
- Ownership: delegated agent owns `Nuclei-v4/Nuclei4.GH2/Gh2VoxelPreviewComponent.cs`, `Gh2ParticlePreviewComponent.cs`, `TrailWorkflowComponents.cs`, `Gh2GpuVoxelPreviewProviders.cs`, and `Gh2GpuParticlePreviewProviders.cs` only. Coordinator owns this handover and `docs/ACTIVE_WORK.md`.
- Acceptance: identify source-supported gaps and fix clear ones in owned files; build GH2 Release; document that matched Rhino captures and the 5% performance gate remain unverified. Do not change renderer constants/shaders or use UI.
- Starting state: branch `main`; preserve all existing modifications. Root separately owns migration files; lifecycle agent owns solver/output files.
- Immediate next action: restore/compile integrated changes, then check renderer cleanup/visibility ownership in the adapter; keep matched Rhino viewport and performance checks open.

## Coordinator follow-up (2026-11-26 18:31 Europe/Bucharest)

- Agent changes: particle preview clears on null/hidden, refuses hidden draws, unregisters its renderer with cached frame, and clears on document transition; voxel/trail previews clear stale frames across document changes and delayed-expire when shown.
- Agent build stopped before compilation with `NU1301` during restore. Integrated root attempt log: `.codex-temp-gh2-reference/gh2-parallel-audits-integrated-build.log`; current project assets contain the failed restore error. Need offline restore and serial compile before claiming verification.
- Rhino viewport parity, 3D slime voxel display, trails on/off, renderer disposal, and synchronized 5% frame timing remain unverified; no Rhino UI was used.

## Compile recovery (2026-11-26 18:38 Europe/Bucharest)

- Root compiled the current adapter against existing local project-reference binaries via temporary offline assets; 0 warnings/errors. No referenced projects were rebuilt; renderer runtime and performance checks remain open.
- Coordinator follow-up (2026-11-27 11:02 Europe/Bucharest): source review found `ParticleTrailPreview.Process` could retain a D3D texture-view cache after a valid GPU frame switched to CPU fallback. GH2-41 adds `ParticleTrailD3DRenderer.Unregister(InstanceId)` at that transition. Current Release+Yak build and installed GH2 9.1 headless load/archive restore pass; live resource release, trail on/off capture, display ordering, and synchronized 5% frame-time comparison remain Rhino gates. See `docs/handovers/GH2_TRAIL_PREVIEW_RESOURCE_CLEANUP.md`.

## Current source-only review (2026-11-27 20:24 Europe/Bucharest)

- Scope: rechecked current GH2 particle, voxel and trail preview lifecycle against V4 `Preview_Particle`, `Preview_Voxel`, and the particle/trail display conduits. No source edits or build were made; the coordinator requested non-build audit only.
- Findings: particle and voxel components clear cached frames and unregister renderer state when hidden or detached (`Gh2ParticlePreviewComponent.ClearFrame`, `Gh2VoxelPreviewComponent.ClearFrame`). Trail preview follows the same pattern. All three schedule a delayed solution when shown again. Voxel GPU-to-CPU transition unregisters the D3D view; trail GPU-to-CPU transition has the GH2-41 fix. V4 particle conduit additionally filters draw calls to the active enabled GH1 document; GH2 relies on host `DisplayFaces` dispatch, which cannot be confirmed without Rhino runtime switching between documents.
- No additional source-supported defect was established. Removing or replacing components while GPU display resources are cached, document switching, visibility transitions, overlay ordering, and renderer disposal still need a host check.
- Immediate next action: in a short Rhino 9.1 session, load a disposable graph with the current plugin; record a 3D Slime frame, test preview hide/show and document switch, then remove a preview with a valid GPU frame and verify renderer cleanup. Compare 3D voxel preview with trails enabled/disabled at identical frame/camera/mode and measure synchronized median frame times against the 5% V4 gate.
- Verification: source comparison only. No build, test, package operation, Git operation, or definition edit was performed. Preserve all unrelated workspace changes.
