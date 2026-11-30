# GH2 Solver Paused Readback Fault Verification

Updated 2026-11-29 11:37 Europe/Bucharest

- Task ID: GH2-03-FLT-RB; status: complete.
- Objective: cover particle and voxel synchronization failures in the GH2 solver fault latch during paused, demanded readback.
- Authorization: part of the user's requested local V4-to-GH2 migration and verification. No GitHub operations, commits, publication, install, or Rhino UI commands.
- Source of truth: current reviewed GH1 `Solver_GPU.cs` and GH2 `Gh2GpuBackend.cs` / `SlimeWorkflowComponents.cs`. Existing hook stages `SynchronizeParticleOutput` and `SynchronizeVoxelOutput` already exist; this task should not change production source absent a proven mismatch.
- Expected behavior: a demanded readback exception latches `GPU readback error`, reports a GH2 error, preserves iteration and last CPU-visible output, performs no retry on a later paused solution, and only clears after a successful explicit Reset.
- Owned files: ignored `.codex-temp-gh2-reference` probe/log only; this handover and coordinator-maintained `docs/ACTIVE_WORK.md`.
- Exclusions: no GH1/GH2 code edits, schema/default changes, Rhino UI commands, Git mutations, or package publication.
- Acceptance: run independent particle and voxel readback exception cases against the currently built GH2 plug-in, each after one successful no-demand step and then a paused demanded solution. Verify latch/no-retry/snapshot/iteration/reset-recovery behavior. If hostless Rhino-native initialization prevents a case, record the exact failure and keep the gate open.
- Completed action: extended `.codex-temp-gh2-reference/test_gh2_solver_fault_readback.ps1`, which dot-sources the existing reset/step/update fault probe and then exercises particle and voxel sync failures after a no-demand step.
- Starting state: `main`, preserving all current dirty and untracked files. Existing fault-latch implementation is in `Nuclei4.GH2/Gh2GpuBackend.cs` and `SlimeWorkflowComponents.cs`; no source change is planned.
- Verification command: `pwsh -NoLogo -NoProfile -ExecutionPolicy Bypass -File .codex-temp-gh2-reference/test_gh2_solver_fault_readback.ps1`.
- Final output: exit code 0; `.codex-temp-gh2-reference/gh2-03-fault-readback-probe.log` ends `READBACK_FAULT_PROBE=PASS`. Both cases reported `GPU readback error`, retained iteration 1 and the same CPU output/snapshot references, made no second fault-hook call on the next solution, and recovered to `Reset`, iteration 0, with a live engine after explicit reset. Original fault scenarios pass in the same run.
- Probe correction: initial attempts failed before readback because the copied fixture still had Reset=true; the setup now explicitly sets Run=false, Step=true, Reset=false and Pause=false before the no-demand step. The final verification log is the third run; failed attempt logs are retained for transparency. No production source edits were made.
- Next bounded task after this check: return to GH2-03 fixed-state nonempty GPU parity and Rhino integration/preview checks.
