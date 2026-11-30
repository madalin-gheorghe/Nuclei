# GH2-64 Particle Extractor Empty-Output Shape

Updated 2026-11-29 18:54 Europe/Bucharest

## Objective, authorization and contracts

Compare current reviewed GH1 V4 and installed GH2 behavior for empty particle groups across Extract Particle Positions, Extract Particle Trails, Extract Particle Vectors, and Extract Particle Neighbour Count. If verified behavior differs, align GH2 output tree/list shape with V4 while preserving GH1 identities and saved definitions.

Authorization: local repository work and disposable hostless probes are part of the active Nuclei V4→GH2 request. Keep Rhino UI interaction to a short check only when the captured screenshot visibly matches the Rhino window; prior authorization persists. No GitHub pull, push, publication, commit, install, or changes to GH1 source/definitions.

Relevant contracts: `docs/V4_ARCHITECTURE.md`, `docs/V4_PRESERVATION_CONTRACT.md`, `docs/V4_VOXEL_PREVIEW_GOLDEN_MASTER.md`, `Nuclei-v4/AGENTS.md`, `Nuclei-v4/CODING_GUIDE.md`, `Nuclei-v4/REVIEW_GUIDE.md`.

## Task state

- Task ID: GH2-64
- Status: investigating
- Starting revision: `ac821c29c2fd0c47ca332cfb3e73eda8df250bad`, branch `main`.
- Task-owned production files if a confirmed mismatch is demonstrated: `Nuclei-v4/Nuclei4.GH2/Gh2ParticleExtractors.cs` only. Task-owned ignored test files/logs under `.codex-temp-gh2-reference/`.
- Preserve unrelated working-tree changes, including current untracked adapter sources, active-work records, and prior migration edits.
- Baseline backup: none needed; no production changes have been made for this task.

## Acceptance

1. Exercise the current-source GH1 extractor solve methods with an empty `ParticleList` whose `OrderedParticleGroups` contains two empty groups. Capture the exact `SetDataTree`/`SetDataList` arguments. Prefer a focused IGH_DataAccess proxy; if an output parameter/solution check is used, it must run in Rhino.
2. Exercise the installed GH2 components with the same initial ParticleList and inspect each output tree’s path count, item count and branch paths.
3. Compare each output kind separately. Do not infer Vectors or Neighbour Count behavior from Positions/Trails: V4 uses `SetDataList` for the former and `SetDataTree` for the latter.
4. If a real mismatch is confirmed, update the GH2 output only, add a regression assertion, build a local Release+Yak package in an isolated output directory, rerun 41 constructors, Slime Intro restore, and Yak integrity. If final GH1 output shape cannot be proven outside Rhino, retain the investigation as unresolved and make no speculative production change.
5. Record exact commands, logs, current source/build hashes and open host gates here and in `docs/ACTIVE_WORK.md`.

## Evidence and unresolved question

- GH2 runtime: `.codex-temp-gh2-reference/gh2-particle-empty-list-shape.log`. For two empty groups, all four components complete without fault; Positions and Trails each have 1 path/0 items at `{0;0;0}`, Vectors and Neighbour Count each have 1 path/0 items at `{0;0}`.
- V4 source: `Particle_Extractor_Point.SolveInstance` and `Particle_Extractor_TrailPoints.SolveInstance` create new empty `Grasshopper.DataTree<T>`, append only for existing particles/trail samples, and call `DA.SetDataTree`; raw empty tree has 0 paths/0 items (`.codex-temp-gh2-reference/gh1-empty-particle-output-tree.log`). `Particle_Extractor_NeighbourCount` uses `SetDataList` with an empty list; `Particle_Extractor_Vector` also uses an empty list. These input argument shapes alone do not prove the final GH1 volatile output shape.
- The normal GH1 empty-positions component probe fails at GH_Document static initialization (`.codex-temp-gh2-reference/gh1-empty-particle-positions.log`). A first DispatchProxy attempt fails at Add-Type because `System.Reflection.DispatchProxy` was not referenced (`.codex-temp-gh2-reference/gh1-empty-extractor-direct-process.log`).
- A fresh exact-source GH1 assembly build completed in an isolated output folder with `SkipGrasshopperInstall=true`; hash matches the known fresh reference `1BD798A5E1E5A364FEB383E6298892E95B9F92F4E72A69501CAE798D08EDBFD2`; log `.codex-temp-gh2-reference/gh1-current-source-particle-extractors-build.log`. No user Grasshopper Libraries path was successfully changed.
- Existing CUA window mismatch prevents a safe in-Rhino comparison now: selected Rhino 9 title/AX state was paired with a Formula 1 photo-viewer screenshot; no UI input was sent.

## Immediate next action

The GH1 solve proxy now runs with an explicit reference to the DispatchProxy assembly. The exact-source GH1 Positions and Trails each pass a zero-path, zero-item tree to SetDataTree. Vectors and Neighbour Count each pass a zero-item list to SetDataList. The four-component probe is .codex-temp-gh2-reference/probe_gh1_all_empty_particle_extractors.ps1 and its log is .codex-temp-gh2-reference/gh1-all-empty-particle-extractors-direct-process.log. This captures the arguments before the GH1 scheduler assigns volatile output.

Keep GH2-64 open for a final output comparison in Rhino. The standalone GH2 empty-tree API experiment did not complete because RhinoCommon was unavailable in that probe. No production source was edited. Continue with the first Rhino session in the [ranked migration plan](../GH2_MIGRATION_PLAN.md).

## Rollback and remaining work

No source edits yet. If implementation is authorized by this evidence, rollback is limited to the GH2-64 change in `Gh2ParticleExtractors.cs`; preserve any overlapping pre-existing edits. This task does not close nonempty GPU parity, trail/position order, preview visuals, GH1 archive reconnection, Rhino/Dendro fallback, or the rest of the full migration.