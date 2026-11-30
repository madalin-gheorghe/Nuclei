# GH2 Voxel Preview saved Colour default parity

Updated 2026-11-28

## Scope

Match the saved default of the optional Voxel Preview Colour input to current reviewed GH1 source. Keep the preview algorithm and D3D11 renderer unchanged.

## Finding

`Nuclei-v4/Nuclei4/Preview_Voxel.cs` calls `AddColourParameter` with `Color.FromArgb(0,0,0,0)`. `Gh2VoxelPreviewComponent` adds an optional GH2 Colour input without persistent data. Although the Process code maps empty color to black and the renderer currently treats RGB black as the palette sentinel, the saved schema differs. Persist the exact transparent black value used by GH1.

## Acceptance

- Confirm persistent GH2 Colour has ARGB `(0,0,0,0)`.
- Confirm other input labels/defaults are unchanged.
- Release+Yak build, 41 component constructors, Slime Intro archive and Yak integrity pass.
- Record logs and RHP/Yak hashes below. Rendering, archive conversion, viewport pixels and timings remain separate acceptance gates.

## Verification

The focused current-plugin probe `.codex-temp-gh2-reference/test_gh2_voxel_preview_colour_default.ps1` compares the persisted input value with `Grasshopper2.Types.Colour.Colour.FromGdi(Color.FromArgb(0,0,0,0))`; equality passes. Log: `.codex-temp-gh2-reference/gh2-voxel-preview-colour-default-schema.log`.

Serial Release+Yak build command: `dotnet build Nuclei-v4/Nuclei4.GH2/Nuclei4.GH2.csproj -c Release -m:1 --no-restore -p:SkipGrasshopperInstall=true -p:BuildYakPackage=true -p:SkipGetTargetFrameworkProperties=true`; result 6 existing compatibility warnings, 0 errors. Log: `.codex-temp-gh2-reference/gh2-voxel-preview-colour-default-build.log`.

Installed GH2 constructors: 41/41 pass, log `.codex-temp-gh2-reference/gh2-voxel-preview-colour-default-constructors.log`. Slime Intro archive: 10 components, 10 wires, Count=1000, log `.codex-temp-gh2-reference/gh2-voxel-preview-colour-default-slime-archive.log`. Yak integrity: 24 entries, no host assemblies, embedded RHP matches build and GH1 matches fresh reference, log `.codex-temp-gh2-reference/gh2-voxel-preview-colour-default-yak-integrity.log`.

RHP/Yak SHA-256: `F96EE7EB4561A373D3247BF59D1670CDA0018F91163D6D6A296E72B0924774B2` / `7EE140BC54119E7D06A20F79CC773709097A274222A1F4BA14EBB0447507E6F8`.

No Rhino viewport or migration check was made. Renderer pixels, visible lifecycle, and frame-time parity remain separate GH2-04 acceptance gates.
