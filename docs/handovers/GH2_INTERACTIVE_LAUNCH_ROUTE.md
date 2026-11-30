# GH2 Interactive Launch Route

Updated 2026-11-28 14:33 Europe/Bucharest

## Task and scope

- Task ID: GH2-54; status: investigating.
- Objective: find the existing Rhino 9 launch and plug-in discovery commands for
  Grasshopper 2, then load the local Nuclei GH2 adapter in an isolated Rhino
  session alongside the fresh GH1 reference.
- Authorization: local implementation and the user's current permission for
  short Rhino checks. This update drove the current Rhino 9 UI briefly. It did
  not install software, alter package folders, or save/modify a definition.
- Contract: current reviewed V4 is behavior authority; keep GH1 identities and
  saved files compatible. No pull, push, publication or commit.
- Preserve unrelated working-tree edits. The starting worktree includes many
  existing GH1, display, GH2 and documentation changes whose provenance is not
  fully known. No rollback is in scope.

## Evidence

- The 2026-11-25 Rhino verification record in `docs/ACTIVE_WORK.md` says the
  installed Grasshopper2 host opens using the Rhino command `GH2` while the GH1
  window remains open. It later records that Rhino's Plug-ins options page
  lists Grasshopper2 and that `GH2` opened an empty GH2 document. Those checks
  were on the then-installed Rhino/GH2 9.0 build; they are not a fresh check of
  today's Rhino 9.1 process.
- The same historical isolated-session record says `GH2Plugins` exposed a
  manual plug-in install picker with the staged `Nuclei4.GH2.rhp`; the picker
  was dismissed and installation was not completed. Thus it identifies the
  GH2 plug-in management route, not a successful Nuclei adapter load.
- In the short Rhino 9.1 check on 2026-11-27, `_Grasshopper2` and
  `Grasshopper2` returned Unknown command. `_GH2` was not tried. The GH1
  `01_Slime Intro` graph opened and solved; its Grasshopper Plug-in List showed
  `Nuclei4 by Madalin Gheorghe` as its GH1 dependency.
- Separately, installed GH2 9.1 and the current local Nuclei RHP both return
  success through headless `PluginServer.LoadPlugin` with GH1 `Grasshopper.dll`
  loaded; see `.codex-temp-gh2-reference/gh2-legacy-resolver-slime-step.log`.
  This does not prove interactive command registration, palette visibility,
  shared assembly binding in Rhino's GUI, or viewport behavior.
- Fresh UI check at 19:00: Rhino command `GH2` succeeded and opened
  `Grasshopper 2 - empty document` alongside the already open GH1
  `Grasshopper - 01_Slime Intro` window. A Nuclei GH2 ribbon tab appeared with
  three groups. The recent `Nuclei4_Slime_Intro.ghz` restore prompt said
  plugin version 4.2.0 was installed but lacked six object types required by
  that archive. The prompt was dismissed with “Don't Open”; no archive was
  restored or saved. The visible three-group palette and missing-type message
  suggest Rhino is using an older/different registered plugin than the current
  locally staged adapter, but this still needs direct assembly-path evidence.
- Refreshed the current Release+Yak build at 19:00 (0 warnings/0 errors),
  then reran PowerShell 7 checks: 41/41 component constructors pass and the
  shipped example opens with 10 GH2 nodes, 10 wires and Particle Count 1000.
  Logs: `.codex-temp-gh2-reference/gh2-user-rhino-session-refresh-build.log`,
  `...-constructors.log`, and `...-archive.log`. Isolated UI-load stage:
  `.codex-temp-gh2-reference/test-host/GH2-rhino-session-20261127`, including
  dependency DLLs and the example archive. RHP SHA-256:
  `F413B915216AE929CCE6FAD16F6A5306EDF2ECC30B79F883C818B9E713BC7909`.
  Yak build output lists no RhinoCommon, Rhino.UI, Eto, Grasshopper or GH_IO
  host DLLs.
- Full-source refresh at 19:18: `dotnet build Nuclei-v4/Nuclei4/Nuclei4.csproj
  -c Release -m:1 --no-restore -p:SkipGrasshopperInstall=true
  -p:NoWarn=NU1701 -p:SkipGetTargetFrameworkProperties=true` built the full V4
  graph, both GH1 TFMs and all referenced libraries (7 warnings, 0 errors).
  Log `.codex-temp-gh2-reference/gh1-full-net7-reference-build.log`. Fresh GH1
  reference SHA-256 is
  `1BD798A5E1E5A364FEB383E6298892E95B9F92F4E72A69501CAE798D08EDBFD2`.
  GH2 Release+Yak rebuilt with 0 warnings/errors; the GH2 output and Yak
  embedded `Nuclei4.gha` match the reference byte for byte. RHP/Yak SHA-256:
  `F413B915216AE929CCE6FAD16F6A5306EDF2ECC30B79F883C818B9E713BC7909` /
  `F37922359931AD824CA67DBD3FEC48926853594AC325A8593685DA9530A3562C`.
  Current-build verification passes: plugin load, 41/41 constructors, and the
  Slime Intro archive at 10 components, 10 wires and Count=1000. Logs:
  `.codex-temp-gh2-reference/gh2-full-source-reference-yak-build.log`,
  `...-constructors.log` and `...-archive.log`. Yak has 24 entries and no
  Rhino host assemblies.
- A short attempt to use the nested GH2 menu through the Rhino main window
  failed safely because the accessibility click mapped the GH2 menu to a
  negative coordinate outside the Rhino parent window. `_GH2Plugins` was
  entered into, then cleared from, the unsubmitted Rhino command field; no
  command ran and no definition was changed. A separate Rhino process was
  requested with `/scheme=NucleiGH2Isolated /notemplate /netcore
  /runscript="_GH2"` and process-scoped `RHINO_PACKAGE_DIRS` pointing to the
  isolated stage, but no new window appeared in the UI inventory and its
  returned process ID was no longer observable. Do not claim that isolated
  interactive launch succeeded. The staged host folder has now been refreshed
  from the current GH2 Release output and exact GH1 reference.
- Brief read-only Rhino UI check at 19:25: a live `Grasshopper 2 - empty document`
  editor is visible, and its Nuclei tab contains three groups (Environment,
  Particles, Simulation). This proves an interactive GH2 host and some Nuclei
  palette registration are available. It does not identify the loaded assembly
  path/version, show all 41 current-build components, load the staged Slime
  Intro, or verify GH1 side-by-side; the Nuclei group count is visibly partial.
  No canvas edits, saves, or Rhino model changes were made.
- At 19:46, re-focused the returned Rhino GH2 window after its first capture
  showed Codex rather than Rhino. The refreshed desktop view shows the GH1
  `01_Slime Intro` canvas and GH2 empty editor open side by side. GH2's Nuclei
  tab still contains only three groups. This verifies host coexistence in the
  current Rhino 9.1 session, but not the fresh GH1 reference, staged RHP path,
  complete palette, or isolated scheme. No graph or model was edited or saved.

## Immediate next action

Use an interactive Rhino 9 route that can target the GH2 editor directly, then
load the refreshed staged RHP at
`C:\Nuclei\.codex-temp-gh2-reference\test-host\GH2-rhino-session-20261127\Nuclei4.GH2.rhp`.
Record the loaded path/version so it is distinguished from the currently
registered three-group plugin. Keep the test isolated from normal package
folders. Open the staged `Nuclei4_Slime_Intro.ghz` without saving over it,
verify the nodes and wires, then run only after confirming settings. GH1 remains
open in the existing session; the freshly built GH1 reference has not yet been
loaded beside the fresh adapter interactively. Current build hashes and hostless
results are recorded above.

## Acceptance and exclusions

- Partially passed: Rhino 9.1 opens GH2 beside the existing GH1 window.
- Still open: identify/load the current staged Nuclei RHP, coexist with the
  fresh GH1 reference, run the definition, and check viewport behavior. The
  current build restores via GH2 DocumentIO headlessly, but no claim is made
  that the visible palette is the current stage or that Rhino executed it.
- This task does not authorize normal-profile installation, publication,
  package upload, or changes to GH1. Continue after this routing task with
  actual nonempty solver parity, same-frame previews and migration checks.
- Rollback: none performed. If the isolated test changes a task-owned staging
  copy, remove or restore only that isolated test copy.

## Nuclei palette metadata recheck (2026-11-28)

- Runtime reflection of the current compiled adapter found five components with malformed `Nomen` calls: their descriptive sentences had been assigned as the GH2 chapter and `Nuclei` as the section. Corrected those constructors to preserve each full name/short info while assigning the intended `Nuclei` chapter and `Solver`, `Voxels`, or `Environment` section.
- Serial Release+Yak build passed with 0 warnings/errors (`.codex-temp-gh2-reference/gh2-nov28-nomen-palette-build.log`); all 41 exported component constructors pass (`gh2-nov28-nomen-palette-constructors.log`). Runtime metadata check `verify_gh2_nomen_categories.ps1` confirms 41/41 Chapter=Nuclei and seven sections; package hashes are recorded in `docs/ACTIVE_WORK.md`.
- The live Rhino palette has not been reloaded since this change. Next short host check: load the current `.rhp` in an isolated Rhino 9 session beside the fresh GH1 reference, confirm the seven Nuclei sections and locate the five corrected components; then open the current Slime Intro and run its small smoke check. The desktop was not changed during this metadata recheck.
- Reopened the current GH2 Slime Intro `.ghz` through installed GH2 9.1 with the rebuilt RHP (`verify_gh2_slime_intro_current.ps1`; `.codex-temp-gh2-reference/gh2-nov28-nomen-palette-slime-archive.log`). It restores 10 components, 10 wires and Particle Count=1000. This confirms the metadata correction did not disturb the starter archive; it does not solve the graph or establish visual palette availability. The immediate host check should still confirm the seven sections and run the graph briefly.

## Short Rhino inventory check (2026-11-28 14:50 Europe/Bucharest)

- User has authorized Rhino use but requested short periods. A read-only CUA inventory found Rhino 9 main window `Untitled - Rhino 9 Evaluation` with two child editors: `Grasshopper 2 - empty document` and `Grasshopper - 01_Slime Intro` (status version 1.0.0009). This re-confirms GH2 and GH1 editors coexist in the current Rhino 9 process; it does not identify the loaded Nuclei RHP path/version or prove either graph is current.
- No Rhino command or document action was taken. The screenshot request returned Edge content despite selecting the Rhino window, so no viewport or palette visual result is claimed. The user may be actively using the computer; keep subsequent UI periods short and use command/UI state only when required.

### Live Rhino retry — 2026-11-29

- Raised the Rhino main window using CUA's exposed Raise action; this resolves the earlier unrelated-window captures. GH2Plugins now visibly identifies Nuclei4.GH2 4.2.0.0 loaded from C:\Nuclei\.codex-temp-gh2-reference\test-host\GH... (remaining path clipped). Its palette has only four components / three sections. This is direct evidence of an old loaded adapter, explaining the starter missing types. Do not confuse the version number with current binary identity.
- Launched a second Rhino through Windows Run with `"C:\Program Files\Rhino 9\System\Rhino.exe" /scheme=NucleiGH2Verification /notemplate /netcore`. Launch succeeded: new window ID 4001994, initially Rhinoceros then Untitled Rhino 9. Existing Rhino/GH1 session remained open. Raised this new window and issued GH2; GH2 2.1 opened successfully. The Nuclei tab and old recent starter also appear here, so a separate Rhino scheme alone does not isolate GH2 plugin discovery.
- Created a fresh task-owned stage `.codex-temp-gh2-reference/test-host/GH2-verification-20261129` from current packaged output. RHP SHA256 C669A6C3FBD66F3B8BEAF67F850963B75F31CB22252A9E71734D625E2C54CC16 matches current candidate. No existing staged binary was overwritten.
- Next: inspect GH2 discovery configuration and isolate it before loading the fresh RHP. The new Rhino process is open for this purpose; do not restart the user's original Rhino. No definition or model was saved or changed, and no plugin was installed/uninstalled. Progress remains 13/48; current-build runtime acceptance remains open.

### GH2 discovery correction — 2026-11-29

Found the exact stale registration in `%APPDATA%\Grasshopper2\Settings\CustomPluginInclude.txt`: its single entry was `C:\Nuclei\.codex-temp-gh2-reference\test-host\GH2-clean\Nuclei4.GH2.rhp` (November 26 build). Backed it up to `.codex-temp-gh2-reference/CustomPluginInclude.before-20261129.txt`, then updated the existing registration to `C:\Nuclei\.codex-temp-gh2-reference\test-host\GH2-verification-20261129\Nuclei4.GH2.rhp`. The write was approved and read back successfully. This file is shared across Rhino schemes; the original open Rhino retains its already loaded assembly until restarted. Closed only the empty disposable Rhino window 4001994, confirmed it disappeared while original 468580 and GH1 7606224 remained, then requested the same verification scheme through Windows Run. Next: confirm new window, issue GH2, inspect seven sections / 41 components and current module path, then open the starter and run a nonempty frame. No normal package folder or GH1 registration was changed.

### Fresh-load dependency failure and fix in progress — 2026-11-29

The restarted test Rhino (window 4261712) runs GH2 but no longer shows the old Nuclei palette. GH2Plugins explicitly shows current Nuclei4.GH2.rhp Failed / Bad Versioning; expanding reveals FileNotFoundException for assembly Nuclei4. The staged directory contains Nuclei4.gha but no Nuclei4.dll. Added StageV4DependencyForRhino to Nuclei4.GH2.csproj: copy the exact GH1 .gha to Nuclei4.dll after build and before Yak, leaving .gha intact. This is a proposed loader correction, not yet a runtime pass. Serial Release+Yak build is LIVE through exec session 11977, output redirected to `.codex-temp-gh2-reference/gh2-loader-fix-build.log`, output directory `bin/Release/net8.0-windows-loader-fix`. Poll this existing session before restarting anything. Next verify build/alias hash/package, create a new stage or refresh only the task stage after closing disposable test Rhino, restart verification profile and inspect GH2Plugins. Original user Rhino remains 468580 with GH1 7606224. Last plugin viewer was closed. Progress 13/48.

### Loader fix built and verified in Rhino — 2026-11-29

- Release+Yak build completed: 162 existing compatibility/analyzer warnings, 0 errors, log `.codex-temp-gh2-reference/gh2-loader-fix-build.log`. Output `Nuclei-v4/Nuclei4.GH2/bin/Release/net8.0-windows-loader-fix`. Yak contains both Nuclei4.dll and .gha plus Examples/Nuclei4_Slime_Intro.ghz. Both V4 assembly copies hash to exact reference 1BD798A5E1E5A364FEB383E6298892E95B9F92F4E72A69501CAE798D08EDBFD2.
- Refreshed the task stage after closing empty disposable Rhino 4261712. Restarted verification scheme; new Rhino window 594610 (`fixed` binding in CUA). Issued GH2. Nuclei now loads and its live palette visibly shows all seven sections: Environment, Particles, Preview, Simulation, Solver, Utility, Voxels. This is direct interactive evidence the DLL probing correction resolves the previous Nuclei4 FileNotFoundException. Current adapter and all numerical/visual acceptance remain separate gates.
- Ctrl+O opens the GH2 file picker. Current picker holds staged path C:\Nuclei\.codex-temp-gh2-reference\test-host\GH2-verification-20261129\Nuclei4_Slime_Intro.ghz; it has NOT opened the graph. Parent-bound CUA coordinate/Return attempts leave picker unchanged; indexed Open reports target-window mismatch against the owned Open dialog. The dialog AX has Raise action, but click still rejects the Rhino main target. Next bind the owned picker directly if available or use another supported GH2 document-open route. No starter runtime pass claimed. Original user Rhino/GH1 remain open. Progress remains 13/48.

### Slime Intro opens interactively — 2026-11-29

- Bypassed owned file-picker issue by Cancel, then clicking GH2's recent Slime Intro tile. The graph opens successfully in Rhino window 594610 / GH2 title Nuclei4_Slime_Intro, showing all 10 nodes and their connections, with no missing-type dialog. Recent Files.txt confirms the route targets `C:\Nuclei\Nuclei-v4\Nuclei4.GH2\Examples\Nuclei4_Slime_Intro.ghz`.
- Earlier concern about long labels was not substantiated: installed-plugin inspection against the loader-fix output restores the exact visible names Size/X/Y/Z, Voxels/Positions/Count/Speed/Distance/Sensor Angle/Rotation/Deposit/Wander/Colour, and solver voxels/particles/run/step/reset/Max/Pause/settings. These are stored short UserName values, not help descriptions. Log `.codex-temp-gh2-reference/current-starter-labels.log`, script `inspect-current-starter-labels.ps1`. No label source edit needed.
- Right-clicking Solver step exposes parameter menu. Clicking its data + dismissed menu without a verified value editor or iteration result. Do not count a step as executed. No document was saved. Next use a Rhino command probe to open/solve this exact GH2 document and log component errors/iteration/particle output, or use verified UI parameter editing; numerical parity and viewport acceptance remain open. Progress stays 13/48.

### In-Rhino starter execution evidence — 2026-11-29

- Established a repeatable Rhino script route: `_ -RunPythonScript` without the space (actual command `_-RunPythonScript`) plus a task-local .py file. `Rhino.PlugIns.PlugIn.LoadPlugIn(path)` loads the disposable probe; PlugInManager Load did not work. Rhino remembers loaded plugins, so probe registration is local to this verification profile. Probe must have an assembly-level Guid; class Guid alone produced Guid.Empty and prevented loading a second probe. Current successful probe assembly: `.codex-temp-gh2-reference/RhinoMigrationProbe/bin/Release/slime3/RhinoSlimeProbe3.rhp`, assembly Guid a97d7b15-9909-47ce-bf5c-9ee3d71548a2. Build: 2 nullable warnings, zero errors.
- Ran `run_rhino_slime_probe3.py` against the open starter inside Rhino 594610. Log `rhino-gh2-slime-runtime.log` identifies adapter path in GH2-verification-20261129, MVID 5a97f587-6d0e-4530-94c2-aa7249ef2909. It reports INITIAL_ITERATION=0 STATUS=Reset, SEED_PARTICLES=1000, and Completed/no FaultException for components. This proves nonempty initial seeding inside Rhino, not a completed GPU step or extracted output.
- Setting step true then StartWait(Headless) leaves iteration 0. Follow-up `run_rhino_step_expired.py` explicitly expires step and solver; still ITERATION=0 STATUS=Reset FAULT=None. It restores step false and expires it afterward. Result log `rhino-gh2-step-expired.log`. No definitions saved. This is now a repeatable runtime scheduling/input-demand investigation rather than UI access blockage. Inspect the set persistent value, solution phase/cached input, engine and reset state; try document-wide expiration only with these diagnostics. Do not claim first-step success. Original user Rhino/GH1 remain untouched. Progress 13/48.

### First nonempty GPU step verified; starter Reset fixed — 2026-11-29

- Root cause of iteration 0 is V4 behavior: `Solver_GPU.cs` initializes reset=true and leaves Reset without persistent data; GH2 preserves it. Empty Reset therefore continuously resets. The starter omitted an explicit false. No solver default/source behavior was changed.
- `run_rhino_step_reset_false.py` sets the open starter's Reset=False, Step=True, expires these inputs/solver and solves inside Rhino 594610. Result `rhino-gh2-step-reset-false.log`: ITERATION=1 STATUS=Running FAULT=None STEP_RESET_FALSE=True. Previous in-host probe confirms 1000 seeds. This proves one nonempty GPU step, not numerical parity/extracted position counts/viewport acceptance.
- Updated task-owned `Examples/Nuclei4_Slime_Intro.ghz` to persist Reset=False and explain reset pulse in document notes. Backup `.codex-temp-gh2-reference/Nuclei4_Slime_Intro-before-reset-false.ghz`. Save script `fix_starter_reset_false.ps1`, verification `verify_starter_reset_false.ps1`; restore passes 10 nodes/10 wires/Count=1000 and exactly one false Reset value (`starter-reset-false-restore.log`). Source GHZ SHA256 ABFD042205A00F1DC1E8E8E9666DF4365BD69FB7F3A90254412792D211671D8A.
- Rebuilt Release+Yak: 6 existing compatibility warnings, zero errors, log `gh2-starter-reset-package-build.log`. Package `Nuclei-v4/Nuclei4.GH2/bin/Release/net8.0-windows-loader-fix/nuclei4.gh2-4.2.0-rh9_0-win.yak` hash 630D11E542F9700F954C938CE682CED11819D8F53BC8A23ED32A5B3C86666353. The currently open starter is an unsaved runtime test copy; Step restored false and Reset false. Next verify paused extraction and viewport with the corrected saved starter, then exact-source GH1 two-point parity. No definition saved from Rhino. Progress stays 13/48 pending complete tracked acceptance criteria.

### Paused extraction consistency verified — 2026-11-30

- Ran `run_rhino_paused_extraction.py` inside Rhino 594610. Iteration stays 1 and Particle Positions yields 956 finite sample coordinates, Completed/no fault. Initial assertion against 1000 was too strong because that was the pre-step seed count; no code change was made on this assumption.
- Corrected the evidence check to compare against the current solver sink population. `run_rhino_paused_consistency.py` reports ITERATION_BEFORE=1 AFTER=1 POSITION_COUNT=956 LIVE_POPULATION=956 COUNT_MATCH=True PAUSED_EXTRACTION_CONSISTENT=True. Repeated extraction returns the same sample positions without advancing iteration. Log `.codex-temp-gh2-reference/rhino-gh2-paused-consistency.log`. This establishes paused extraction consistency, not GH1 numerical parity or why 44 particles were removed; compare the exact GH1 frame before judging that reduction.
- Preview diagnostics show visible Construct Voxels, voxel preview and particle preview with valid nonempty bounds; trail preview bounds remain empty after one frame. Graph was Inactive while the editor was closed, and Rhino showed no preview. Reopened GH2 (document title Nuclei4_Slime_Intro, solver says Paused) to reactivate it. The GH2 window occupies the captured desktop; attempts to restore/drag it through the parent-bound CUA handle did not expose Rhino's viewport. No visual pass is claimed. Next use supported GH2 activation/document-state APIs or a direct owned-window control and capture the active Rhino viewport. Original user session remains open; no Rhino model/definition saved.
- Working test Rhino window remains 594610; CUA variable `fixed` was rebound after kernel inactivity reset. Current app is GH2 open over Rhino. Progress stays 13/48 until complete tracked acceptance gates pass.

### Active-state viewport follow-up — 2026-11-30

`Document.State` is a supported get/set property in installed GH2 XML docs. Added and ran `.codex-temp-gh2-reference/run_rhino_preview_active.py` after closing the GH2 editor. It sets the open 10-node graph to DocumentState.Active and redraws Rhino. `rhino-gh2-preview-active.log` confirms DOCUMENT_STATE=Active, but CUA screenshot still shows empty Rhino viewports, including no Construct Voxels box. This contradicts the preliminary assumption that inactive state alone explained the blank preview. No visual parity/pass is claimed. Next inspect GH2 global/document preview flags, Rhino-document association and display conduit registration; if using Headless solutions omits display setup, repeat with the supported interactive solution mode. Valid preview bounds and successful particle extraction are established separately. No product source edit was made for this diagnosis. Rhino test window remains 594610, GH2 editor currently closed while graph was explicitly set Active. Progress 13/48.

### Starter preview enabled and visible frame captured — 2026-11-30

- Found the concrete blank-preview cause: open starter `graph.Display.Enabled=False`, while DrawWires=True, DrawMeshes=True and OnlySelected=False. `run_rhino_display_flags.py` sets Enabled=True, activates the graph, expires objects and solves with SolutionMode.Regular. Rhino now visibly renders the purple Construct Voxels boundary, black voxel plane and gray particles. Log `rhino-gh2-display-flags.log`. This supersedes the earlier inconclusive lifecycle diagnosis; no renderer source fix was needed.
- Saved Enabled=True, DrawWires=True, DrawMeshes=True, OnlySelected=False in the task-owned starter along with Reset=False. Backup `Nuclei4_Slime_Intro-before-display-enabled.ghz`. Fresh archive restore passes 10 components/10 wires/Count=1000, RESTORED_RESET_FALSE=True and RESTORED_PREVIEW_ENABLED=True (`starter-display-enabled-restore.log`). Script `fix_starter_display_enabled.ps1` / `verify_starter_display_enabled.ps1`. GHZ hash 21A8E3A78B2DFF204BE09BB8C083DB40E9F728E24092214B23437A5D00E311AB.
- Captured the active perspective viewport via RhinoView.CaptureToBitmap inside Rhino: `.codex-temp-gh2-reference/gh2-slime-first-frame.png`, inspected successfully and shows nonempty particles over the plane. Capture script `run_rhino_capture_first_frame.py`. This is a visible smoke check only; matching GH1 camera/frame/appearance and synchronized median timings remain unverified.
- Release+Yak rebuild passes 6 known compatibility warnings, 0 errors (`gh2-starter-display-package-build.log`), output `Nuclei-v4/Nuclei4.GH2/bin/Release/net8.0-windows-loader-fix`. Refreshed staged GHZ. The corrected starter is ready for a basic user smoke test with the current adapter. Exact GH1 side-by-side, numerical parity, full lifecycle and previews remain acceptance gates; progress remains 13/48.

### Exact-reference GH1 and synthetic whole-graph migration pass — 2026-11-30

- Inside Rhino 594610, loaded V4 dependency Nuclei4.dll has SHA256 1BD798A5E1E5A364FEB383E6298892E95B9F92F4E72A69501CAE798D08EDBFD2 and MVID 8a406ca1-ece4-4334-a662-5212b26885d6, matching the fresh GH1 reference. The probe instantiates the actual GH1 SolverGPU and ParticleGroup parameter from that module beside the current GH2 adapter.
- Ran actual GH2 DocumentIO.Convert1(Total) on a synthetic GH1 graph with ParticleGroup parameter wired to SolverGPU, two payload branches and one empty branch. Corrected a disposable probe error: Connections is indexed, not IEnumerable; resolve its GUID with converted.Objects.FindParameter. No migration product source change was needed.
- Corrected probe builds with 2 nullable warnings / 0 errors: `.codex-temp-gh2-reference/RhinoMigrationProbe/bin/Release/migration4/RhinoMigrationProbe4.rhp`. Use Assembly.LoadFrom for its static helper; no second plugin registration needed. Script `run_rhino_synthetic_migration4.py`. Log `rhino-gh2-synthetic-migration.log`: SYNTHETIC_MIGRATION_PASS=True, MATCH_FRESH_REFERENCE=True, GH2_WIRE_COUNT=1, VALUES=2, PATHS={0}|{2;1}|{4}. This directly verifies one whole-graph custom-parameter reconnection/data path case in Rhino; it does not accept all saved archives or numerical parity.
- Next run saved Slime Intro and Function Voxels through Convert1 against this same exact module, validating endpoints and payloads. Existing EnsureNucleiGh2Loaded helper points to an old output directory; bypass/refresh it rather than loading a second adapter. General probe dumps of GH2 interface-only Name/Id are blank; use concrete parameter Nomen/UserName/InstanceId APIs before relying on those diagnostic columns. The explicit wire/data assertions above are valid. No archives or models saved. Progress remains 13/48.
