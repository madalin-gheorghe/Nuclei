# GH2 Legacy Voxel Input Handover

Updated 2026-11-27 18:00 Europe/Bucharest

## Objective

Keep GH2 component inputs compatible with the V4 voxel payloads accepted by the
current GH1 components, including legacy `Voxel[,,]` arrays and wrapped goo.
Use current reviewed V4 as the behavior authority. Do not change GH1, publish,
or use Rhino UI without explicit user authorization.

## Changes made

- Added `Gh2DataAccess.GetVoxelField` and `TryResolveVoxelField`; they use the
  shared V4 `VoxelFieldAccess.TryResolve` and preserve a caller-supplied V4
  fallback voxel size.
- Routed all 20 direct GH2 voxel field reads through this helper in the slime
  and ant constructors, Solver GPU, previews, extractors, attractors, image
  mapper, mesh inclusion, selection, value and vector tools.
- Current GH2 consumers now ask for raw `object` first so wrapped/legacy values
  can reach the V4 resolver rather than being rejected by a direct `VoxelField`
  conversion.

## Evidence and limits

- Release plus local Yak build succeeded with 0 warnings/errors using cached
  offline assets. Build log: `.codex-temp-gh2-reference/gh2-legacy-voxel-resolver-yak-build.log`.
- Installed GH2 9.1 Slime Intro solution completed. Construct Voxels and Slime
  Particle Group completed, status was `Particles: 0`, solver Reset and one
  zero-particle Step advanced to iteration 1, and archive restore remained 10
  components/10 wires with saved Particle Count 1000. The headless harness now
  explicitly loads Rhino 9's GH1 `Grasshopper.dll`, required when invoking the
  shared V4 resolver. Log: `.codex-temp-gh2-reference/gh2-legacy-resolver-slime-step.log`.
- An isolated compiled C# fixture now passes for a strongly typed legacy
  `Voxel[,,]`: the shared resolver returned true with dimensions `2x3x1`,
  voxel size `2`, active count `2`, and densities `0.25,0.75`. The same fixture
  now also confirms resolution of a GH1 `GH_ObjectWrapper` and the output of
  `VoxelField.MaterializeLegacyArray()`. Build and run
  logs: `.codex-temp-gh2-reference/gh2-legacy-voxel-compiled-probe-build.log`
  and `.codex-temp-gh2-reference/gh2-legacy-voxel-compiled-probe.log`. The
  earlier PowerShell reflection fixture's false result was a harness issue.
- A brief authorized Rhino 9 check found that neither `_Grasshopper2` nor
  `Grasshopper2` is recognized as a Rhino command in the current session; GH1
  is open. Separately, the installed GH2 9.1 runtime and current Nuclei GH2 RHP
  both load successfully through `PluginServer.LoadPlugin` in the headless
  Rhino-hosted test process, with GH1 `Grasshopper.dll` loaded as well (see
  `.codex-temp-gh2-reference/gh2-legacy-resolver-slime-step.log`). This proves
  managed plugin loading in that process, not interactive Rhino command/menu
  registration or GUI side-by-side behavior. Rhino 9 was left open and the
  user's modified Rhino 8 document was not touched.
- A first Slime Intro probe without GH1 `Grasshopper.dll` loaded faulted while
  JIT-compiling `VoxelFieldAccess.TryResolve` on a GH1 goo type. This is a test
  setup limitation for the current installed environment; verify side-by-side
  plugin loading and assembly binding in Rhino.
- Latest RHP/Yak SHA-256: `1441824CCB639984A2A61BABB569FBCFDC5BC4A81CBC996E850D5A6053E49BA9` /
  `9288663A20B1643E3CBF1D55E5A2F16295EA2E67676B0D77A72CDFE0BA08BC3F`.

## Next actions

1. Verify a legacy array through actual GH2 `IDataAccess.GetItem<object>` input
   and an actual converted archive.
2. Run the existing field-consuming GH2 Process checks with legacy archive data
   and rebuild
   Yak; refresh `docs/ACTIVE_WORK.md` and this handover with exact hashes/results.
3. In a short Rhino session, determine how GH2 is installed/launched, load fresh
   GH1 and current GH2 together, and run an actual converted archive with legacy voxel data. The headless
   Slime Intro proof uses the current `VoxelField` constructor output and does
   not cover legacy arrays.

## Overall GH2 gates still open

Nonempty GPU execution and fixed-iteration parity, Rhino viewport captures and
5% performance gate, real `DocumentIO.Convert1` wire/value migration, Dendro
and mesh fallback in Rhino, and a current GH1/GH2 side-by-side host session.
See `docs/ACTIVE_WORK.md` and `docs/handovers/GH2_RHINO_VALIDATION.md`.
