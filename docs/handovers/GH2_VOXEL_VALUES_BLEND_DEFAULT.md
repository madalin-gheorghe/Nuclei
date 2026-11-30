# GH2 Voxel Values Blend persistent default parity

Updated 2026-11-28

## Scope

Match the current reviewed V4 `Voxel_Values_BlendAll` saved input default for `Wrap Blend` in GH2 `Gh2VoxelValuesBlendAll`. Preserve the existing component identity, labels, access, and blend implementation. No GitHub operations or Rhino UI changes.

## Finding

V4 declares `AddBooleanParameter("Wrap Blend", "wrap", ..., false)` and marks it optional. GH2 declares the same optional item Boolean but has no persistent data. The effective `GetItem` fallback is not proof of saved-document default parity; GH2 must persist `false`.

## Acceptance

- Set persistent Boolean false on GH2 Wrap Blend.
- Confirm current installed component schema exposes the false value.
- Run Release+Yak build, constructors, Slime Intro archive and package integrity checks.
- Record log paths and package hashes below. This metadata fix alone does not prove blend output or Rhino parity.

## Verification

- V4 source reference: `Nuclei-v4/Nuclei4/Voxel_Values_BlendAll.cs` persists `false` on Wrap Blend.
- Fix: `Nuclei-v4/Nuclei4.GH2/Gh2VoxelFunctionTools.cs` now sets `false` on the GH2 Boolean input.
- Focused current-plugin schema probe: `.codex-temp-gh2-reference/test_gh2_voxel_values_blend_schema.ps1`; log `.codex-temp-gh2-reference/gh2-voxel-values-blend-default-schema.log`. All six inputs have V4 short labels and defaults (`<empty>`, `0`, `0.25`, `1`, `1`, `False`), item access and expected requirements; output short label is `voxels`.
- Serial Release+Yak build: `dotnet build Nuclei-v4/Nuclei4.GH2/Nuclei4.GH2.csproj -c Release -m:1 --no-restore -p:SkipGrasshopperInstall=true -p:BuildYakPackage=true -p:SkipGetTargetFrameworkProperties=true`; log `.codex-temp-gh2-reference/gh2-voxel-values-blend-default-build.log`; 0 errors, six existing compatibility warnings.
- Installed GH2 constructor check: 41/41 pass; log `.codex-temp-gh2-reference/gh2-voxel-values-blend-default-constructors.log`.
- Current Slime Intro archive: 10 components, 10 wires, Count=1000; log `.codex-temp-gh2-reference/gh2-voxel-values-blend-default-slime-archive.log`.
- Yak integrity: 24 entries, no Rhino/GH host assemblies, embedded RHP matches; fresh GH1 hash matches; log `.codex-temp-gh2-reference/gh2-voxel-values-blend-default-yak-integrity.log`.
- RHP/Yak SHA-256: `03A24F57D1B4229C1DE1E4949492FDB6B7BBCE08CE13FD9ED3D47EFEDCF159C8` / `15D7CB6146E32120B4E051E035ED5B5D575D88585B247F9BF64122812194D43B`.
- No Rhino UI or canvas parity check was done. This persistent-default fix does not add new evidence for blend algorithm output; see `docs/handovers/GH2_VOXEL_BLEND_RUNTIME.md` for the prior GH2-43 runtime comparison.
