# GH2 Rhino Acceptance Session

Updated 2026-11-28 16:05 Europe/Bucharest

## Goal

Use an initialized Rhino 9 host for checks that fail in hostless processes at
RhinoCommon native initialization. Keep each desktop session short and do not
open or modify the user's existing Rhino 8 `knot.3dm` document.

## Current local artifacts

- Fresh GH1 reference: `.codex-temp-gh2-reference/gh1-current/bin/Release/net7.0-windows/Nuclei4.gha`.
- GH2 plug-in: `Nuclei-v4/Nuclei4.GH2/bin/Release/net8.0-windows/Nuclei4.GH2.rhp`.
- GH2 local package: `Nuclei-v4/Nuclei4.GH2/bin/Release/net8.0-windows/nuclei4.gh2-4.2.0-rh9_0-win.yak`.
- GH1 starter: `Nuclei Definitions/v4/01_Slime Intro.gh`.
- GH2 starter: `Nuclei-v4/Nuclei4.GH2/Examples/Nuclei4_Slime_Intro.ghz`.
- Current artifact/reference hashes and hostless evidence: `docs/ACTIVE_WORK.md` and `Nuclei-v4/Nuclei4.GH2/README.md`.
- Latest local Release/Yak refresh (2026-11-27 20:08): RHP `5C0D731FDFE936CB534F112868AFAB66FD45DD8CE00793A4DEB8A19DC7F63028`, Yak `839BC72D9B99014D758FFCE832F4391EE0C4C2DE5474D5829E824774D6291DCE`; embedded GH1 exactly matches the fresh reference. Build succeeded 0/0 against existing referenced binaries; no Rhino interaction since this refresh.
- Rechecked after refresh (2026-11-27 20:09): current plugin loads in installed GH2 9.1; 41/41 component constructors pass. Current `.ghz` Slime Intro opens with 10 components/10 wires/Count=1000. Logs: `.codex-temp-gh2-reference/gh2-current-constructors-after-refresh.log`, `.codex-temp-gh2-reference/gh2-current-slime-intro-after-refresh.log`. This does not exercise a GPU solution, viewport, or GH1 archive conversion.
- Current GH2 RHP/Yak SHA-256: `1441824CCB639984A2A61BABB569FBCFDC5BC4A81CBC996E850D5A6053E49BA9` / `9288663A20B1643E3CBF1D55E5A2F16295EA2E67676B0D77A72CDFE0BA08BC3F`.
- Short Rhino 9 check on 2026-11-27 18:00: the GH1 `01_Slime Intro` definition
  opened and solved in the active GH1 canvas. Rhino's Tools > Grasshopper
  Plug-in List reports its dependency as `Nuclei4 by Madalin Gheorghe`.
  `_Grasshopper2` and `Grasshopper2` returned Unknown command, and no GH2 canvas
  was opened. The installed GH2 runtime and Nuclei RHP do load together through
  headless `PluginServer.LoadPlugin` with GH1 loaded; interactive launch and
  display parity are still unverified. The test graph was not saved and the
  existing Rhino 8 document was not opened or changed.
- The current GH2 Slime Particle Group now emits V4's `Particles: N` remark;
  zero-particle headless output is verified as `Particles: 0`.
- Short desktop check attempt (2026-11-28 16:08): Rhino inventory showed GH2
  empty and the GH1 Slime Intro editor open, but the captured Rhino window could
  not be activated by the CUA tool. No UI input was sent and no document changed.
  Retry in a short session after the Rhino window is targetable; no visual or
  multi-branch result is established.
- Its current input contract now matches a fresh GH1 constructor audit: Voxel
  Field and Count through Wander are required; Initial Particle Positions and
  Colour are optional; numeric persistent defaults and saved V4 Colour
  `ARGB(125,220,255,0)` match. The combined audit and current build evidence,
  constructor/archive logs and artifact hashes are recorded in
  `docs/ACTIVE_WORK.md` (2026-11-28 15:51). Nonempty seeding/status and viewport
  parity still require the initialized Rhino host.
- Construct Voxels reports its V4 `Voxels: N` remark, and Union/Intersection
  report the selected merge rule (`Average` verified). These status checks do
  not replace live Rhino viewport validation.
- Particle Trail Preview reports `No trail` for an empty list and `1 CPU
  segments` for a synthetic CPU trail in an installed GH2 9.1 headless solution.
  GPU sample-count display and actual viewport behavior remain open.
- Voxel Preview now emits the normalized domain range, matching V4 formatting.
  The installed-GH2 headless attempt faulted in RhinoCommon `PointCloud`
  construction (`rhcommon_c`, `0x8007045A`), so confirm this remark and preview
  rendering in the initialized Rhino session.
- GH2 field inputs now use the shared V4 resolver for current, wrapped and
  legacy payloads. Current VoxelField Reset+Step passed after explicitly
  loading the GH1 assembly; legacy `Voxel[,,]` conversion remains under focused
  investigation in `docs/handovers/GH2_LEGACY_VOXEL_INPUTS.md`.

## Session A: isolated load and starter workflow

1. Use the existing Rhino 9 process or a separate profile. Keep the open Rhino 8 document untouched.
   Determine the GH2 launch route from Rhino 9's Plug-in Manager / installed
   plugin registration; command lookup alone did not start it.
2. Load the fresh GH1 reference and current GH2 RHP side by side; verify both
   plug-ins appear and can coexist without assembly-load errors.
3. Open working copies of both starter definitions. Check the GH2 graph has
   10 components, 10 wires, Particle Count 1,000, and Run/Step off before
   solving.
4. For a fixed comparison, set the V4 solver iteration limit to 1 and solve the
   GH1 graph once; set GH2 Maximum Iterations to 1, Run=false, Reset once, then
   pulse Step. Confirm both graphs reach iteration 1 with nonempty particles
   and updated voxel density. Compare positions and density at that same frame.
5. Exercise Reset while Run is active, Pause, and two independent GH2 documents
   only if time remains; record actual behavior, not just the displayed status.

## Session B: preview parity and geometry workflows

1. Choose one saved GH1 3D slime graph and an equivalent GH2 graph. Use the same
   frame, camera, viewport mode, size, preview settings and trail setting.
2. Capture voxel, particle and trail previews with trails both off and on.
   Record deviations against the current V4 implementation and approved
   captures; do not tune render settings to hide a mismatch.
3. Repeat synchronized median frame-time measurements and enforce the V4
   5-percent regression limit.
4. Run curve and mesh attractors, mesh inclusion, ant seeding/dynamic
   population, then volume export. Exercise Dendro and the mesh fallback
   separately if a compatible Dendro plug-in is available; do not claim the
   Dendro route verified when it is absent.

## Session C: saved GH1 archive conversion

Open working copies via the real GH2 migration route and inspect converted
source/target endpoints and persistent values for Slime Intro, Solver GPU,
2/3/4-input Union and Intersection, Slime Voxel Settings and Image Mapper.
Verify variable-port order and Tree access. The current coverage scan proves
40 registered rules cover 211 component instances in 18 archives, but does not
prove document-level conversion. Check any unsupported parameter/object as
visible placeholders and record exact behavior.

## Do not mark complete until

- A current RHP/GH1 pair has been loaded together in Rhino 9.
- Nonempty simulation and fixed-iteration particle/density parity are measured.
- GH1 conversion retains wires and saved data, including variable ports.
- Same-frame preview images and synchronized median timings pass the V4 gate.
- Rhino geometry workflows and available Dendro/fallback routes are exercised.
- Logs, captures, artifact hashes and limitations are appended to
  `docs/ACTIVE_WORK.md` and this handover.
