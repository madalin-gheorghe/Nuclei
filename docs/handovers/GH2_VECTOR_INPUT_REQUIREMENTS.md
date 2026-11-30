# GH2 vector input requirement parity handover

Updated 2026-11-28 18:43 Europe/Bucharest

## Objective and constraints

- Tasks GH2-11/12: match V4 required-input semantics for Define Voxel Vectors and Define Discrete Vectors.
- Current reviewed GH1 source is authoritative. Follow `AGENTS.md`, `Nuclei-v4/AGENTS.md`, `docs/V4_PRESERVATION_CONTRACT.md`, and `docs/V4_VOXEL_PREVIEW_GOLDEN_MASTER.md`.
- No GitHub operations, commits, installs or publishing. Preserve unrelated worktree changes. No Rhino UI during the user's five-minute computer window; current Rhino 9 host has GH1 Slime Intro and GH2 empty document open.
- Task-owned source: `Nuclei-v4/Nuclei4.GH2/Gh2VoxelVectorComponents.cs`. Handover and `docs/ACTIVE_WORK.md` are task-owned documentation changes.

## Status and evidence

- Status: verifying.
- GH1 `Voxel_Vectors.cs:30-34` defines Voxel Vector and Frequency with no optional flag; Frequency retains persistent default 1. GH1 `Voxel_Vectors_Discretize.cs:26-27` defines Voxel Discrete Vectors without an optional flag.
- Before this fix, GH2 used `Requirement.MayBeMissing` for Voxel Vector, Frequency and Voxel Discrete Vectors at `Gh2VoxelVectorComponents.cs:24-27,209-211`; those three ports now use `Requirement.MustExist`.
- Installed GH2 SDK docs `Grasshopper2.xml:112798-112808` say `MustExist` only calls `Process()` when an input is non-null, while `MayBeMissing` still calls Process when input coverage does not intersect data.
- Existing vector value/projection/extraction logic has matching source evidence and prior partial tests; this task only changes requiredness metadata.
- Starting revision `main` at `origin/main`; preserve all pre-existing source changes and untracked GH2 work.
- Verification after the change: serial Release+Yak build succeeds (0 errors, six existing compatibility warnings), schema/missing-input probe passes, and the existing connected vector fixture passes. See logs listed under Rollback and next action.

## Acceptance and verification

1. Change only those three GH2 input requirements to `Requirement.MustExist`; preserve Frequency's persistent default 1, port labels, Flatten modifiers, indices and IoIds.
2. Serial Release+Yak build with `SkipGrasshopperInstall=true`.
3. Installed GH2 9.1 constructor/schema inspection confirms all three requirements and Frequency default 1.
4. Run a missing-input check showing GH2 does not process these components when their required input is absent; run the existing connected vector fixture to confirm existing outputs remain unchanged.
5. Whole-canvas and connected-output comparison against GH1 remain Rhino acceptance checks; do not claim those from hostless metadata probes.
6. Record exact commands/logs and results in this file and `docs/ACTIVE_WORK.md`.

## Rollback and next action

- Rollback only the three requirement-argument edits in `Gh2VoxelVectorComponents.cs`.
- Implemented only the three requirement changes. Build command: `dotnet build Nuclei-v4/Nuclei4.GH2/Nuclei4.GH2.csproj -c Release -m:1 --no-restore -p:SkipGrasshopperInstall=true -p:BuildYakPackage=true -p:SkipGetTargetFrameworkProperties=true`; log `.codex-temp-gh2-reference/gh2-vector-required-inputs-build.log`.
- Schema and missing-input runtime check: `.codex-temp-gh2-reference/gh2-vector-required-inputs-runtime.log` reports all three `MustExist`, Frequency default 1, missing discrete input output count 0, and `VECTOR_REQUIRED_INPUTS_PASS=1`.
- Connected vector data check: `.codex-temp-gh2-reference/gh2-vector-required-inputs-connected-process.log` reports V4 projected values `1,2,0;4,5,0;7,8,0` and frequencies `2,3,4`.
- Unconnected Frequency default check: `.codex-temp-gh2-reference/gh2-vector-required-inputs-default-frequency.log` passes with Frequency unwired and outputs frequencies `1,1,1`. An initial temporary copy retained the prior explicit-frequency assertion (`2,3,4`) and failed; the corrected variant changes the expected values and passes.
- Constructors/archive/package checks: `.codex-temp-gh2-reference/gh2-vector-required-inputs-constructors.log`, `gh2-vector-required-inputs-slime-archive.log`, `gh2-vector-required-inputs-yak-integrity.log`. 41 constructors pass; Slime Intro opens 10 GH2 components/10 wires/Count=1000; Yak integrity passes with 24 entries/no host DLLs/current RHP and fresh GH1 embedded.
- Current RHP/Yak SHA-256 `1BFA5478FC387BDDF928860E3BBB967174043FB28373F04C8CD46A09F392DDDC` / `1F463F008537A734EBB1AB474EA49AD77EBAD5CD1CF638460FEDB10FF41C36D1`.
- Immediate next action: in Rhino 9 compare required-input behavior for GH1 and GH2 on these vector components, then continue the pending GH1 archive/attractor and preview checks only when the desktop is free.
- Next overall milestone action after this bounded fix: resume the pending short Rhino conversion/preview verification only when the desktop is free; do not modify the currently open GH1 or GH2 documents.

## 2026-11-28 18:22 source re-audit

- Re-read the current V4 implementation at `Nuclei-v4/Nuclei4/Voxel_Vectors_BlendAll.cs:18-138` and the GH2 port at `Nuclei-v4/Nuclei4.GH2/Gh2VoxelVectorComponents.cs:92-182`.
- Input defaults match: blend strength 0.25, range 1, iterations 1, wrap false. The algorithm stages also match: full-domain fallback for an empty active mask, packed vector initialization, active-cell iteration, three-axis neighborhood traversal and optional boundary wrap, active-neighbor filtering, vector normalization, voxel-plane projection, repeated buffer swapping, and packed-map output.
- This is a source audit, not a behavior-parity result. The focused blend fixture remains unexecuted in Rhino because `Vector3d.Unitize` requires Rhino native initialization; previously recorded hostless attempt fails at `rhcommon_c` (`0x8007045A`). No simulation parity is claimed.
- Next: run the existing focused vector-tools fixture and compare the GH1/GH2 results in Rhino when the computer is free. Retain all earlier GH1 canvas and multi-branch checks; do not mark GH2-12 complete from this source audit.

## 2026-11-28 18:34 independent review

- Independent source review found no additional host-independent mismatch. It confirmed the blend port order, nicknames, requiredness, defaults and item access; output schema; active-mask/wrap/normalization/projection/iteration semantics; and the discrete-vector input requirement, Twig access, Flatten modifier, output name and V4 unitize/string format. References: `Voxel_Vectors_BlendAll.cs:19-139`, `Voxel_Vectors_Discretize.cs:26-62`, `Gh2VoxelVectorComponents.cs:93-235`.
- The previously recorded hostless vector-tools fixture still fails at Rhino-native `Vector3d.Unitize` (`rhcommon_c`, `0x8007045A`); this independent source review does not establish runtime behavior parity. The shortest decisive Rhino case remains a populated 3x2x1 field with an edge-wrap case plus nested discrete vectors, comparing extracted vectors, settings text and tree path.

## 2026-11-28 18:38 Boolean default cross-check

- Reran `.codex-temp-gh2-reference/test_gh2_settings_components.ps1` against the current installed GH2 RHP. Its no-input `Gh2VoxelSettingsWrap` fixture completes with `WrapSettings False` (`.codex-temp-gh2-reference/gh2-settings-components-headless-current.log`), showing the effective `GetItem(out bool)` fallback is false when no persistent value exists.
- A direct current-plugin schema check then exposed the exact saved-default mismatch in `Gh2VoxelVectorsBlend`: GH1 has persistent `false`, but the GH2 `Wrap Blend` input's persistent data is empty. Baseline log `.codex-temp-gh2-reference/gh2-vector-blend-schema-current-rerun.log` records the other four ports and their values before failing on this missing false value. The first harness invocation had a PowerShell interpolation parse error (`gh2-vector-blend-schema-current.log`); it was corrected and rerun, revealing the actual mismatch.
- Bounded fix: set `false` as persistent data on the GH2 Wrap Blend Boolean parameter. Rebuild and rerun the same current-plugin schema check. This does not execute `Gh2VoxelVectorsBlend.Blend`; the focused blend test remains Rhino-gated at native `Vector3d.Unitize`.

## 2026-11-28 18:43 Wrap Blend persistent default fix

- Added `wrap.Set(new[] { false })` to `Gh2VoxelVectorsBlend.AddInputs`, matching GH1's `AddBooleanParameter(..., false)` saved default.
- Baseline direct schema check failed as expected with Wrap Blend persistent data `<empty>` (`.codex-temp-gh2-reference/gh2-vector-blend-schema-current-rerun.log`). After the change, the current RHP schema check passes: inputs `voxels`, `blendStrength`, `range`, `iterations`, `wrap`; defaults `<empty>`, `0.25`, `1`, `1`, `False`; all item access; output short name `voxels`. Log `.codex-temp-gh2-reference/gh2-vector-blend-schema-fixed.log`. The first harness attempt had a PowerShell interpolation parser error; corrected script is `.codex-temp-gh2-reference/test_gh2_vector_blend_schema.ps1`.
- Serial Release+Yak build passed 0 warnings/0 errors (`.codex-temp-gh2-reference/gh2-vector-blend-false-default-build.log`). Fresh verification: all 41 exported component constructors pass; Slime Intro restores 10 GH2 components, 10 wires, Count=1000, and 49 port short names; Yak integrity passes with 24 entries, zero Rhino/GH host assemblies, the current RHP, and exact GH1 reference embedded. Logs: `.codex-temp-gh2-reference/gh2-vector-blend-false-default-constructors.log`, `gh2-vector-blend-false-default-slime-archive.log`, `gh2-vector-blend-false-default-yak-integrity.log`.
- Current RHP/Yak SHA-256: `3DFF5F71B2A70A5D14E8258B1C2645F08190C065B6D5075E8019A889806DFF4A` / `07CC3D0DF3C8E3E542B937B676E548EB5BFD50E2724FB91FFE4C580741AEEDFE`.
- This fixes the port's persistent default. It does not execute the blend kernel; actual vector output, edge wrapping and canvas parity remain Rhino acceptance checks.
