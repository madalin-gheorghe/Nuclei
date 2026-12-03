# Nuclei V4 Grasshopper 2 Adapter

This is a separate Rhino 9 Windows `.rhp` plugin, generated from McNeel's
official `Grasshopper2 PlugIn (WIP)` template (`Rhino.Templates` 9.0.1). The
project targets `net8.0-windows` and the installed Rhino 9 / Grasshopper2 SDK
version `9.0.26300.9401`.

The adapter references the existing V4 Core, GPU abstractions, D3D11 compute,
display abstractions and D3D11 display projects. For the initial workflow it
also references the V4 `Nuclei4` assembly for its domain model and internal
packing/seeding helpers. In the current Rhino 9.1 desktop session, the GH1
`01_Slime Intro` editor and a GH2 editor are open side by side. This verifies
host coexistence in that session, but the GH2 document is empty, its Nuclei
palette shows only three groups, and the loaded adapter path is not confirmed.
It is not the isolated-session check. The current Release RHP is accepted by
installed GH2 9.1 `PluginServer.LoadPlugin` and restores the Slime Intro archive
in headless checks; a headless probe also loads it with the fresh GH1 assembly.
The GH2 adapter has its own output sink and component IDs. GH1's `Nuclei4.gha`,
IDs, saved definitions and behavior remain the compatibility source.
Port code labels have been aligned to GH1 short nicknames across the hostless
audit (42 registered migration rules: 40 components plus 2 custom parameters;
zero short-port-label mismatches); canvas label
rendering still needs an in-Rhino check.

## Milestone status

| Milestone | Status |
| --- | --- |
| 1. GH2 project and Rhino 9 Windows build | Current adapter and local Windows Yak package build; installed GH2 9.1 headless runtime loads the current RHP. GH1 and GH2 editors are visibly open side by side, but the GH2 RHP path/version and isolated-session loading beside the fresh GH1 reference remain unverified. |
| 2. Construct Voxels → Slime Particle Group → Solver GPU → Particle Positions | The Slime Intro archive reopens with 10 components and 10 wires. A headless zero-particle check verifies one Step advances once; saved default count is 1,000. In-Rhino execution and fixed-iteration particle/density comparison remain pending. Other component families compile; see the inventory below. |
| 3. Independent GPU session lifecycle | Per-component sessions, GPU serialization, Reset/Step/Run/Pause, V4 settings, detach cleanup and connection-aware readback compile. Headless checks verify separate sessions, Step, Run limit and Pause. Reset while running, cancellation, demand-only extraction and GPU-resident preview behavior remain runtime checks. |
| 4. V4 viewport parity | Particle, voxel and trail previews request V4 shared GPU frames and use existing D3D renderers through GH2 `DisplayFaces`; CPU fallbacks remain available. Rhino capture comparison, trails on/off checks and the 5% synchronized frame-time gate remain pending. |
| 5. Remaining workflows, migration, local Windows Yak package | Remaining component families and 40 GH1 component migration rules are in the adapter; two extra rules convert custom Particle and ParticleGroup parameters to GH2 Generic Parameters. Direct rule checks preserve names, descriptions, access/modifiers, payloads and branch paths. The local Yak package embeds the fresh GH1 reference. The GH2 solver has a backend-neutral session contract with a Direct3D11 implementation; Metal remains unavailable. Direct Union/Intersection migration preserves saved port nicknames and merge mode across 18 test cases. Full GH1 archive wire reconnection, Rhino-host conversion, and Dendro/mesh fallback execution remain unverified. |

## Slime intro definition

Open `Examples/Nuclei4_Slime_Intro.ghz` after loading the current locally built
`Nuclei4.GH2.rhp` from `bin/Release/net8.0-windows/`. The definition includes Construct Voxels, Slime Particle
Group, Solver GPU, Particle Positions, voxel/particle/trail previews, and the
three basic settings nodes. Particle Count is set to 1000 in this definition;
Run and Step are off so opening it does not start simulation automatically.
Set `Run` true to simulate continuously, or pulse `Step` for one iteration.
The graph has been saved and reopened through the installed GH2 document API. A
headless zero-count probe verified a single Step; default-count Rhino GPU
execution and viewport appearance remain unverified. This is
the starter slime workflow, not the complete Nuclei V4 component suite; the
remaining V4 tools are still being ported in workflow order.

## GH1 comparison reference

The exact current V4 project graph was built as Release for `net7.0-windows`
with Grasshopper installation disabled. Its comparison artifact is kept
locally at
`C:\Nuclei\.codex-temp-gh2-reference\gh1-current\bin\Release\net7.0-windows\Nuclei4.gha`.
The assembly identity is `Nuclei4, Version=4.2.0.0`; SHA-256 is
`1BD798A5E1E5A364FEB383E6298892E95B9F92F4E72A69501CAE798D08EDBFD2`. The
Release build compiled all referenced V4 projects and both GH1 target
frameworks; it passed with 7 warnings and 0 errors using
`SkipGetTargetFrameworkProperties=true` to bypass the current MSBuild
framework-discovery failure. The local Yak package embeds this exact GH1
assembly. Historical pre-nickname-fix hashes (2026-11-27 19:18 Europe/Bucharest): RHP
`F413B915216AE929CCE6FAD16F6A5306EDF2ECC30B79F883C818B9E713BC7909`; Yak
`F37922359931AD824CA67DBD3FEC48926853594AC325A8593685DA9530A3562C`.
See `docs/ACTIVE_WORK.md` for build and verification logs. After the dynamic
port nickname fix, current artifact hashes (2026-11-27 19:42 Europe/Bucharest):
RHP `5C0D731FDFE936CB534F112868AFAB66FD45DD8CE00793A4DEB8A19DC7F63028`; Yak
`FE3B0E78B9EA8ABFF2E19542218DDACCF44D2D4703356EE04BC7AA58FCCA77D1`.

## Build

### Native component icons

All 41 component artworks (42 mapped types, including the legacy Positions alias)
are embedded native GH2 vectors. The loader caches vector objects and no longer
converts GH1 PNGs for component icons. The approved palette, reflections, rounded
point markers and line widths are retained; component identities and parameters
are unchanged.

`Icons/Components/manifest.json` records the approved assets, resource names and
SHA-256 hashes. New artwork follows the [icon design system](../../docs/GH2_ICON_DESIGN_SYSTEM.md)
and the shared sources/tokens under `design/nuclei-icons/`. Use
`tools/Nuclei.IconDesignSystem/Build-Icon.ps1` from the repository root to preserve
the native pale-pink blend. The regular Windows build validates approved asset
hashes, source style and component coverage before compiling. Original GH1
artwork and historical review interfaces remain available separately.

### Planar preview layers

2D previews are composed in a fixed order: voxel fields and their overlays,
then particle trails, then particles. Their component insertion order no longer
decides which preview covers another. The planar conduit respects document
preview visibility and selection-only mode. GPU dimensions identify planar
frames; CPU fallbacks join the ordered pass when a planar voxel background is
present. Three-dimensional previews retain the existing component drawing path.
Simulation positions, voxel values and definition wiring are unaffected.

### Shared runtime installation

Install the entire matching build folder, including `Nuclei4.dll`, Core,
Display and GPU runtime DLLs. Close Rhino before replacing an installation.
Old Nuclei4 DLLs in Grasshopper's `Libraries` root or `Libraries/Nuclei4`
can otherwise win Rhino's dependency resolution, even when the adapter was
loaded from the correct folder. GH1 and GH2 must use matching shared Nuclei4
runtime versions; replacing only the RHP does not upgrade these competing copies.
Keep backups when aligning an existing GH1 installation; do not modify definitions.

The adapter now pins its matching local shared libraries at module startup.
It also pins the bundled SharpGen and Vortice GPU dependencies, so a fresh GH2
session can reset the solver without opening GH1 first. Keep all seven third-party
GPU DLLs in the installation folder; the build/package validator checks their
presence and assembly versions as well as the shared Nuclei DLLs.
Missing files, mixed bundle versions, and incompatible libraries already loaded
in its load context produce an installation-specific error with repair/restart
instructions before the solver is used. It does not silently overwrite another
installation or reload assemblies inside a running Rhino process.
The build/package step also rejects missing or version-mismatched Nuclei runtime
files. These safeguards apply to newly built packages; previously distributed
packages do not acquire them automatically. They prevent this known mixed-version
binding failure, not every possible installation or GPU failure.

Regression coverage: `tools/Nuclei.Gh2Validation/CheckRuntimeBootstrap.ps1`
exercises a clean bundle, both old/new load orders, a mixed bundle and a missing
dependency. Real Rhino checks additionally run the reviewed examples on disposable
copies. Publication and release installation remain separate steps.

From the repository root on Windows, with the .NET SDK selected by
`global.json` and access to the project’s NuGet dependencies:

```powershell
dotnet build Nuclei-v4/Nuclei4.GH2/Nuclei4.GH2.csproj -c Release -m:1 -p:SkipGrasshopperInstall=true -p:BuildYakPackage=false
```

The `.rhp` is written under `bin/Release/net8.0-windows/`. The GH2 project
build disables Yak packaging by default. To build a local Windows package,
pass `-p:BuildYakPackage=true`; the output is
`bin/Release/net8.0-windows/nuclei4.gh2-4.2.0-rh9_0-win.yak`.
Use the local `Nuclei-v4/Nuclei4.GH2/.vscode` launch settings for development,
or set `RHINO_PACKAGE_DIRS` to an isolated test package directory. Do not install
the adapter into the user's normal Rhino package folders during verification.

The official GH2 template is currently labeled WIP. The local Windows Yak
package build is verified. Full migrated graph execution and saved values,
output parity, preview parity, cancellation and Dendro/fallback behavior remain
open.

Installed GH2 9.1 headless coverage loads the current RHP and constructs all 41
exported component classes; 42 GH1 migration rules are harvested and registered
(40 component rules and 2 custom parameter rules). Direct custom parameter probes
preserve sample values and paths, but full Rhino-host archive conversion and wire
reconnection remain unverified. This does not verify palette visibility or
Rhino-host execution of every component.

Headless GH2 9.1 solution checks also execute the Iterations, Death, Division,
Population, Voxel Slime, Voxel Wrap, Voxel Ant and Species Interaction settings
components. Their defaults and representative settings tokens match the V4
contract; GPU simulation parity remains a separate check.

The GH2 Slime Particle Group now emits the V4 `Particles: N` remark. The
installed GH2 9.1 zero-particle solution reports `Particles: 0`; the saved
Slime Intro definition still contains Particle Count 1,000 and its one-step
lifecycle check passes. Nonempty seeding and count display remain Rhino checks.

Construct Voxels also reports the V4 `Voxels: N` remark. The installed GH2
solution displays `Voxels: 10000` at defaults and `Voxels: 24` for a custom
3x2x4 field; its full-grid display box data remains correct.

Voxel Union and Intersection also display the selected V4 merge rule. The
installed GH2 9.1 solution probe confirms the default `Average` remark while
checking Union, Intersection and Difference output coverage.

Particle Trail Preview now reports the V4 state text. The installed GH2 9.1
solution probe verifies `No trail` for an empty ParticleList and `1 CPU
segments` for a synthetic trail. The live GPU sample-count status and viewport
rendering still require Rhino.

Voxel Preview now emits the V4 formatted normalized range, such as `0 to 1`.
Its Process probe reached the CPU fallback but could not construct RhinoCommon's
PointCloud without an initialized Rhino host, so this status remains unverified
in a completed solution.

GH2 voxel inputs now route raw values through V4's `VoxelFieldAccess.TryResolve`
to support legacy/wrapped voxel arrays. Current VoxelField-based Slime Intro
Reset+Step passes with the GH1 assembly loaded in the probe. A compiled fixture
confirms raw and GH1-wrapped legacy arrays, plus
`VoxelField.MaterializeLegacyArray()`, preserving dimensions, voxel size, active
mask and values. Actual GH2 input wiring still needs verification. See
`docs/handovers/GH2_LEGACY_VOXEL_INPUTS.md`.

The current solver advances one synchronous GPU iteration per solution while
Run or Step is true. It requests voxel and particle readback when corresponding
outputs are connected, and traverses downstream connections so preview-only
consumers can use shared GPU frames. Run schedules subsequent GH2
solutions, Pause stops the loop, Reset recreates the session, and each solver
serializes access through a shared GPU semaphore. Cancellation is checked
around synchronous GPU steps, and document detachment disposes the session.
Continuous Run uses a completion-checked UI timer rather than Rhino's Idle
event, so canvas panning does not have to finish before the next solution can
start. UI dispatch happens outside the continuation lock; stale requests are
discarded when a newer solution or document change takes ownership. The timer
stops on Pause, completion, cancellation or detachment. Native timing and control
regressions are in `tools/Nuclei.Gh2Validation/gh2_pan_probe.py` and
`gh2_async_lifecycle.py`.
Some lifecycle paths and graph-connected readback behavior still need Rhino
runtime verification; headless tests currently cover Step, Run limits, Pause
and isolation of two solver instances.

Latest combined adapter build and local Yak package (2026-11-27 12:30
Europe/Bucharest): Release build passed with 0 warnings/errors using cached
offline assets, after moving the shared volume-mesh result contract to Display
Abstractions and rebuilding the full V4 GH1/shared-library graph. That GH1 build
completed with 0 errors and 161 existing warnings; the GH2 build had 0 warnings
and errors. D3D11 remains selected; Metal reports unavailable until implemented.
The RHP SHA-256 is
`6A813C1A32B4350163D9ACED90616A29C6B23C7DCA34F96FB311325867C575C7`; the Yak
SHA-256 is `8088E73FEBE5BA53E0F5072E29EE754430EEA6AED718E108856F2643F73A13F1`.
The package embeds the freshly built GH1 comparison assembly (`Nuclei4.gha`
SHA-256 `517FBF0095274A7B60AD2819A0240318EFAC68200890BC8EF94D960F04F6A47F`).
Installed GH2 9.1 headless plugin loading and Slime Intro archive restore pass
(10 components, 10 wires, 1,000 particles). A zero-particle headless smoke test
confirms Reset and one Step; nonzero particle seeding requires Rhino's native
runtime. This package is local and has not been installed or published. Live
simulation, renderer transitions and Rhino viewport parity remain pending.

The basic slime starter graph now includes Voxel Preview, Particle Preview, Particle
Trail Settings, Particle Trail Preview, Voxel Settings Slime and Voxel Wrap
Settings. Send the settings nodes to Solver GPU's `settings` input; connect
Solver GPU's particle output to Particle Preview and Particle Trail Preview,
and its voxel output to Voxel Preview. Set Particle Count above zero and use Run
or Step to advance the solver. The previews use V4 D3D11 renderers when GPU
frames are available, with CPU fallbacks. Check the labels and rendered result
in a short Rhino 9 session before claiming visual parity.

The Voxel Preview also reuses V4 static obstacle and food geometry helpers. Rhino display-pass ordering remains unverified.

The voxel value slice includes Define Voxel Values and Extract Voxel Values.
Authoring accepts one scalar value, one value per active voxel, one per grid
cell, or a row-shaped tree. Extraction returns active voxels in V4 order and
synchronizes solver-owned dynamic fields before reading. The Type inputs use
V4 field indices, including 13 for ant food.
Installed GH2 9.1 headless solution checks execute both components on full and
sparse fields; authored/extracted values and active ordering match the fixtures.
Voxel Values Blend also runs through the GH2 solution and matches the current
GH1 blend helpers on a fixed planar field and iteration schedule.

Extract Voxel Positions enumerates active voxel centers in V4 flat-index order.
Extract Voxel Bounding Box reports the full design grid extent from the world
origin, independent of which voxels are active.

Voxel Selection Intersection and Voxel Selection Union use variable GH2 input
ports plus a `Mode` input (Average=0 by default, Minimum=1, Maximum=2). Voxel
Selection Difference retains the V4 V1-minus-V2 active-mask behavior and passes
V1 through with a warning when grid dimensions differ. Union, Intersection and
Difference also execute in installed GH2 9.1 headless solutions on sparse fields
and return the expected active flat indices.

Define Voxel Vectors and Extract Voxel Vector preserve V4 vector projection,
frequency maps and active voxel ordering. Voxel Vectors Blend preserves V4
neighbor normalization, active masks, range, wrapping and planar projection.
Define Discrete Vectors emits V4 `DiscreteVectors` settings strings.

Point, Curve and Mesh Attractor components select voxel cells in the normalized
distance band, support inversion, and group centers, distances and indices by
closest attractor. Thin bands use the V4 neighboring-cell rule. Geometry distance
selection still needs in-Rhino checks.

Voxel Inclusion in Mesh tests active voxel centers with the V4 strict
point-in-mesh tolerance, returns the first matching mesh owner, and supports
inversion. Its geometry evaluation still needs an in-Rhino check.
