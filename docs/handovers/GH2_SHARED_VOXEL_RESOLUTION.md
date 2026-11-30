# GH2 Shared Voxel Resolution Handover

Updated 2026-11-27 18:54 Europe/Bucharest

- Task ID: GH2-58; status: verifying.
- Objective: let GH2 voxel components resolve the shared `VoxelField` and legacy `Voxel[,,]` values without JIT-binding the GH1 Grasshopper API. Keep GH1 wrapper and goo conversion behavior intact.
- Initial evidence: the pre-fix Headless GH2 fixture solution completed, but `Gh2DefineVoxelValues` and `Gh2VoxelPreviewComponent` faulted while the resolver tried to load `Grasshopper, Version=8.0.23304.9001` in a process exposing Rhino 9 Grasshopper 9.1.26315.13001. Log: `.codex-temp-gh2-reference/test_planar_fixture_docio_process.log`.
- Source change: `Nuclei-v4/Nuclei4/VoxelField.cs` has a host-independent `TryResolveShared` for direct fields and legacy arrays. The GH1 resolver calls it first and retains its GH_ObjectWrapper and IGH_Goo unwrapping. `Nuclei4.GH2/Gh2DataAccess.cs` calls the shared method. Current GH2 fixture Process confirms Define Voxel Values completes after this split.
- Build workaround and result (2026-11-27 18:46 Europe/Bucharest): net7 project TFM discovery failed for existing multi-target sibling references. A disposable same-directory project copy removed ProjectReference items and compiled the exact Nuclei4 source against the already-built net7 sibling outputs. Output `.codex-temp-gh2-reference/shared-v4-directref-build.log`: 156 warnings, 0 errors. The temporary project was removed. GH2 Release+Yak then passed with 0 warnings/errors; the package initially exposed private Grasshopper 8.0 and GH_IO 8.0 DLLs. `Nuclei4.GH2.csproj` now removes both host assemblies, along with RhinoCommon/Rhino.UI/Eto, from GH2 output. Rebuilt package log `.codex-temp-gh2-reference/gh2-host-assemblies-exclusion-yak-build.log` lists neither GH1 host DLL. Local package `Nuclei-v4/Nuclei4.GH2/bin/Release/net8.0-windows/nuclei4.gh2-4.2.0-rh9_0-win.yak`.
- Runtime verification after fresh assemblies: GH2 DocumentIO opened the 3-object fixture. `ConstructVoxels` completed with `Voxels: 6`; `Gh2DefineVoxelValues` completed and its six density values matched 0.05, 0.2, 0.4, 0.6, 0.8, 1.0 within 1e-6 (`.codex-temp-gh2-reference/test_planar_fixture_values_process_no_private_gh1.log`). With no private GH1 host assemblies in the package, the GH2 resolver still passes; the headless host resolves Rhino 9 GH1 9.1. Focused fresh-assembly checks still resolve raw `Voxel[,,]`, `GH_ObjectWrapper`-wrapped arrays and materialized arrays with expected dimensions, active count and densities; log `.codex-temp-gh2-reference/gh2-shared-resolver-legacy-check.log`. Preview Process reaches V4 `PlanarVoxelTexture` construction, then hostless teardown faults because `rhcommon_c` cannot initialize (`0x8007045A`); no preview pixels are verified. The GH2 UI File/Open dialog still filters `.gh`/`.ghx` and the toolbar Open rejected `.ghz`; original Slime Intro remains untouched.
- Next: find a supported GH2 UI route to open this disposable `.ghz` or a repeatable in-Rhino script route, then capture the planar field against current V4. Cover XY/XZ/YZ and degenerate layouts, texture pixels, cleanup and frame-time gate. Add a normal project build path that resolves net7 sibling TFMs; keep the successful direct-reference compile as a diagnostic workaround, not a permanent project configuration change. Do not claim preview parity before the Rhino gate.
- No GitHub operations. Keep unrelated working-tree changes.








