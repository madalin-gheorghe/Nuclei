# GH2 Optional Twig Read Audit

Updated 2026-11-26 20:03 Europe/Bucharest

- Task: audit and correct optional GH2 Twig/Tree reads against current GH2 runtime behavior; follow-up Solver GPU iteration findings are included below.
- Runtime evidence: headless STA execution of current `Nuclei4_Slime_Intro.ghz` on the installed GH2 9.1.26315.13001 solution server. Construct Voxels completed with a 100×100×1 field; `SlimeParticleGroup` faulted at `SlimeWorkflowComponents.cs:87` with `System.IndexOutOfRangeException` from `Grasshopper2.Data.Tree<T>.TreeEmpty.TwigAccessor.get_Item(Int32)` inside `Component.Iteration.GetItemArray<T>`. Initial Particle Positions is `Access.Twig, Requirement.MayBeMissing` (`SlimeWorkflowComponents.cs:73`), so its absent data should be treated as an empty list to allow the V4 particle-count seeding path. Log: `.codex-temp-gh2-reference/gh2-current-slime-intro-step.log`.
- Consequence in the same run: the group output was never created, so Solver GPU received no particle groups and initialized a zero-particle session after GH2-34's empty-group parity change. The solution ended `Completed` overall while the group component was `Faulted` and no starter particles were seeded. This confirms the starter graph currently does not execute its intended 1000-particle path with the optional positions input unconnected.
- The probe then stopped before Step because its temporary harness attempted to instantiate abstract `Tree<Boolean>` rather than a concrete tree. Thus this run proves the initial-solution failure and empty solver setup only; it does not prove iteration behavior.

## Follow-up implementation and runtime check

- Implemented `Gh2DataAccess.GetTwigItems<T>` using `IDataAccess.GetPears<T>` for Item/Twig inputs and `GetTreeItems<T>` over non-null tree pears for Tree flattening. Slime initial positions, solver groups/settings, ant initial positions, optional attractor/inclusion geometry, and optional voxel vector lists now use these helpers. The ant initial-position requirement now matches V4's empty-list handling.
- Release adapter build passed with 0 warnings/errors (`.codex-temp-gh2-reference/gh2-optional-twig-parity-build.log`).
- Re-ran the Slime Intro through installed GH2 9.1. With count temporarily set to 0, Construct Voxels and Slime Particle Group both complete, the group object exists, and Solver GPU creates its session/engine; no empty-Twig fault occurs. The zero-particle session path is verified only in the headless harness, not in Rhino D3D11.
- Setting Step true causes the headless solution to invoke `SolverGpu.Process` twice in one solution. Temporary instrumentation recorded `IDataAccess.Index=0,1` with `IDataAccess.Iterations=2` for both the initial and step solution; the final solver iteration became 2. This is component data iteration, not evidence of two independently scheduled solutions. Log `.codex-temp-gh2-reference/gh2-step-process-trace.log`.
- The saved Slime Intro solver inputs deserialize as Particles=Item and settings=Twig, despite the current source declarations. The GH2 `IDataAccess.GetITree` API throws when used on the persisted Item port. A temporary Access.Tree source/runtime experiment was reverted; it did not establish a compatible schema migration. Reflection evidence: `.codex-temp-gh2-reference/gh2-solver-input-access.log`; failed probe: `.codex-temp-gh2-reference/gh2-slime-zero-particle-tree-input-trace.log`.
- The root fix must match V4's one `GetDataList` snapshot and one step per solution while preserving saved GH1/GH2 definitions, full particle-group lists and full settings lists. Do not treat skipping index 1 alone as complete: the current per-iteration Twig reads may expose only subsets of branched groups/settings.
- Restoring the normal starter count of 1000 passes the former empty-Twig failure and proceeds into V4 random seeding, then fails because `rhcommon_c` cannot initialize outside Rhino (0x8007045A). This is an environment boundary; normal-count startup, GPU simulation and iteration remain unverified.

## Whole-tree solver schema and refreshed definition

- Updated Solver GPU Particle Groups and Solver Settings to `Access.Tree` and read them through `IDataAccess.GetITree` plus non-null pear flattening, matching V4's single `GetDataList` snapshot rather than branch-local Twig reads. The fresh component constructor reflects input access `Item,Tree,Item,Item,Item,Item,Item,Tree` (`.codex-temp-gh2-reference/fresh-solver-tree-schema.log`); Release adapter build passed with 0 warnings/errors.
- Replaced the old Solver GPU object in the GH2 Slime Intro document with a fresh instance, reconnected all upstream/downstream parameter GUIDs, copied its canvas pivot, and saved `FileContents.All`. Reopened the updated `Nuclei-v4/Nuclei4.GH2/Examples/Nuclei4_Slime_Intro.ghz`: the two Solver inputs now deserialize as Tree, all 10 GH2 components and 10 wires remain, and the saved Particle Count remains 1000 (`.codex-temp-gh2-reference/updated-slime-defaults.log`, `.codex-temp-gh2-reference/updated-slime-intro-input-schema.log`). Pre-schema archive backup is `.codex-temp-gh2-reference/Nuclei4_Slime_Intro_pre_tree_schema.ghz`.
- Installed GH2 9.1 headless solution of the refreshed definition with count temporarily set to 0 creates `SolverGpuInputSnapshot`/engine and a subsequent Step ends at iteration 1 (`.codex-temp-gh2-reference/updated-slime-intro-runtime.log`). This exercises the GH2 compute lifecycle, not D3D11 simulation content or viewport drawing.
- Two-definition hostless lifecycle check opened the refreshed graph twice in the installed GH2 runtime. Distinct solver engine objects were created; stepping A yielded A=1/B=0; Run on B with Max Iterations=1 yielded B=1 and Status=Complete. With Run still true and Pause=true, B stayed at iteration 1 and Status=Paused (`.codex-temp-gh2-reference/two-solver-definitions.log`). Reset while running, cancellation behavior and output demand are still not verified.
- The old behavior of iteration 2 was caused by two component data passes (`Index=0,1`, `Iterations=2`) from serialized Item/Twig access. Tree schema reduces this graph to one data pass. Old GH2 archives deserialize their old access values and cannot be normalized through the public read-only `IParameter.Access`; only the authored GH2 example was regenerated so far. GH1 document conversion must be shown to instantiate the new schema.
- Rebuilt local Yak after the Tree schema change: Release build 0 warnings/errors; package SHA-256 `8781249BD54FAFE3D20FE267607D1CE2C176A7140766D0F94352FA0990389F8D`; `.rhp` SHA-256 `DDE7C147A82677E51627F6D2B1F5785B0EF11D8B40EB3B367243362C5D1CB205`. Package has 24 entries, no Rhino host DLLs, and embedded `Nuclei4.gha` matches fresh GH1 reference SHA `095A32DCB12D791B468E80F49791728DF30D9483CB5513D28B0952E8C67F306C`. Local/unpublished.
- Next: run the refreshed 1000-particle starter in Rhino 9, verify GPU step/readback and compare fixed-frame state to the exact GH1 reference; then cover Run/Pause/reset/cancellation, independent sessions, previews and GH1 archive migration. No Rhino UI or GitHub operations were used in these probes.

## Other source-level candidates

These were identified as source-level candidates before the `GetPears`/tree enumeration change; their individual component fallback outputs still need runtime checks.

| Component / input | Source | Current handling |
| --- | --- | --- |
| Point Attractor / Attractor Points (`Access.Twig`) | `Nuclei-v4/Nuclei4.GH2/Gh2VoxelAttractorComponents.cs:43` | `GetTwigItems<Point3d>`; empty normalization implemented, geometry fallback unverified. |
| Curve Attractor / Attractor Curves (`Access.Twig`) | `Nuclei-v4/Nuclei4.GH2/Gh2VoxelAttractorComponents.cs:198` | `GetTwigItems<Curve>`; empty normalization implemented, geometry fallback unverified. |
| Mesh Attractor / Attractor Meshes (`Access.Twig`) | `Nuclei-v4/Nuclei4.GH2/Gh2VoxelAttractorComponents.cs:378` | `GetTwigItems<Mesh>`; empty normalization implemented, geometry fallback unverified. |
| Voxel Inclusion in Mesh / Inclusion Meshes (`Access.Twig`) | `Nuclei-v4/Nuclei4.GH2/Gh2VoxelMeshInclusion.cs:39` | `GetTwigItems<Mesh>`; empty normalization implemented, component output unverified. |
| Define Voxel Values / Multiplier Value (`Access.Tree`) | `Nuclei-v4/Nuclei4.GH2/Gh2VoxelValueComponents.cs:43` | Flattens `ITree.NonNullPears`; output behavior with an empty tree unverified. |
| Define Voxel Vectors / Voxel Vector and Frequency (`Access.Twig`) | `Nuclei-v4/Nuclei4.GH2/Gh2VoxelVectorComponents.cs:36-37` | Both optional inputs use `GetTwigItems`; component fallback output unverified. |
| Define Discrete Vectors / Voxel Discrete Vectors (`Access.Twig`) | `Nuclei-v4/Nuclei4.GH2/Gh2VoxelVectorComponents.cs:217` | `GetTwigItems<Vector3d>`; empty formatter behavior unverified. |

`Construct Ant Particles` also calls `GetItemArray` on its Initial Particle Positions twig (`AntWorkflowComponents.cs:25,43`), but declares `Requirement.MustExist`; absence is expected to prevent processing rather than represent an optional empty list. It is not included as an optional-input candidate.

## Suggested resolution path

- The GH2 9.0 reference XML documents `IDataAccess.GetPears<T>(index, out Pear<T>[])` as valid for Item or Twig inputs, returning an array that may be empty and always returning true. `Gh2DataAccess.GetTwigItems<T>` now implements this and compiled against, then ran through, installed GH2 9.1 on the Slime Intro optional-position path.
- `Define Voxel Values` uses `Access.Tree`, which is outside the documented Item/Twig contract for `GetPears<T>`. It already gets an `ITree` through `GetITree`; use that tree's pear enumeration to flatten values while preserving branch metadata for image-row detection, or find a documented typed tree retrieval path. Do not continue calling `GetItemArray` merely to get a flat list unless empty-tree execution is proven safe.
- Resolve Solver GPU's multi-pass behavior without losing the full V4 group/settings lists; GH2 input trees on saved components must be treated according to their serialized access modes. Then run the normal-count Slime Intro graph and assert one Step advances exactly one iteration.
- Probe each table candidate with a valid upstream voxel field and an unconnected optional list, then check expected V4 fallback and output. Keep these source-level candidates open until runtime checks pass.

No Rhino UI, GitHub operation, install, or publication was performed.
