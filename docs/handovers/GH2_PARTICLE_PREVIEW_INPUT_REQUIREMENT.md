# GH2 Particle Preview input requirement handover

Updated 2026-11-28 17:02 Europe/Bucharest

## Objective and constraints

- Task GH2-04: match the GH1 Particle Preview requiredness contract for its Particle input while keeping optional Point Size behavior/default intact.
- Current reviewed GH1 is authoritative. Follow `AGENTS.md`, `Nuclei-v4/AGENTS.md`, `docs/V4_PRESERVATION_CONTRACT.md`, and `docs/V4_VOXEL_PREVIEW_GOLDEN_MASTER.md`.
- No GitHub operations, commits, installs or publication. Preserve all unrelated worktree changes. The user had a five-minute desktop-use window; current Rhino 9 shows GH1 Slime Intro and GH2 empty document, so no further UI actions until clear.
- Task-owned source: `Nuclei-v4/Nuclei4.GH2/Gh2ParticlePreviewComponent.cs`. Handover and ACTIVE_WORK are task-owned documentation changes.

## Status and evidence

- Status: verifying.
- GH1 `Preview_Particle.cs:28-31` declares `Particles` required and sets only Point Size input 1 to optional, with default 2.
- GH2 `Gh2ParticlePreviewComponent.cs:35-36` currently declares Particle Group and Point Size both `Requirement.MayBeMissing`; point-size default is 2.
- GH2 SDK XML `Grasshopper2.xml:112798-112808` documents `MustExist` as only calling `Process()` when the input is non-null. GH2 `Process` currently clears its cached frame when `particles == null`; a required port may skip `Process` when the particle group is missing, matching GH1's required-input scheduling but potentially leaving prior preview state. Confirm no state-cleanup regression using source/lifecycle checks before acceptance.
- GH1 `SolveInstance` attempts `DA.GetData` and unregisters its preview only when Hidden or when a GPU frame/cache path says so. Missing-input lifecycle needs Rhino comparison; do not claim preview parity from schema alone.

## Acceptance and verification

1. Set only Particle Group input to `Requirement.MustExist`; keep Point Size as `MayBeMissing`, default 2, port labels and IoId unchanged.
2. Build serial Release+Yak with `SkipGrasshopperInstall=true`.
3. Run installed GH2 9.1 schema and constructor checks to confirm Particle Group=MustExist, Point Size=MayBeMissing/default 2, all 41 components load.
4. Inspect solution lifecycle with absent input and confirm required scheduling does not cause an unexpected fault or frame invalidation mismatch; record Rhino-only limitations.
5. Leave actual render comparison, stale-frame behavior, camera and performance to the short Rhino viewport check.

## Rollback and next action

- Rollback only the Particle Group `Requirement` argument edit in `Gh2ParticlePreviewComponent.cs`.
- Changed only Particle Group input to `Requirement.MustExist`.
- Serial Release+Yak build passes with 0 errors and six existing compatibility warnings; log `.codex-temp-gh2-reference/gh2-particle-preview-required-input-build.log`.
- Runtime schema reports Particle Group=`MustExist`, Point Size=`MayBeMissing` default `2`, and DisplayCapable=True; log `.codex-temp-gh2-reference/gh2-particle-preview-required-input-runtime.log`.
- All 41 constructors pass; Slime Intro restores 10 GH2 components, 10 wires and Count=1000; log files `.codex-temp-gh2-reference/gh2-particle-preview-required-input-constructors.log` and `gh2-particle-preview-required-input-slime-archive.log`.
- Yak integrity passes: 24 entries, no Rhino/GH host DLLs, current RHP and fresh GH1 reference embedded; log `.codex-temp-gh2-reference/gh2-particle-preview-required-input-yak-integrity.log`.
- Current RHP/Yak SHA-256 `ACCD84B202910CD43E3575000F1708B6F2C414E250BE49E759BF99F0530E69A7` / `546BEF2B8120C037CC02A742ACB929372ECCCC447318C7C2CC3E4677B1D77F7F`.
- Immediate next action: verify missing-input stale-frame behavior against GH1 in a short Rhino session, then complete the remaining particle/voxel/trail viewport parity and timing gates. Current test windows remain open; do not alter them.
- No Rhino UI is used during this bounded code step; the existing GH1/GH2 test documents must remain untouched.
