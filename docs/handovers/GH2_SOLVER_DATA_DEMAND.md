# GH2 Solver Data and Readback Handover

Updated 2026-11-28 17:44 Europe/Bucharest

- Task ID: GH2-30; status: verifying.
- Objective: match V4 solver live group/voxel/settings updates and avoid CPU readback when only GPU previews consume the frame.
- Authorization: full local V4-to-GH2 port; no Rhino UI/computer control, GitHub operations, commit, install, or publication.
- Contracts: root and `Nuclei-v4/AGENTS.md`, `CODING_GUIDE.md`, `REVIEW_GUIDE.md`, `docs/V4_ARCHITECTURE.md`, `docs/V4_PRESERVATION_CONTRACT.md`; compare current `Solver_GPU.cs`, `Gh1GpuSolverOutputSink.cs`, `VoxelOutputDemand.cs`.
- Ownership: `Nuclei-v4/Nuclei4.GH2/SlimeWorkflowComponents.cs` and `Gh2GpuSolverOutputSink.cs`; update this file and `docs/ACTIVE_WORK.md` before edits. Coordinator owns integration build.
- Acceptance: source-supported live updates and demand semantics implemented in owned files; targeted hostless checks/build if possible. No claim of GPU runtime parity without Rhino.
- Starting state: `main`; preserve all unrelated working-tree changes. Root is separately working on migration files and owns no solver source while this task is active.
- Immediate next action: coordinator reruns the integrated GH2 Release compile after resolving connection GUIDs; inspect compile feedback. No build run by this task.
- Confirmed evidence: `Solver_GPU.cs` applies `CaptureRuntimeGroupSettings` + `UpdateGroupSettings`, refreshes live voxel behavior through `CaptureVoxelFields` + `UpdateVoxelBehaviorFields`, and traverses output recipients to exclude GPU preview-only consumers. GH2 has the same snapshot and engine methods plus built-in particle, trail and voxel preview components. The direct `.Outputs.Count` check currently syncs on any recipient.
- Known gaps: GH2 does not yet mirror live settings/voxel updates or distinguish GPU preview recipients. Rhino runtime parity remains unverified.
- Verification: PowerShell source contract assertions passed for capacity reset, async population polling, runtime group capture, voxel behavior update, demand traversal, preview exclusion and sink metadata methods. The coordinator's compile confirmed `Connections.Item(int)` is a `Guid`; GH2 SDK XML confirms `ObjectList.FindParameter(Guid)` resolves it. Traversal now resolves recipients through `Document.Objects.FindParameter` and enumerates component output parameters with `foreach`. Root owns the integrated Release build. No Rhino UI used.
- Exclusions: no simultaneous builds; no changes to V4 or preview renderer code; no UI automation.

## Integrated compile checkpoint (2026-11-26 18:54 Europe/Bucharest)

- Corrected output-demand traversal to resolve GH2 connection GUIDs through `Document.Objects.FindParameter` and enumerate `Parameters.Outputs` with `foreach`.
- Focused source contract and whitespace checks pass. Serial Release adapter compile passed with 0 warnings/errors (`.codex-temp-gh2-reference/gh2-final-lifecycle-integrated-build.log`).
- Local Windows Yak package rebuilt and inspected; SHA-256 recorded in `docs/ACTIVE_WORK.md`. No install or publication.
- Runtime live-input update, population polling, reset/cancel, two-definition independence, actual demanded readback behavior and GPU preview integration are still host verification gates.

## Current state reconciliation (2026-11-27 11:27 Europe/Bucharest)

This section supersedes the older “Known gaps” and “Immediate next action” statements above. They predate the coordinator's integration of the live-update and GPU-preview-demand paths.

## Integration rerun (2026-11-28 17:44 Europe/Bucharest)

- `pwsh -NoProfile -File .codex-temp-gh2-reference/test_volume_demand_integration.ps1` passes against the current installed GH2 adapter assembly: volume-only Update Off advances iteration 1 with particle/voxel sync both zero; particle and voxel GPU previews remain non-demanding; Particle Positions triggers only particle sync; Voxel Positions triggers voxel sync; separate definitions independently reach Run complete and Pause at iteration 1.
- Log: `.codex-temp-gh2-reference/gh2-volume-demand-integration-current.log`.
- Scope remains zero-particle lifecycle and output-demand routing. It does not verify nonempty GPU simulation, device readback parity or Rhino viewport output.

- Current task status: verifying host/device behavior. Contract: preserve current V4 live-input semantics, independent component sessions, demand-driven CPU readback and safe disposal; do not claim nonempty GPU parity without Rhino 9 runtime evidence.
- Current source files: `Nuclei-v4/Nuclei4.GH2/SlimeWorkflowComponents.cs` and `Gh2GpuSolverOutputSink.cs`. `Process` updates live group settings and voxel behavior, polls dynamic-population readback asynchronously, resolves GH2 connection GUIDs to traverse recipients, and only requests CPU particle/voxel synchronization when a downstream data consumer needs it. Pure GPU preview recipients are excluded from that demand traversal. The GPU context gate serializes component access and is cancellation-aware.
- Current integrated Release/Yak builds in `docs/ACTIVE_WORK.md` compile both owned files. The latest local Yak package after the Function Attractor fix is recorded in `docs/handovers/GH2_PERIODIC_SURFACE_DEFAULTS.md`; it remains local and unpublished.
- Hostless lifecycle evidence: `.codex-temp-gh2-reference/two-solver-definitions.log` verifies distinct sessions, one-step independence, Max stop and Pause; `solver-reset-while-run-true.log` verifies reset replaces the engine while Run remains true; `solver-cancel-gpu-gate.log` verifies cancellation while queued does not advance or strand the gate; `paused-output-demand.log` verifies no disconnected readback and one paused Particle Positions sync without advancing. These probes use zero-particle fixtures and rebuilt Tree-schema Solver inputs.
- Immediate next action: run one nonempty Slime Intro simulation in GH1 and GH2 at matched initial state/settings; compare particle positions and voxel values at fixed iterations, then exercise live group/voxel/settings changes, actual readback, reset/cancel/disposal, and preview-only consumers. The one-particle hostless sink probe `.codex-temp-gh2-reference/test_nonempty_3d_sink_parity.ps1` gets through fixture setup but V4 `SolverGpuInputSnapshot.Capture` fails at Rhino `rhcommon_c` initialization (`0x8007045A`) before GPU execution; log `.codex-temp-gh2-reference/gh2-nov28-nonempty-3d-sink-parity.log`. Running inside Rhino 9 is required for nonempty parity. A `RhinoCore(NoWindow)` attempt previously terminated at native initialization (`0xC0000409`).
- Constraints: user authorizes short Rhino sessions and wants the desktop yielded whenever needed. The open Rhino 9 window `Grasshopper - 01_Slime Intro` was not focused or changed during this continuation. No Git mutation, install or publication. Preserve unrelated worktree changes; coordinator owns `docs/ACTIVE_WORK.md` and builds.
