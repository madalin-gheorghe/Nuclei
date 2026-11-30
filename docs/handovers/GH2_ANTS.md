# GH2 Ant Workflow Handover

Updated 2026-11-27 20:24 Europe/Bucharest

- Task ID: GH2-24; status: complete.
- Objective: compare GH2 ant workflow component behavior/defaults/labels/outputs with current reviewed V4 GH1 source, make clear parity fixes, and verify the GH2 build.
- Authorization: user asked to spawn two agents for two components in parallel during the ongoing Nuclei V4 to GH2 port. No Rhino UI, GitHub operation, commit, install, or publication.
- Contract/source: root and `Nuclei-v4/AGENTS.md`; `docs/V4_ARCHITECTURE.md`; `docs/V4_PRESERVATION_CONTRACT.md`; reviewed V4 source and `Nuclei-v4/REVIEW_2026-11-24.md`.
- Ownership: delegated agent owns only `Nuclei-v4/Nuclei4.GH2/AntWorkflowComponents.cs`; coordinator owns this handover and `docs/ACTIVE_WORK.md`.
- Acceptance: source-level parity gaps fixed without unrelated edits; affected GH2 build succeeds; report exact evidence and host-only limits.
- Starting revision: `main` / `origin/main`; preserve all pre-existing worktree modifications and untracked GH2 files.
- Immediate next action: in the next coordinated Rhino session, test Construct Ant Particles with a deterministic field and both an inside-grid and outside-grid start point; assert particle count, `group.ant`, parent group and status message, then compare matched GH1/GH2 output. Continue with the GH2 Solver GPU ant path only after non-empty seeding is proven.
- Remaining: this source/build-scoped review found no additional defect. Integrated Release/Yak verification is coordinator-owned; non-empty ant seeding, solver behavior and visual/runtime parity remain host gates.

## Checkpoint (2026-11-26 16:42 Europe/Bucharest)

- Compared `AntWorkflowComponents.cs` with GH1 `ParticleGroup_Constructor_Ant.cs`, `Voxel_Settings_Ant.cs`, and `Particle_Settings_Ant_Slime.cs`. Particle seeding, floored sensor angles, defaults/color alpha, ant flag, settings token order/falloff clamp, and legacy port order align.
- Restored V4's visible created-count message in the GH2 Construct Ant Particles component with `Message.Remark("Ant Particles: <count>", ...)`.
- Verification: `dotnet build Nuclei-v4/Nuclei4.GH2/Nuclei4.GH2.csproj -c Release -m:1 -p:BuildYakPackage=false --no-restore -p:BuildProjectReferences=false` passed, 0 errors, existing NU1701 RhinoCommon/Grasshopper reference warnings. No Rhino Process/runtime check or visual comparison was performed.
- Status: complete for this source/build-scoped task. Coordinator review and integrated build remain.

## Current source review (2026-11-27 20:24 Europe/Bucharest)

- Reviewed current `AntWorkflowComponents.cs` against current V4 `ParticleGroup_Constructor_Ant.cs`, `Voxel_Settings_Ant.cs`, and `Particle_Settings_Ant_Slime.cs`; no source change was justified.
- `ConstructAntParticles.Process` resolves the field through shared `VoxelFieldAccess`, reads the required initial-position Twig, applies the reviewed color fallback, floors sensor and rotation angles, calls the same V4 `ParticleGenerator.CreateFromPointsInField`, sets `ant=true`, assigns particles, and emits `Ant Particles: N`. Its ports retain GH1 short nicknames and required initial positions.
- Ant voxel settings preserve default values, token order `foodDiffuse foodDecay baseDiffuse baseDecay range falloff`, and the V4 falloff clamp; species interaction preserves the three 0.5 defaults and token order.
- No build was run per coordinator instruction. Existing focused runtime evidence and its limit are in `docs/handovers/GH2_ANT_HEADLESS_RUNTIME.md`: an inside-grid point reaches `CreateRandomPlane` and fails at RhinoCommon `Vector3d.Unitize` because headless `rhcommon_c` initialization fails (`0x8007045A`); the outside-grid case alone cannot verify non-empty seeding. Runtime parity remains open.

