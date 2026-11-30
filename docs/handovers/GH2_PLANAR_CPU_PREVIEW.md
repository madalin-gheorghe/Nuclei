# GH2 Planar CPU Preview Handover

Updated 2026-11-28 17:52 Europe/Bucharest

- Task ID: GH2-56; status: verifying.
- Objective: match current V4 `Preview_Voxel` planar CPU fallback in GH2 for
  XY/XZ/YZ and degenerate planar grids, retaining its full-resolution textured
  cells, background plane, palette, thresholds, overlays and lifecycle.
- Authorization: user requested the full V4-to-GH2 port and exact current V4
  behavior. No Rhino UI is needed for the source implementation; use brief Rhino
  sessions later for rendered comparison. No GitHub pull/push, commit, install
  or publication. Preserve unrelated workspace changes.
- Contract/source: root and `Nuclei-v4/AGENTS.md`, `CODING_GUIDE.md`,
  `REVIEW_GUIDE.md`, `docs/V4_ARCHITECTURE.md`,
  `docs/V4_PRESERVATION_CONTRACT.md`,
  `docs/V4_VOXEL_PREVIEW_GOLDEN_MASTER.md`, current
  `Nuclei-v4/Nuclei4/Preview_Voxel.cs` and `PlanarVoxelTexture.cs`.
- Finding: V4 draws a black background polygon and full-resolution
  `PlanarVoxelTexture` for every planar CPU fallback; its sampled point cloud
  path is for 3D. GH2 currently builds a 300,000-point capped cloud for both.
  This is a verified visible mismatch. V4 texture and planar geometry types are
  internal and are available to GH2 through the existing
  `InternalsVisibleTo("Nuclei4.GH2")` in `Nuclei4/Properties/AssemblyInfo.cs`;
  prefer reusing these implementations over copying or changing their identity.
- Scope/ownership: coordinator owns `Nuclei-v4/Nuclei4.GH2/Gh2VoxelPreviewComponent.cs`,
  this handover and `docs/ACTIVE_WORK.md`. Do not edit GH1, shared D3D renderers
  or shaders, definition archives or unrelated source.
- Acceptance: V4-compatible plane selection/coordinates/background polygon;
  one texture texel per planar voxel with V4 color range and invalid-value
  rules; black for inactive/filtered cells; texture drawn before overlays;
  dispose texture/material/mesh and unregister stale display state on hide,
  input invalidation, document change and teardown. Focused Process/source tests
  cover XY/XZ/YZ, degenerate grids, active mask, type/threshold/custom color,
  auto range, overlays and CPU 3D fallback. Release+Yak build must pass. Actual
  pixels/camera/display comparison remains a separate Rhino acceptance gate.
- Starting revision/worktree: `main` at `origin/main` per `ACTIVE_WORK.md`; many
  pre-existing GH1/shared/render/adapter changes have unclear provenance. No
  rollback outside this task-owned component edit.
- Implementation: `Gh2VoxelPreviewComponent` now routes planar CPU fields to
  V4's internal texture/geometry/palette implementations (available through the
  existing GH2 friend assembly). It maps XY/XZ/YZ and V4 degenerate selection,
  scans all texels for automatic range, preserves V4 active/invalid thresholds,
  color and planar offsets, draws the black plane then texture before overlays,
  and disposes texture resources on GPU transition, hide or document change.
  Three-dimensional CPU fields retain the existing sampled point cloud.
- Earlier immediate action was to compile and run headless checks; that build
  passed, while the native texture boundary is recorded below. Do not repeat the
  headless native call as a substitute for rendering inside Rhino.
- Exact integrated build command:
  `dotnet build Nuclei-v4/Nuclei4.GH2/Nuclei4.GH2.csproj -c Release -m:1 --no-restore -p:ProjectAssetsFile=C:\Nuclei\.codex-temp-gh2-reference\obj\project.assets.json -p:BuildProjectReferences=false -p:BuildYakPackage=true`
  Output log: `.codex-temp-gh2-reference/gh2-planar-cpu-preview-yak-build.log`.
- Verification update (2026-11-27 18:14 Europe/Bucharest): Release+Yak
  compilation passed with 0 warnings/errors. The installed-GH2 headless Process
  probe enters `BuildPlanarPreviewTexture` but faults while V4's
  `PlanarVoxelTexture` tears down its Rhino texture cache because native
  `rhcommon_c` is unavailable (`0x8007045A`); see
  `.codex-temp-gh2-reference/gh2-planar-cpu-preview-headless.log`. This does not
  count as Process or pixel verification. An earlier screenshot request
  targeted Codex, but the separate live capture below correctly targeted Rhino.
- Live Rhino observation (2026-11-27 18:20 Europe/Bucharest): after raising the
  Rhino parent window, the actual Rhino desktop capture works. GH2 `01_Slime
  Intro` is open and its model viewport is blank; no planar test field was
  loaded, so this did not verify CPU texture rendering. Short computer windows
  can now use `getApp` on the Rhino parent followed by its screenshot.
- Rhino check (2026-11-27 18:29 Europe/Bucharest): attempted to open the disposable 3x2 fixture `.codex-temp-gh2-reference/GH2_Planar_CPU_Preview_3x2.ghz` through the visible GH2 canvas Open button. The picker was in `Nuclei Definitions\v4` and accepted the path, but its reader reported `file_name is not of a recognized type`; the fixture was not loaded. This is a file-open route/format mismatch, not a preview failure. Original `01_Slime Intro` remained open and untouched. Fixture SHA-256: `718CB1D308120EBD9FCA1FE96654DDD0E8CF5454D927411BA80CD7BBC22581A1`.
- Next action: inspect the GH2-specific document open route (the visible toolbar appears to invoke a reader that only recognizes GH1 `.gh`/`.ghx`), load the disposable fixture as a second GH2 document, then compare actual current V4 and GH2 previews at the same frame/camera/display settings. Keep this implementation verifying until XY/XZ/YZ/degenerate fallback, lifecycle cleanup and rendered pixels are checked.

## GH2-59 automatic planar color range

- Updated 2026-11-28 14:38 Europe/Bucharest; objective: reproduce V4 automatic planar color-domain sampling while retaining connected Min/Max thresholds. Status: verifying.
- Authorization/exclusions: covered by the user's full GH2 migration request. Edit only `Nuclei-v4/Nuclei4.GH2/Gh2VoxelPreviewComponent.cs` plus this handover and `docs/ACTIVE_WORK.md`; no GH1/V4 source, UI, package installation, Git mutation or publication.
- Contract/source: root and `Nuclei-v4/AGENTS.md`; `docs/V4_PRESERVATION_CONTRACT.md`; `docs/V4_VOXEL_PREVIEW_GOLDEN_MASTER.md`; current V4 `Nuclei-v4/Nuclei4/Preview_Voxel.cs` uses `-Infinity/+Infinity` for automatic range and includes every in-range voxel.
- Finding/fix: GH2 previously supplied `+Infinity/-Infinity`, so its inclusive range filter excluded all planar texels. It now supplies `-Infinity/+Infinity` and recognizes exactly that sentinel. Connected thresholds continue to pass their finite ordered range.
- Verification: `pwsh -NoProfile -File .codex-temp-gh2-reference/test_gh2_planar_preview_range.ps1` PASS (auto value 0.5 accepted; finite 0.4..0.6 accepts and 0.6..1.0 rejects). Integrated Release+Yak build PASS, 0 warnings/0 errors; command and log: `dotnet build Nuclei-v4/Nuclei4.GH2/Nuclei4.GH2.csproj -c Release -m:1 --no-restore -p:ProjectAssetsFile=C:\Nuclei\.codex-temp-gh2-reference\obj\project.assets.json -p:BuildProjectReferences=false -p:BuildYakPackage=true`, `.codex-temp-gh2-reference/gh2-nov28-planar-auto-domain-build.log`. Current RHP/Yak SHA-256 `E1153CC8B84BFCC6A6F06286EDCCBE3234AC2FB988E26B20F218CDE48B1D70BE` / `45C672EA5BE55681D9936C1DAEF7E99FB2987174C8FB7DFF581844868ACEB9B9`. Plugin load and 41/41 constructors PASS; Slime Intro restores 10 components, 10 wires and Count=1000. Yak ZIP 24 entries; no Rhino/GH host DLLs; embedded GH1 hash matches fresh reference `1BD798A5E1E5A364FEB383E6298892E95B9F92F4E72A69501CAE798D08EDBFD2`. Logs: `.codex-temp-gh2-reference/gh2-nov28-planar-auto-domain-constructors.log`, `gh2-nov28-planar-auto-domain-slime-archive.log`, `gh2-nov28-planar-auto-domain-probe.log`.
- Unresolved: full planar texel evaluation/rendering still reaches RhinoCommon native `rhcommon_c`; no Rhino pixel comparison, synchronized preview capture or 5% performance gate. Keep GH2-56 verifying. Next bounded action: in the next short Rhino host window, open the disposable planar field using the GH2-specific DocumentIO path, confirm automatic and explicit threshold color ranges against V4, then compare pixels at matched view settings.
- Preserve the worktree's pre-existing/unrelated V4 and renderer changes. Rollback only this task's two sentinel-order edits if a regression is proven.

## GH2-56 static CPU preview cache audit (2026-11-28)

- Status: investigating, host-independent source mismatch confirmed. The earlier pixel-focused checks do not cover this per-solution performance path.
- Current V4 `Preview_Voxel.SolveInstance` attempts `tryReuseStaticPreviewCache(resX,resY,resZ)` before rebuilding (`Preview_Voxel.cs:164-186`). Cache keys include the same voxel field/data identity, dimensions, static preview type, automatic/explicit range, voxel size and color (`Preview_Voxel.cs:755-820`); successful planar texture construction is retained.
- V4's cache also reuses static 3D point clouds: the same key comparison applies in `tryReuseStaticPreviewCache`, then `rememberStaticPreviewCache` runs after `buildSampledPointCloud` (`Preview_Voxel.cs:174-186, 757-821, 916-923`).
- GH2 `Process` routes every CPU planar frame through `BuildPlanarPreviewTexture` (`Gh2VoxelPreviewComponent.cs:138-145`); the method calls `ClearPlanarTexture()` and rescans/recreates all texture/material/mesh resources (`:353-412`). Every CPU 3D fallback also calls `BuildCpuPointCloud` (`:263-288`) and allocates a new sampled point cloud. Both paths rebuild unchanged static input every solution, unlike V4.
- At audit time, no implementation change had been made. The cache is now implemented below and the key paths have a focused runtime probe.
- Acceptance: same planar texture and 3D point cloud survive repeated unchanged static solutions; each V4 cache key change invalidates; dynamic fields rebuild and existing GH2-56/59 color, geometry and overlay behavior remains. Rhino matching-view/camera pixel and synchronized median timing checks remain mandatory before claiming the V4 5% frame-time gate.
- The finding was reported by an independent read-only audit and is also summarized in `docs/ACTIVE_WORK.md`. No live GH2 editor access occurred during the audit.

### Static CPU cache implementation update (2026-11-28 17:27 Europe/Bucharest)

- GH2 now reuses static CPU planar textures and sampled 3D point clouds when the V4 cache key matches: field and data identity, dimensions, value type, thresholds (automatic range is represented by the same `-Infinity/+Infinity` sentinel passed to the builder), voxel size and ARGB color. Reused geometry retains the cached automatic domain, while bounds and the message are restored; obstacle/food overlays continue updating before the hit check.
- Cache entries are invalidated on key mismatch, any dynamic/non-static preview, and `ClearFrame` (hidden input/display or document change). If a prior GPU frame disposed the CPU geometry, the missing geometry forces a rebuild. Static input mutation in-place is subject to the same V4 assumption as its cache: immutable data for static types.
- The 3D cache stores the V4 sample count and verifies it on reuse, rebuilding if an in-place static update changes the number of samples. A pure helper probe passes zero-count-to-nonzero, equal-count, and changed-nonzero decisions (`.codex-temp-gh2-reference/gh2-static-preview-cache-pointcount-runtime.log`). Native `PointCloud.Count` retrieval and real geometry remain Rhino-only.
- Integrated Release+Yak build passed: 0 warnings, 0 errors. GH2 plugin load and all 41 component constructors passed; Slime Intro restores 10 GH2 components, 10 wires and Count=1000; Yak integrity passes with 24 entries, no Rhino/Grasshopper host assemblies, matching embedded RHP and fresh exact-source GH1 hash. Latest RHP/Yak SHA-256: `CCA78E254AA2ABBF051D16983F6B5415E1E8AE1F5FA06F664F471D30912E0A63` / `D9213AF61E3FB873C3349BBEA22111AEBB8E9497466C738661DCB6CC8FD210CD`. Logs: `.codex-temp-gh2-reference/gh2-static-preview-cache-pointcount-build.log`, `gh2-static-preview-cache-constructors.log`, `gh2-static-preview-cache-slime-archive.log`, `gh2-static-preview-cache-yak-integrity.log`.
- The hostless cache probe passes both static planar-texture and 3D-point-cloud hit paths, restores the cached value domain, and invalidates field/data identity, dimensions, value type, each threshold, voxel size, color and dynamic preview (`.codex-temp-gh2-reference/gh2-static-preview-cache-runtime.log`). It uses uninitialized geometry wrappers to test cache control flow only; it does not allocate native Rhino geometry. The existing CPU sampling check passes dense, sparse and finite-threshold sampling and confirms the empty automatic range fallback/message. Its optional PointCloud construction probe hits Rhino native `rhcommon_c` (`0x8007045A`) outside Rhino, so it cannot observe rendered geometry (`gh2-static-preview-cache-sampling.log`). Build, all 41 component constructors, Slime Intro 10/10 components+10 wires+Count=1000, Yak 24-entry integrity, and `git diff --check` pass. Logs: `.codex-temp-gh2-reference/gh2-static-preview-cache-constructors.log`, `gh2-static-preview-cache-slime-archive.log`, `gh2-static-preview-cache-yak-integrity.log`.
- Follow-up regression run passes the automatic/finite planar range checks, all V4 overlay offset cases, and the dense/sparse/finite CPU sample lattice (`gh2-static-preview-cache-pointcount-planar-range.log`, `gh2-static-preview-cache-pointcount-overlays.log`, `gh2-static-preview-cache-pointcount-sampling.log`). The range test's source assertion was updated to recognize the extracted `IsAutomaticDomain` helper; its runtime cases pass unchanged.
- Keep GH2-56 verifying. Next: use a short Rhino window to verify unchanged planar/3D geometry reuse, key-change rebuild, dynamic bypass, visual parity and synchronized median frame-time regression below 5%.
- Rhino access check (2026-11-28 17:34 Europe/Bucharest): CUA displayed the Windows lock screen instead of Rhino. No unlock, Rhino command, document, or viewport action was attempted. Resume host validation only after the desktop is available; the user is currently using the computer, so do not access Rhino until they say it is available.
