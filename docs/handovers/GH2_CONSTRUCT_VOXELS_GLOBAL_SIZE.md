# GH2-02/49 Construct Voxels Global Size Handover

Updated 2026-11-28 17:21 Europe/Bucharest

## Goal, authorization and scope

Port GH1 V4 `Construct Voxels`' shared `Globals.voxelSize` side effect to GH2 without changing V4 behavior. GH1 assigns the raw input to `Globals.voxelSize` before normalizing invalid size values for grid creation. Preserve that ordering and behavior. This is a local implementation; no GitHub actions, commits, publication, or GH1 edits.

## Bounded task and ownership

- Task: GH2-02/49, shared voxel size parity.
- Status: complete (bounded hostless parity fix).
- Owner: `Nuclei-v4/Nuclei4.GH2/SlimeWorkflowComponents.cs`; focused ignored check `.codex-temp-gh2-reference/test_gh2_construct_voxels_process.ps1`; `docs/ACTIVE_WORK.md` and this handover.
- Exclusions: GH1 source, shared-global architecture, GPU packing/seeding, saved definitions and preview renderers.
- Starting revision: `main` at `origin/main` (previously recorded in `docs/ACTIVE_WORK.md`). The initial provenance of current worktree changes was not captured; preserve all unrelated GH1/V4/GH2 edits.
- Baseline backup: no separate copy; rollback only the single GH2 assignment introduced by this task.

## Finding and expected behavior

GH1 sets `Globals.voxelSize = voxelSize` at `Nuclei-v4/Nuclei4/Voxel_Constructor.cs:91`, before clamping a non-positive local `voxelSize` to `1.0` at line 96. GH2 `ConstructVoxels.Process` in `SlimeWorkflowComponents.cs` normalizes its local `s` but never updates the global. This affects downstream shared-V4 helpers and GH2 particle/trail clipping. The custom 2.5 voxel-size process fixture already passes its grid and bounds checks but did not assert the global value.

Expected GH2 sequence: after reading `s`, assign the raw `s` to `Globals.voxelSize`, then retain the existing `s > 0 ? s : 1` grid normalization. Thus defaults set 1, custom 2.5 sets 2.5, and invalid non-positive input preserves GH1's raw global side effect while using 1 for the grid. The focused regression fixture was expanded and run against the pre-fix build: default passed at 1, while the 2.5 custom grid left the global at 1. The failure is captured in `.codex-temp-gh2-reference/gh2-construct-voxels-global-size-baseline.log`.

## Implementation and verification

Added `Globals.voxelSize = s` directly after reading GH2 inputs and before retaining the existing positive-size normalization. The raw invalid input behavior matches GH1.

1. Defaults produce a 100×100×1 field at size 1, `Globals.voxelSize == 1`, and the existing `Voxels: 10000` message.
2. Size 2.5 produces the existing 3×2×4 field, 24 active voxels, matching bounds, and `Globals.voxelSize == 2.5`.
3. Size 0 produces a size-1 field and `Globals.voxelSize == 0`, matching GH1's assignment-before-normalization behavior.
4. Existing one-Construct-Voxels-per-document and display bounds checks remain passing.
5. Serial Release+Yak build, all 41 constructors, Slime Intro archive (10 components/10 wires/Count=1000), and Yak integrity (24 entries, no host assemblies, current RHP and exact fresh GH1 reference) pass.

Exact checks and logs:

- `pwsh -NoProfile -ExecutionPolicy Bypass -File .codex-temp-gh2-reference/test_gh2_construct_voxels_process.ps1` — pass; `.codex-temp-gh2-reference/gh2-construct-voxels-global-size-runtime.log`.
- Baseline regression before the source change fails as expected with custom `GRID=3,2,4,2.5,24 GLOBAL_SIZE=1`; `.codex-temp-gh2-reference/gh2-construct-voxels-global-size-baseline.log`.
- Release+Yak build: `.codex-temp-gh2-reference/gh2-construct-voxels-global-size-build.log`, 0 warnings/0 errors.
- Constructors/archive/Yak logs: `.codex-temp-gh2-reference/gh2-construct-voxels-global-size-constructors.log`, `gh2-construct-voxels-global-size-slime-archive.log`, and `gh2-construct-voxels-global-size-yak-integrity.log`.
- RHP SHA-256: `A42760CB7BD9B4B77F602E4F78770D071CFB178F56AD6A85090ED99E38D840C9`; Yak SHA-256: `3E68F116FD7CD31E8CD522F7D4BBBE5B70E6F14F6510C648EB93215665111B29`.

Before build, record exact command and log path here and in `docs/ACTIVE_WORK.md`. Build command:

```powershell
dotnet build Nuclei-v4/Nuclei4.GH2/Nuclei4.GH2.csproj -c Release -m:1 --no-restore -p:ProjectAssetsFile=C:\Nuclei\.codex-temp-gh2-reference\obj\project.assets.json -p:BuildProjectReferences=false -p:BuildYakPackage=true
```

Build log: `.codex-temp-gh2-reference/gh2-construct-voxels-global-size-build.log`.

## Verification limitations and next work

No Rhino command or document has been changed for this task. Hostless behavior tests prove the shared static value after component processing; they do not establish the rendered particle/trail clip bounds in Rhino. Continue GH2-04 same-frame preview/performance checks and GH2-31 full-document archive conversion as listed in `docs/ACTIVE_WORK.md`. The GH2 planar CPU preview static-cache mismatch is separately recorded in `docs/handovers/GH2_PLANAR_CPU_PREVIEW.md`.
