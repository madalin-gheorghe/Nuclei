# GH2 High Resolution Preview Handover

Updated 2026-11-27 18:20 Europe/Bucharest

- Task ID: GH2-57; status: verifying.
- Objective: carry current V4 `Preview_Voxel` High Resolution (3D) menu toggle,
  serialized default and renderer/sample settings into the GH2 voxel preview.
- Scope: GH2 `Gh2VoxelPreviewComponent`, this handover and `docs/ACTIVE_WORK.md`.
  Keep GH1 serialization and component identity unchanged. Do not publish,
  commit, install or alter unrelated files.
- V4 behavior: setting key `HighResolutionPreview`, default false. For volume
  frames, false means half-width/half-height renderer and 128 samples; true
  selects the original full-resolution renderer and 256 samples. Planar paths
  are unchanged. Source: `Nuclei-v4/Nuclei4/Preview_Voxel.cs`.
- Implementation: GH2 uses an `IContextMenuAware` Eto `CheckCommand`, persists
  the same setting key through GH2 `IReader`/`IWriter`, expires the component
  after toggle, and applies the renderer/sample selection only to volume frames.
- Build: serial Release+Yak build against current offline assets passed with 0
  warnings/errors. Log:
  `.codex-temp-gh2-reference/gh2-planar-cpu-preview-yak-build.log`.
- Host check: installed GH2 9.1 loads the refreshed RHP and all 41 exported
  component constructors pass, including `Gh2VoxelPreviewComponent`. Script
  `.codex-temp-gh2-reference/verify_gh2_component_constructors.ps1`, log
  `.codex-temp-gh2-reference/gh2-high-resolution-preview-constructor.log`.
- Focused Eto probe creates the actual context menu, asserts the single menu
  item reads `High Resolution (3D)` and defaults unchecked, performs a
  `CheckMenuItem.PerformClick()`, and confirms the component option changes.
  It then invokes `ApplyV4Style` on a volume frame and verifies fast mode is
  `UseNewRenderer=true` / 128 samples while checked mode is
  `UseNewRenderer=false` / 256 samples. Script/log:
  `.codex-temp-gh2-reference/test_gh2_high_resolution_menu.ps1` and
  `.codex-temp-gh2-reference/gh2-high-resolution-preview-menu.log`.
- Document persistence probe adds the component to an inert GH2 document,
  enables the menu item, saves to a temporary `.ghz`, reopens it with
  `DocumentIO`, and confirms `HighResolutionPreview=True` on the restored
  component. The result passes in
  `.codex-temp-gh2-reference/gh2-high-resolution-preview-roundtrip.log`; the
  fixture is `.codex-temp-gh2-reference/high-resolution-preview-roundtrip.ghz`.
  RHP/Yak SHA-256:
  `D1722DF87F763236FACF1395A444291A629520926A556CD8BF49E667F9EA737D` /
  `2F055758313DFE21DC4B384989811F65141F10A5A1A43C57D1CE7A53639AB723`.
- Remaining: verify the setting change expires/re-solves a component in an
  attached interactive GH2 document and observe actual GPU rendering in Rhino.
  Keep this task verifying until those checks pass.
- Preserve the current unresolved host constraints in
  `docs/handovers/GH2_PLANAR_CPU_PREVIEW.md`: headless texture disposal requires
  RhinoCommon native runtime. Rhino screenshot targeting now works after raising
  the Rhino parent window; the last capture did not exercise this menu.
