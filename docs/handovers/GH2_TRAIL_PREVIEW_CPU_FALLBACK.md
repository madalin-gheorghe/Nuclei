# GH2 Trail Preview CPU Fallback Parity

Updated 2026-11-28 16:25 Europe/Bucharest

- Task: GH2-04 preview parity; status: verifying.
- Objective: preserve current V4 CPU trail state and clipping behavior in GH2.
- Authorization/exclusions: user's full local V4-to-GH2 request; preserve GH1 and unrelated work. No GitHub operations/commits or Rhino document changes.
- Contract/source: `Nuclei-v4/AGENTS.md`, `docs/V4_PRESERVATION_CONTRACT.md`, current `Nuclei-v4/Nuclei4/Preview_Particle_Trails_GPU.cs` and `Nuclei-v4/Nuclei4/Particle.cs`.
- Starting revision/state: `main` per `docs/ACTIVE_WORK.md`; many existing GH1/renderer/GH2 changes are present. Task-owned files: `Nuclei-v4/Nuclei4.GH2/TrailWorkflowComponents.cs`, this handover and `docs/ACTIVE_WORK.md`.
- Findings: GH1 `buildCpuTrailPreviewFrame` invokes `ParticleList.EnsureCpuStateCurrent` before reading trails and inflates clipping bounds by `Math.Max(Globals.voxelSize, 1.0)`. GH2 reads `particle.trails` directly and inflates from the maximum `parentVoxel.voxelSize`. CPU fallback can therefore use stale GPU-backed trail state and produce different viewport bounds.
- Implementation: call `ParticleList.EnsureCpuStateCurrent(particles)` before enumerating CPU trail samples; replace per-particle inflation with V4's shared-global formula. Preserve the GPU frame path and trail geometry/colors/alpha/depth behavior.
- Acceptance: source parity asserts synchronization occurs before enumeration and the exact inflation formula is used with no per-particle override; serial Release+Yak build, 41 constructors, Slime Intro restore and package integrity. Actual CPU trail frame/runtime requires RhinoCommon and remains a host check.
- Implementation and verification (2026-11-28): `BuildCpuFrame` now calls `ParticleList.EnsureCpuStateCurrent(particles)` before enumeration and inflates by `Math.Max(Globals.voxelSize, 1.0)`. Focused source-order/formula check passes; Release+Yak build passes 0 warnings/errors (`.codex-temp-gh2-reference/gh2-trail-preview-cpu-fallback-build.log`); all 41 constructors pass; Slime Intro restores 10 components/10 wires/Count=1000; installed GH2 empty/one-segment CPU trail status probe passes (`.codex-temp-gh2-reference/gh2-trail-preview-cpu-fallback-runtime.log`). Yak has 24 entries/no Rhino/GH host DLLs and embeds the matching RHP plus the fresh GH1 reference.
- Current combined package after this change: RHP/Yak SHA-256 `077BD0A173FC52B1E12BC57A7CB5EC7768ECB201AFB1C3D7B88DB1F6B3C9AE5C` / `80010400C610BDAB7EEC6446370B81B0C388EAAD00E9CFC231EBE09DA52226BA`.
- Immediate next action: compare trail preview state, clipping/framing and pixels against fresh GH1 inside Rhino once its GH2 editor is separately available; meanwhile continue independent source-parity work.
- Rollback: revert only the CPU state sync and clipping inflation changes in `TrailWorkflowComponents.cs`.
- Unresolved: runtime trail freshness, clipping/framing, same-frame visuals and timing need Rhino 9. The current Rhino windows expose the GH1 Slime Intro editor but not a GH2 editor; don't change the open GH1 document.
