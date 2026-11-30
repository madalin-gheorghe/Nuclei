# GH2 Solver Lifecycle Handover

Updated 2026-11-27 20:03 Europe/Bucharest

- Task ID: GH2-27 / GH2-03; status: verifying.
- Objective: source-review and close clear solver lifecycle parity gaps against current V4, focusing on independent GPU sessions, reset/step/run/pause, iteration limits, cancellation, input changes, disposal, and demanded GPU readback.
- Authorization: user requested parallel agents for the active local V4-to-GH2 port. No Rhino UI, GitHub operations, commit, install, or publication.
- Contracts/source: root and `Nuclei-v4/AGENTS.md`, `CODING_GUIDE.md`, `REVIEW_GUIDE.md`, `docs/V4_ARCHITECTURE.md`, `docs/V4_PRESERVATION_CONTRACT.md`, reviewed GH1 `Solver_GPU.cs` and output-demand/session paths.
- Ownership: delegated agent owns `Nuclei-v4/Nuclei4.GH2/SlimeWorkflowComponents.cs` and `Gh2GpuSolverOutputSink.cs` only. Coordinator owns this handover and `docs/ACTIVE_WORK.md`.
- Acceptance: identify behavior gaps from current GH1 source; fix clear gaps in owned files; run targeted hostless checks and GH2 Release build; state host-only limitations. Do not claim GPU runtime parity without Rhino.
- Starting state: branch `main`; preserve all existing modifications. Root separately owns `NucleiGh1VoxelMergeMigrator.cs` and `NucleiV4Gh1MigrationTable.cs`.
- Immediate next action: compare live simulation data against the fresh GH1 reference and verify actual D3D11 output readback in Rhino. Continue lifecycle checks headlessly where they do not require GPU data; do not treat control-flow checks as simulation parity.

## Coordinator follow-up (2026-11-26 18:31 Europe/Bucharest)

- Agent changes in `SlimeWorkflowComponents.cs`: reset snapshot now includes wrap boundaries and resets when voxel dimensions/size, particle counts, or species change, following GH1 state matching.
- `Gh2GpuSolverOutputSink.cs` was inspected but not changed. Remaining gaps: GH1 live settings/group updates are not fully represented; CPU output demand currently treats any direct connection as requiring readback, without recognizing GPU-preview consumers.
- Agent build stopped before compilation with `NU1301` during restore. Integrated root attempt log: `.codex-temp-gh2-reference/gh2-parallel-audits-integrated-build.log`; current assets contain the failed restore error. Re-establish assets offline if possible and compile serially.

## Compile recovery (2026-11-26 18:38 Europe/Bucharest)

- Root compiled the current adapter against existing local project-reference binaries via temporary offline assets; 0 warnings/errors. No referenced projects were rebuilt; lifecycle runtime checks remain open.

## Installed GH2 9.1 lifecycle probes (2026-11-26 20:14 Europe/Bucharest)

- Environment: installed Rhino 9 GH2 9.1.26315.13001 loaded the local GH2 RHP in headless STA PowerShell. Probes opened two Slime Intro documents, replaced the archived Solver GPU with a fresh-schema instance and reconnected its wires. Particle count was temporarily set to zero to avoid RhinoCommon random seeding outside Rhino. No source edits, builds, package operations, or UI control were performed for these probes.
- Independent sessions, Step, max-iteration stop and Pause: `.codex-temp-gh2-reference/two-solver-definitions.log` reports `ENGINE_A=True ENGINE_B=True SAME_ENGINE=False`, then stepping A yields `AFTER_STEP_A=1 B_UNCHANGED=0`; Run on B with Max=1 yields `RUN_B_ITERATION=1 STATUS=Complete`; Pause retains `PAUSE_B_ITERATION=1 STATUS=Paused`. This is headless control-flow evidence only.
- Reset while Run remained enabled: `.codex-temp-gh2-reference/solver-reset-while-run-true.log` observed `PRE_RESET_RUN ITERATION=4 RUN=True STATUS=Running PHASE=Computing`, then `RESET_WHILE_RUN_TRUE OBSERVED=True ITER_AT_RESET=0 RUN=True ENGINE_REPLACED=True`. After stopping Run, the session remained valid at iteration zero with status Reset. This verifies the reset during an active run chain without first disabling Run.
- Cancellation while queued at the serialized GPU gate: `.codex-temp-gh2-reference/solver-cancel-gpu-gate.log` held the session semaphore, started a Step solution with a cancellation token, and cancelled while the component was queued. Result `CANCEL_AT_GPU_GATE PHASE=Cancelled ITERATION=1 STATUS=Paused GATE_RELEASED=True`; cancelled work did not advance or strand the gate.
- Paused output demand: `.codex-temp-gh2-reference/paused-output-demand.log` disconnected solver data outputs, stepped once, and observed `PAUSED_NO_DEMAND ITERATION=1 PARTICLE_SYNC=0 VOXEL_SYNC=0`. After restoring the Particle Positions recipient and solving while paused with Step=false, result was `PAUSED_PARTICLE_DEMAND ITERATION=1 PARTICLE_SYNC=1 VOXEL_SYNC=0 SOLUTION=Completed`. Particle CPU synchronization was deferred until demanded and no extra step occurred. The session had zero particles, so non-empty output content and actual device readback remain unverified. This earlier run only covered particle demand; later voxel extractor demand is verified below.
- The old saved-schema data-iteration issue is tracked in `docs/handovers/GH2_OPTIONAL_TWIG_READS.md`; these lifecycle probes used the rebuilt Tree-access Solver GPU schema.

## Paused voxel extraction demand checkpoint (2026-11-27 20:00 Europe/Bucharest)

- Extended the existing installed GH2 9.1 STA headless lifecycle probe with the current `Gh2ExtractVoxelPositions` connected to the Solver GPU voxel output after a paused step. The solver synchronized voxel readback only after that downstream extractor demanded it: `PAUSED_VOXEL_DEMAND ITERATION=1 VOXEL_SYNC=1 SOLUTION=Completed EXTRACTOR=Completed FAULT=`.
- Solver iteration remained 1; no extra step occurred. Test harness `.codex-temp-gh2-reference/test_paused_voxel_demand.ps1`, log `.codex-temp-gh2-reference/paused-voxel-demand.log`.
- The graph was run with zero particles, so this verifies output-demand/lifecycle wiring only. Nonempty voxel values, live D3D behavior and Rhino-host parity remain open.

## Nonempty parity probe boundary (2026-11-27 20:03 Europe/Bucharest)

- Attempted to create a synthetic one-particle 8x8x8 3D snapshot and compare the shared V4 engine through GH1 and GH2 output sinks at fixed iterations. Outside Rhino, RhinoCommon failed while constructing the initial `Plane`: `rhcommon_c` initialization error `0x8007045A`. The probe stopped before snapshot capture or GPU dispatch; it provides no particle/density parity evidence.
- Harness `.codex-temp-gh2-reference/test_nonempty_3d_sink_parity.ps1`. Continue this comparison in Rhino 9.1 where RhinoCommon native initialization and particle construction are available.

## Latest-build lifecycle recheck (2026-11-29 09:52 Europe/Bucharest)

- Rebuilt plugin with the current input-contract changes, then reran solver control probes. Two independent GH2 definitions created distinct engines; stepping A left B at zero; Run with Max=1 completed exactly one iteration; Pause retained the iteration. Reset while Run=true replaced the engine and returned the iteration to zero. Cancellation while queued at the serialized GPU gate cancelled without advancing and released the gate.
- Initially the visible preview components attempted Rhino native texture initialization in a headless solution, causing an abnormal process exit before demand assertions. With Voxel/Particle/Trail previews explicitly hidden in a disposable test copy, fresh latest-build tests pass: no-demand step `ITERATION=1 PARTICLE_SYNC=0 VOXEL_SYNC=0`; paused particle demand `ITERATION=1 PARTICLE_SYNC=1 VOXEL_SYNC=0`; paused voxel demand `ITERATION=1 VOXEL_SYNC=1 EXTRACTOR=Completed`. Test copies: `.codex-temp-gh2-reference/test_two_solver_definitions_hidden_previews.ps1`, `test_paused_output_demand_hidden_previews.ps1`, `test_paused_voxel_demand_hidden_previews.ps1`. The older log is stale and was not used as evidence.
- These fixtures use zero particles, so actual nonempty device readback/content remains unverified. The preview fixture separately fails during `Rhino.Display.TextureCache.Remove` because Rhino native `rhcommon_c` cannot initialize (`0x8007045A`). Rhino-host preview and nonempty simulation parity remain required.

## GH1 Solver GPU persistent-settings migration (2026-11-29 10:05 Europe/Bucharest)

- A direct `IMigrateComponent` fixture exposed that GH1 Solver GPU's persistent `settings` strings were not being carried to GH2 input 7. `NucleiGh1SolverMigrator` now reads the legacy input's flattened persistent values and maps nonempty strings in order. This matches GH1's `GetDataList`/Flatten input with GH2's Tree input carrying the Flatten modifier.
- Current exact GH1 reference regression preserves three ordered settings strings (`DeathSettings True 6 2 1 8 4`, `DivisionSettings True 8 3 2 11 6`, `SpeciesInteractionSettings 0.25 0.5 0.75`) at GH2 `settings` and preserves Reset `True` at GH2 input 4. GH1 accesses `item,item,list,list`; GH2 mapped input accesses are `Item,Tree,Item,Item,Item,Item,Item,Tree`. Probe/log: `.codex-temp-gh2-reference/test_solver_migration_settings_data_isolated_gh1.ps1`, `gh2-solver-migration-settings-data.log`.
- A second direct migration fixture with no persistent settings confirms GH2 input 7 remains empty. Probe/log `.codex-temp-gh2-reference/test_solver_migration_access_isolated_gh1.ps1`, `gh2-solver-migration-no-settings.log`.
- Release+Yak passes (six existing compatibility warnings, zero errors); all 41 constructors pass; Slime Intro restores 10 components/10 wires/Count=1000; Yak integrity passes (24 entries, no host assemblies, fresh GH1 reference embedded). RHP/Yak SHA-256 `CE6AFE686B7A3A2F027BDFA0D47D6A786389C00129ABF07F0C3FCCF7A1D85520` / `31B9DB71F12D6BD4CC002F8F087F97C28938BF2FD515E5332FDEA746FD5F1ACB`.
- Direct component migration still reports zero recreated connections. Do not treat this as a whole-document wire test; `DocumentIO.Convert1`/wire reconstruction and migrated runtime remain Rhino 9 host gates. Nonempty solver GPU readback and simulation parity also remain open.
- Separate Voxel Preview headless Process also failed during `Rhino.Display.TextureCache.Remove` because Rhino native `rhcommon_c` could not initialize (`0x8007045A`). Rhino-host preview/reset and nonempty simulation parity remain required.

## Output sink parity audit (2026-11-29 10:56 Europe/Bucharest)

- Independent source comparison of Gh2GpuSolverOutputSink.cs against V4 Gh1GpuSolverOutputSink.cs found no justified host-independent source change after accounting for GH2-specific lifecycle helpers.
- Binding, voxel readback, particle materialization, preview positions and trail sampling use matching V4 behavior.
- This does not verify nonempty device frames, GPU readback content or Rhino-host display. The existing solver result parity and live execution gates remain open.

## Nonempty hostless boundary recheck (2026-11-29 14:50 UTC)

- A disposable installed-GH2 graph used a 4×4×4 voxel field and one explicitly seeded slime particle. The solver reaches GPU reset error before engine construction. Repeating SolverGpuInputSnapshot.Capture directly against that live field reproduces DllNotFoundException: rhcommon_c at SolverGpuInputSnapshot.PrepareResetPlane line 903, where the V4 snapshot constructs a Rhino Plane during the reset path. This occurs even for a 3D grid; it precedes the D3D step and particle readback. Harness/log: .codex-temp-gh2-reference/test_gh2_one_particle_gpu_readback.ps1, gh2-one-particle-gpu-readback.log.
- Conclusion: do not bypass or alter this shared V4 behavior to make hostless tests pass. Nonempty solver result parity requires executing the existing probe in Rhino 9. A second CUA check of the Rhino main window again displayed Bambu Studio in both screenshots despite Rhino/Grasshopper accessibility state; no UI input was sent. The prepared Rhino check remains the next definitive step when the visible surface matches.
