# Nuclei 5 development source

This development branch keeps the simulation and the latest volume preview together. It targets Rhino 9 on Windows in modern .NET mode. There is no public V5 installer or binary here.

Read the [GH1 validation summary](BASELINE.md). The [experimental GH2 build](Nuclei5.GH2/README.md) has separate outputs and shares the simulation projects.

Use Windows x64, Rhino 9, Windows PowerShell, PowerShell 7.4+, .NET SDK 8.0.418 and access to the NuGet packages referenced in the projects. Run from a fresh checkout. To build offline, supply a populated local NuGet feed with `-RestoreSource` to the GH1 script or `-p:RestoreSources=...` to dotnet build. Restore warnings NU1701 indicate compatibility fallback for older host packages. A successful build alone does not establish Rhino compatibility.

## Build from this checkout

From the repository root in PowerShell 7, with the .NET 8 SDK selected by the root `global.json`, run

```powershell
& ./src/v5/preview/Restore-Preview.ps1
```

This first compiles the baseline simulation and display libraries. It then rebuilds the preview renderer and Grasshopper component in a new directory within `development/preview-rebuild/scratch`. The process checks the renderer and component resources against recorded SHA-256 values. It leaves the Rhino installation alone. See the [preview build notes](preview/README.md) for prerequisites and assembly details.

To test the original simulation build by itself, run

```powershell
dotnet build src/v5/Nuclei5/Nuclei5.csproj -c Release -f net7.0-windows -m:1 -p:SkipGrasshopperInstall=true -p:InstallToGrasshopper=false
```

## Source map

| Area | Start here |
|---|---|
| Shared grid and typed setups | [Voxel grid](Nuclei5/VoxelGridData.cs) and [Simulation Setup](Nuclei5/SimulationSetup.cs) |
| Brain and field connections | [Coupled solver](Nuclei5/SlimeAntExperiment.cs), [GPU expressions](Nuclei5/GpuRecipeExpression.cs) and [Apply Field](Nuclei5/ApplyField.cs) |
| Reaction–diffusion | [GH1 controls](Nuclei5/RdComponents.cs), [GPU session](Nuclei5.Gpu.D3D11/GpuRdSession.cs) and [spatial update](Nuclei5.Gpu.D3D11/RdSpatialStep.hlsl) |
| Particle coupling | [Slime and ant GPU updates](Nuclei5.Gpu.D3D11/GpuFullSlimeSolverEngine.Coupling.cs) and [motion sampling](Nuclei5.Gpu.D3D11/ParticleMotion.hlsl) |
| Volume rendering | [Mode selector](preview/component/Preview_Voxel.VolumeDisplay.cs), [opaque surface](preview/renderer/OpaqueSurfaceRenderer.cs) and [ground shadow](preview/renderer/OpaqueGroundReceiver.cs) |
| Build inputs | [Shader compiler](tools/Nuclei.ShaderCompiler/Program.cs) and [preview resource check](preview/verify/Program.cs) |

## Canvas behavior

Use one **Construct Voxels** grid and place **Simulation Setup** once per simulation. Connect the grid, initial particles or RD seeds, and settings. Route the Setup outputs to Brain. Describe each interaction with **Field Reference → GPU Formula → Apply Field**.

A simple test adds `0.003 * A` from the slime chemoattractant field to RD concentration B. A second recipe can use B as its input to set the slime speed multiplier to `0.5 + 1.5 * clamp(A, 0, 1)`. The letter A in each formula denotes its first input. Each recipe reads the last completed state. An RD substep advances the chemistry without applying the same deposit again.

## Partition Voxels (GH1)

Connect **Partition Voxels** between Construct Voxels (or mapped voxels) and the particle constructor / GPU solver. X, Y and Z divide the voxel grid into equal integer-sized domains; maps remain global. Each domain wraps movement, sensing and diffusion locally. The current mode supports static slime populations with periodic boundaries; setting Wrap OFF produces an informational notice and forces Wrap ON for that solver. The planar divider overlay follows the component preview setting. The all-ones layout retains the existing single-domain behavior. GH2, coupled solvers, dynamic populations and non-periodic partitions are not supported by this feature.

## Verification status

The earlier GH1 candidate reopened eight examples in each of two reviews. Both reviewers passed 70 checks outside the document-opening group. Ordinary startup and file opening remain unresolved. The renderer and GH1 component changed subsequently. That combined build still needs full qualification. Earlier performance numbers cover a predecessor of the floor-shadow fix.

Keep the optional `NUCLEI_GPU_PREVIEW_TRACE` diagnostic switch off on shared installations. The baseline GPU engine still contains legacy diagnostic paths. User definitions, captured sessions, crash dumps, generated shaders and the private distribution remain outside this branch.
