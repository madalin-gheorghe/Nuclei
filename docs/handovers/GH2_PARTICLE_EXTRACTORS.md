# GH2 Particle Extractors Handover

Updated 2026-11-26 16:41 Europe/Bucharest

- Task ID: GH2-25; status: complete.
- Objective: compare GH2 particle extractor behavior/defaults/labels/outputs with current reviewed V4 GH1 source, make clear parity fixes, and verify the GH2 build.
- Authorization: user asked to spawn two agents for two components in parallel during the ongoing Nuclei V4 to GH2 port. No Rhino UI, GitHub operation, commit, install, or publication.
- Contract/source: root and `Nuclei-v4/AGENTS.md`; `docs/V4_ARCHITECTURE.md`; `docs/V4_PRESERVATION_CONTRACT.md`; reviewed V4 source and `Nuclei-v4/REVIEW_2026-11-24.md`.
- Ownership: delegated agent owns only `Nuclei-v4/Nuclei4.GH2/Gh2ParticleExtractors.cs`; coordinator owns this handover and `docs/ACTIVE_WORK.md`.
- Acceptance: source-level parity gaps fixed without unrelated edits; affected GH2 build succeeds; report exact evidence and host-only limits.
- Starting revision: `main` / `origin/main`; preserve all pre-existing worktree modifications and untracked GH2 files.
- Immediate next action: agent compares GH1 V4 particle extractor classes and archived parameter contract against the GH2 extractor implementations, then sends a checkpoint and verification result to coordinator.
- Remaining: review agent diff; update status/evidence; run integrated build after both agents finish. Rhino component execution, data-tree behavior, and visual/runtime parity remain host gates.

## Checkpoint (2026-11-26 16:42 Europe/Bucharest)

- Changed `Gh2ParticleExtractors.cs`: Particle Neighbour Count and Parent Voxel now declare Number outputs, matching the GH1 parameter wire types; their integer-valued ordinals/counts are emitted as doubles. Existing tree/list access and paths remain unchanged.
- Confirmed GH1 declarations in `Nuclei4/Particle_Extractor_NeighbourCount.cs` (`AddNumberParameter`, list access) and `Nuclei4/Point_Extractor_ParentVoxel.cs` (`AddNumberParameter`, list access). GH2 Parent Voxel uses Tree access to preserve per-branch paths already present in the port.
- Verification: `dotnet build Nuclei-v4/Nuclei4.GH2/Nuclei4.GH2.csproj -c Release -m:1 -p:BuildYakPackage=false --no-restore -p:BuildProjectReferences=false` passed, 0 errors, 8 existing NU1701 warnings. No GH2 host Process/runtime evaluation was performed.
- Status: complete for this source/build-scoped task. Coordinator review and integrated build remain; runtime output and migrated-wire behavior remain unverified without Rhino host access.

