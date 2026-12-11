# Nuclei V4 to Grasshopper 2 — execution plan

## Resume here · 2 December 2026

**Paused after the full FD3E Type 7 build and hosted verification.** The 18 conversions and ordered topology checks, 2D/3D density lifecycle and bounded solver checks have evidence. The latest three 3D density timing pairs passed, with an earlier marginal miss retained. On resume, align the workspace packaging inputs to the verified snapshot and triage distinct saved-input gaps offline. Follow the [December 2 handover](handovers/GH2_HANDOVER_2026-12-02.md) for exact evidence, remaining gates and GPU simulation acceptance.

| Change since last run | Shortest useful check |
|---|---|
| Comparator or report only | Replay saved captures offline, including a known failing sample. Recapture if required data are missing. |
| Starter or packaging only, verified identical runtime binaries | Inspect package contents and example hash, then open the installed starter in a clean profile and check Type 7, wiring, step and visible density. |
| Preview code or a new candidate | Verify host identity and zero restored documents. Reuse the density-close runner, syntax-check its scripts and validate its pixel comparator offline. Capture baseline, visible density, hidden, shown again, disconnected and post-close frames with fixed camera. Check the density region returns to baseline and reappears when shown. Keep document-close cases last. |
| Shared solver, shader or migrator change | Run the smallest affected fixture first, then affected definitions. For release, run the applicable full matrix on the pinned candidate. Record prior candidate results as historical evidence. |

Batch compatible functional cases inside one task-owned Rhino session per host with fresh documents and known state. Keep GPU timing serial. Preserve independent paired starts and alternating host order for release timings, but collect compatible preview configurations per launch after resetting the scene and warming each configuration. Measure completed presentation separately from CPU submission and GPU solver time. Record startup, fixture and comparison durations to verify any speedup.

Use one current checkpoint with candidate hash, last pass, first open gate, evidence and replay command. Generate it from case summaries where available. Keep older entries as history. The latest handover sets the remaining-usage stop at **20%**. Outstanding release evidence includes completed presentation, clean-profile Yak CLI installation and unresolved items in the coverage matrix. Preserve accepted upstream geometry and larger-GPU variability decisions.

## Original test design

The saved-archive audit found 211 Nuclei instances across 27 distinct component IDs and 697 input connections. All 211 had a mapping. The adapter already contains ants, population, voxel tools, extractors and volume components. Test those implementations by workflow and fix failures at their common source. The historical synthetic conversion verified one wire and branched data. Real archives previously produced a GH1 interop fallback for Slime Particle Group. Rerun that case on the fixed registry. [Coverage audit](handovers/GH2_MIGRATION_COVERAGE_AUDIT.md) · [Verification record](ACTIVE_WORK.md)

## 1. Get the first GH1/GH2 diff

1. Reuse an identifiable task-owned Rhino process if available. Query the required GH1 GUIDs using ComponentServer.EmitObjectProxy and verify the actual instantiated component's assembly. If absent or mismatched, launch one isolated GH1 reference process using the existing validator's private library-root approach. Give GH2 its own task process. Run GPU work serially. Avoid blind ParseGHA, hard-coded window IDs and changes to the installed user library.
2. Build only if matching outputs are unavailable or sources changed. Stage the adapter with its complete dependency set in a fresh directory. Record SHA-256 for the staged GHA, RHP and dependencies and verify loaded locations/MVIDs in each process, including the shared Nuclei4 and D3D11 modules. Use the same V4 source and matching shared binaries. A stale dependency invalidates that comparison. For routine builds use:

   `dotnet build src/v4/Nuclei4.GH2/Nuclei4.GH2.csproj -c Release -m:1 --no-restore -p:BuildYakPackage=false -p:SkipGrasshopperInstall=true`

3. Make one explicit-point fixture per host from the same specification. Field 16 × 16 × 1, voxel size 1, entirely walkable, points (4.5, 4.5, 0.5) and (10.5, 10.5, 0.5) in that order, one slime group, wander off. Log resolved inputs including wrap, time step, settings, starting planes, field origin and active mask. Disable timers and continuous Run before solving. Capture reset and iterations 1, 3 and 10. Iteration 3 exercises deposition after warm-up. Synchronize requested outputs at the recorded iteration and check the capture leaves the iteration unchanged.
4. Match the controlled initial conditions, dimensions, authored inputs and packing. Check the requested iteration, finite data, fixture-specific population, motion after warm-up and positive deposition. Report aggregate density mass and occupied cells. Treat downstream differences in coordinates, density placement and emergent networks as expected variation. Use exact frame deltas only as optional diagnostics.
5. Reuse existing bounded captures. Investigate systematic physical differences with a focused repeat only if a behavioral check fails or an aggregate suggests a reproducible bias. Render a common frozen input to isolate renderer differences. Judge independently evolved live views by visibility, mode and lifecycle.

## 2. Turn the successful path into a batch runner

Use one proposed PowerShell entry point under `tools/Nuclei.Gh2Validation/`, with small GH1 and GH2 host scripts plus an offline comparator. Put maintained scripts and fixture specifications in Git-tracked locations. Store generated working copies, arrays and logs under an ignored run directory. Suggested interface after implementation:

```powershell
./tools/Nuclei.Gh2Validation/Run.ps1 -Suite Parity
./tools/Nuclei.Gh2Validation/Run.ps1 -Suite Definitions -Only 01,15
./tools/Nuclei.Gh2Validation/Run.ps1 -Suite Definitions -Resume
./tools/Nuclei.Gh2Validation/Run.ps1 -Suite Release
```

| Reuse | Adaptation |
|---|---|
| [DefinitionValidator](../tools/Nuclei.DefinitionValidator/README.md) | Reuse isolated launch, hash checks, JSON progress, endpoint inspection and document disposal. Its defaults expect an older conversion manifest, map and 14 files. Discover the 18 originals in `examples/v4/*.gh` explicitly. Report missing/added files against the inventory. |
| Local `.codex-temp-gh2-reference/gh2-parity-export.py` and `controlled-parity-stage.py` | Extract bounded control and readback. Replace fixed document names, iteration assumptions and overwritten CSV paths with fixture inputs and per-run outputs. Assert completed phase, no faults, document identity and expected iteration for every capture. |
| Local `.codex-temp-gh2-reference/RhinoMigrationProbe/` and `audit_gh1_migration_coverage.ps1` | Reuse live DocumentIO.Convert1 and source inventory. Derive expected endpoints from GH1 and the intended port mapping independently of the converted graph. |
| Local `.codex-temp-gh2-reference/trace_continuous_run.py` | Reuse solution start/completion/cancellation and viewport draw counters for a bounded lifecycle test. Keep diagnostic readback outside performance runs. |

One host launch per generation and binary set can serve a batch. Open one fresh working copy per case, disable scheduling until configured, dispose documents and subscriptions afterwards, and verify the next case starts clean. Hash originals before/after. Bound each stage with a watchdog. On a hang, save the last stage, restart only the runner-owned host and continue independent cases. A shared identity or registry failure blocks the affected host batch immediately. A missing dependency blocks only the cases that require it.

Write one atomic result per fixture and stage with status (pass/fail/blocked/unrun), actual/expected, evidence paths, duration and a replay command. Generate a short summary with the first actionable failure and next command. Key reuse by source definition and asset hashes, fixture settings, scripts/comparator, binaries and host environment including Rhino/GH builds, plug-ins, GPU and driver. Cache GH1 reference outputs across GH2-only edits. Re-run changed GH2 results on the new candidate. Reuse unrelated results for development triage only when their inputs are demonstrably unchanged. Measure elapsed time, host launches, cases reused and manual interventions on the first full batch to identify the next worthwhile optimization.

## 3. Run gates in dependency order

| Gate | Run and acceptance |
|---|---|
| Solver lifecycle | On nonempty graphs exercise reset during Run, step, idle, pause/extract, input edits, Max, cancellation, close/reopen and two independent solvers/documents. Assert session creation/disposal, independent iterations, completed draws during Run, no stale callbacks or cross-document advancement, and same-iteration paused output. Check preview-only demand avoids unwanted CPU readback. |
| Viewport and speed | Compare voxel, particle and trail captures at a matched fixed frame and identical camera, size, mode, hardware and driver. Exercise 2D/3D, trails off/on, hide/show, disconnect and close. Check visibility and stale frames in Rhino. Time serially after warm-up, without screenshots/readbacks in the timed interval. At least three paired steady-state runs per configuration. Require each GH2 median ≤ 1.05 × matched GH1 median. Preserve raw timings and p95 for diagnosis. [Preview contract](V4_VOXEL_PREVIEW_GOLDEN_MASTER.md) · [Performance contract](V4_PRESERVATION_CONTRACT.md) |
| Workflow correctness | Start with 16 Ants Intro (movement, food, pheromone), 06 Multiple Populations (group order/counts), 04/05 Growth (division/death), 10 Attractor Curves, 12 Vector Fields and 15 Function Voxels (active cells, scalar/vector output). Include 14 for 3D. Check extractor paths, empty branches and paused data against GH1. Use tiny native fixtures where archive conversion or an external dependency obscures the component behavior. Exercise volume iso surface, continuous/discrete, held Update and cache, native Dendro output and isolated mesh fallback. |
| All shipped archives | Pilot 01 Slime Intro and 15 Function Voxels. Then batch all 18 including image/map, complex and 3D ant examples. For every file open the GH1 copy, inventory objects, external dependencies/assets, saved defaults, dynamic ports, geometry, tree paths and ordered wire endpoints. Convert with DocumentIO.Convert1 in real Rhino, require native GH2 replacements for supported Nuclei nodes, save a new GHZ, reopen, recheck topology/data and run a bounded solve with a fixture-specific nonempty output assertion against GH1. Record external interop by owner and affected path. Give structural and runtime checks separate statuses. Add small synthetic fixtures for uncovered components, dynamic inputs and standalone parameters absent from the corpus. |
| Installed release | Build the Windows Rhino 9 Yak once the candidate passes. Install locally into a clean test profile, verify package and loaded hashes, GH1 coexistence, seven palette sections and the actual packaged Slime Intro's values, short ports, wiring, reset/step and visible Type-7 preview. Check original GH1 definitions reopen unchanged. Report the 18-file matrix and any blocked dependencies explicitly. Only accept tracker items supported by final-candidate evidence. |

During development, rerun the smallest failing case, then all definitions sharing the affected component, then the missing or invalidated release gates. Group failures by stage, component GUID and first divergent assertion. Fix one representative and replay its group. A break in common migration code can explain failures across many files. Keep headless archive/schema checks as fast preflight. Use real Rhino for registration, conversion, GPU behavior and viewport acceptance.


**Paste into the implementation chat:**

> Read the Resume here section and latest checkpoint. Continue on the first open gate using its existing runner and the pinned candidate. Replay saved captures before launching Rhino. Report the first failing assertion and its replay command. Update the current checkpoint at a milestone, blocker or the documented usage threshold. Preserve all originals and autosaves. Keep Git network operations and publishing under explicit user control.
