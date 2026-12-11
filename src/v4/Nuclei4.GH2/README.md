# Nuclei V4 Grasshopper 2 Adapter

This is a separate Rhino 9 Windows `.rhp` plugin, generated from McNeel's
official `Grasshopper2 PlugIn (WIP)` template (`Rhino.Templates` 9.0.1). The
project targets `net8.0-windows` and the installed Rhino 9 / Grasshopper2 SDK
version `9.0.26300.9401`.

The adapter shares V4's Core, D3D11 compute and display projects, and the GH1
domain model. It has its own GH2 component IDs and output sink. GH1 component
identities and saved definitions remain the compatibility reference.

Use the [GH2 active-work record](../../../docs/ACTIVE_WORK.md) for current
verification status and open checks. Earlier milestone results and artifact
hashes are in the [checkpoint archive](../../../docs/archive/gh2-adapter-checkpoint-notes.md).

## Try the Slime Intro example

Build the adapter and load its matching runtime bundle in an isolated Rhino 9
session. Open `Examples/Nuclei4_Slime_Intro.ghz` inside the build output.
The project copies it from `Examples/Slime_Intro.ghz` in the source tree.

Pulse **Step** for one iteration or enable **Run** for continuous simulation.
Use **Pause** to stop advancing and **Reset** to recreate the solver session.
Connect the solver outputs to voxel, particle, or trail previews as needed.

## Build

See the [build prerequisites and Rhino path overrides](../../../docs/BUILD.md).

### Native component icons

All 41 component artworks (42 mapped types, including the legacy Positions alias)
are embedded native GH2 vectors. The loader caches vector objects and no longer
converts GH1 PNGs for component icons. The approved palette, reflections, rounded
point markers and line widths are retained; component identities and parameters
are unchanged.

`Icons/Components/manifest.json` records the approved assets, resource names and
SHA-256 hashes. New artwork follows the [icon design system](../../../docs/GH2_ICON_DESIGN_SYSTEM.md)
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
dotnet build src/v4/Nuclei4.GH2/Nuclei4.GH2.csproj -c Release -m:1 -p:SkipGrasshopperInstall=true -p:BuildYakPackage=false
```

The `.rhp` is written under `bin/Release/net8.0-windows/`. The GH2 project
build disables Yak packaging by default. To build a local Windows package,
pass `-p:BuildYakPackage=true`; the output is
`bin/Release/net8.0-windows/nuclei4.gh2-4.2.0-rh9_0-win.yak`.
Use the local `src/v4/Nuclei4.GH2/.vscode` launch settings for development,
or set `RHINO_PACKAGE_DIRS` to an isolated test package directory. Do not install
the adapter into the user's normal Rhino package folders during verification.

## Verification

Record the build revision and fixture in the [GH2 active-work record](../../../docs/ACTIVE_WORK.md).
For changes that affect migration or previews, verify the saved graph, wire
reconnection, and viewport output in an isolated Rhino session. A successful
build or headless archive load alone does not establish those runtime results.
