# GH2 Boolean saved-default parity

Updated 2026-11-28

## Scope

Match persisted Boolean defaults only where the current reviewed GH1 component constructor explicitly supplies `false`. Preserve GH1 identities and GH2 existing input order, labels, access, requirements, and processing behavior.

## Source audit and fix list

GH1 explicit-false defaults:

- `Particle_Settings_Death.Die`
- `Particle_Settings_Division.Divide`
- `Gpu_Volume_To_Mesh.Update`
- `Voxel_Attractor_Point.Invert Voxel Selection`
- `Voxel_Attractor_Curve.Invert Voxel Selection`
- `Voxel_Attractor_Mesh.Invert Voxel Selection`
- `Voxel_MeshInclusion.Invert Voxel Selection`
- `Voxel_Settings_Wrap.Wrap`

GH2 had empty persistent Boolean data on these corresponding inputs. Fix each with a persistent false item. `Solver_GPU.Reset` has no GH1 constructor default and must remain without one. `Voxel Values Blend` and `Voxel Vectors Blend` were separately fixed in their existing handovers.

## Acceptance

- Confirm `false` is present in all eight GH2 inputs in the newly built plugin and the two separately fixed blend Wrap inputs.
- Confirm `Solver GPU.Reset` remains empty.
- Release+Yak build, all exported component constructors, current Slime Intro archive and Yak integrity pass.
- Record exact logs and package hashes below. This audit covers serialized defaults, not GH1 archive conversion or canvas parity.

## Verification

The focused installed-plugin probe `.codex-temp-gh2-reference/test_gh2_boolean_default_parity.ps1` reports `False` on the eight inputs above plus `Gh2VoxelValuesBlendAll.wrap` and `Gh2VoxelVectorsBlend.wrap`. `SolverGpu.reset` remains `<empty>`, matching GH1. Log: `.codex-temp-gh2-reference/gh2-boolean-default-parity-schema.log`.

Serial Release+Yak build command: `dotnet build Nuclei-v4/Nuclei4.GH2/Nuclei4.GH2.csproj -c Release -m:1 --no-restore -p:SkipGrasshopperInstall=true -p:BuildYakPackage=true -p:SkipGetTargetFrameworkProperties=true`; result 6 existing compatibility warnings, 0 errors. Log: `.codex-temp-gh2-reference/gh2-boolean-default-parity-build.log`.

Installed GH2 constructor check: 41/41 pass, log `.codex-temp-gh2-reference/gh2-boolean-default-parity-constructors.log`. Slime Intro archive: 10 components, 10 wires, Count=1000, log `.codex-temp-gh2-reference/gh2-boolean-default-parity-slime-archive.log`. Yak integrity: 24 entries, no host assemblies, matching current RHP and exact fresh GH1, log `.codex-temp-gh2-reference/gh2-boolean-default-parity-yak-integrity.log`.

RHP/Yak SHA-256: `CE022A00F0EDF7CEDC0A81ECFFCD55B25CDF55AE6216FC4346EC9DF67A7B754C` / `0FED00A76DCCB76EC2F007D63D3C1DE349D6C96D0E035A26BEA2F8D2B0FC9059`.

No Rhino UI or canvas parity check was made. This covers saved defaults only, not archive conversion or live behavior.
