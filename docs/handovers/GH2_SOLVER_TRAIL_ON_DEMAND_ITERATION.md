# GH2 Solver Trail On-Demand Iteration Handover

Updated 2026-11-28 15:17 Europe/Bucharest

- Task ID: GH2-62; status: verifying.
- Objective: match V4 trail sample indexing when particle output is first demanded during a paused GH2 solution after one or more solver steps.
- Contract/source: root and Nuclei-v4/AGENTS.md; docs/V4_PRESERVATION_CONTRACT.md; current reviewed V4 Nuclei-v4/Nuclei4/Solver_GPU.cs and Nuclei-v4/Nuclei4/Gh1GpuSolverOutputSink.cs.
- Scope: Nuclei-v4/Nuclei4.GH2/SlimeWorkflowComponents.cs, this handover and docs/ACTIVE_WORK.md. Preserve unrelated work. No GH1 source changes, GitHub operations, commits, installation or publication.

## Finding and change

- GH1 SynchronizeParticleOutputOnDemand passes Math.Max(0, iteration - 1) after its completed-step counter advances.
- GH2 passed iteration, shifting TrailFreq > 1 sampling for paused extraction.
- GH2 now passes the same V4 mapping. Active step-time output remains indexed by the pre-increment iteration in both adapters.
- The GH1 and GH2 output sinks use the same trail record rule: sample when TrailFreq <= 1 || iteration % TrailFreq == 0.

## Verification

- Source assertion comparing both caller mappings and sink frequency rule: pass.
- Release+Yak build: pass, 0 warnings/0 errors. .codex-temp-gh2-reference/gh2-nov28-trail-iteration-build.log.
- GH2 PluginServer load, all 41 component constructors: pass. .codex-temp-gh2-reference/gh2-nov28-trail-iteration-constructors.log.
- Slime Intro archive restore: pass, 10 GH2 components, 10 wires, Count=1000. .codex-temp-gh2-reference/gh2-nov28-trail-iteration-slime-archive.log.
- Yak: 24 entries, no Rhino/GH host DLLs, exact fresh GH1 embedded. RHP/Yak SHA-256 CA15B528E1E78981FF6EBB64AAB69FE398F039494B17B5DB6D833BA1C3961727 / 80E69F981FF168A937918779A89B6419086E50686A50F38875A951E03A00DABB.
- Runtime limitation: synthetic Plane creation and trail materialization require RhinoCommon native rhcommon_c; standalone probe ends with 0x8007045A. No GPU paused extraction parity is claimed.

## Next steps

1. In Rhino, run the slime definition, record a trail with TrailFreq=2, advance while particle output is disconnected or paused, then demand particle positions; compare trail samples against the fresh GH1 reference at the same completed iteration.
2. Continue the GH2 port and update docs/ACTIVE_WORK.md after each verified milestone.
3. No GitHub pull/push/publication.
