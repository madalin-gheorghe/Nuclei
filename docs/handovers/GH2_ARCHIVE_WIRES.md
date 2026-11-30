# GH2 Saved Archive Wire Migration Handover

Updated 2026-11-29 17:32 Europe/Bucharest

- Task ID: GH2-31; status: investigating.
- Objective: verify actual GH1 archive migration preserves mapped component data, source/target wires, variable port order and GH1 IDs.
- Authorization: full local V4-to-GH2 port. The user has authorized Rhino use for the migration checks; no further confirmation is needed. No GitHub operations, commit, install or publication.
- Contracts: root and `Nuclei-v4/AGENTS.md`, `CODING_GUIDE.md`, `REVIEW_GUIDE.md`, `docs/V4_ARCHITECTURE.md`, `docs/V4_PRESERVATION_CONTRACT.md`; current GH1 archive inventory and `NucleiV4Gh1MigrationTable`.
- Ownership: `Nuclei-v4/Nuclei4.GH2/NucleiGh1VoxelMergeMigrator.cs`, `NucleiV4Gh1MigrationTable.cs`, and task-owned `.codex-temp-gh2-reference` probe scripts/logs. Coordinator owns `docs/ACTIVE_WORK.md` and integrated builds.
- Acceptance: a hostless document migration probe that uses actual migrated archive/component schemas and verifies source connections bind to corresponding GH2 inputs without loss; fix the migration route if feasible. Explicitly separate GH2 DocumentIO/host gates from fixture evidence.
- Starting state: `main`; preserve all unrelated worktree changes. Solver agent owns only solver files.
- Immediate next action: when the selected Rhino 9 window and screenshot correlate, run the existing disposable `NucleiProbeGh2Migration` command once and inspect `.codex-temp-gh2-reference/rhino-gh2-migration-probe.log`. The user has already authorized Rhino use; no further confirmation is needed. It converts in memory, checks Slime Intro, Function Voxels, dynamic Union/Intersection, and synthetic ParticleGroup wire/data mapping against the fresh GH1 reference, and does not save definitions.
- Known gap: hostless rule-level checks validate schema/mode and reveal no direct connections; they cannot prove whether GH2 DocumentIO performs a later global wire reconstruction pass.
- Exclusions: no UI automation, no project package restore mutation, no concurrent builds, and no changes outside owned files.

## Hostless probe checkpoint (2026-11-26 18:46 Europe/Bucharest)

- Attempted actual GH1 `01_Slime Intro.gh` open with GH2 `DocumentIO.Open(path, blockingList, callback)` using the registered Nuclei GH2 plugin. Open fails before document conversion with `Unable to load DLL 'rhcommon_c' or one of its dependencies: A dynamic link library (DLL) initialization routine failed. (0x8007045A)`. Adding Rhino's `System` folder to process PATH did not resolve it. Logs: `.codex-temp-gh2-reference/gh1-slime-intro-migration-check.log` and `gh1-slime-intro-migration-path-check.log`.
- New connected fixture creates a GH1 Union with 4 inputs, one GH1 generic source parameter connected to each; GH1 source counts are 1,1,1,1. Direct custom migrator output has GH2 V1,V2,V3,V4,Mode, but GH2 parameter connection counts are 0,0,0,0,0, and new GH2 InstanceIds differ from old GH1 input ids. Probe/log: `.codex-temp-gh2-reference/verify_gh2_voxel_merge_wire_transfer.ps1`, `gh2-voxel-merge-wire-transfer-check.log`.
- GH2 SDK XML explicitly says `IGH_Component.TransferInputs` transfers input parameter properties. An experiment mapping GH1 input 3 to GH2 input 3 through `Gh1MigrationRule` fails with `has no input at index 3`, because the destination's additional Voxel ports do not exist until the custom migrator adds them after creating the base component. Probe/log: `.codex-temp-gh2-reference/probe_gh2_dynamic_map_rule.ps1`, `gh2-dynamic-map-rule-probe.log`.
- These probes do not establish that archive wires are lost: DocumentIO may reconnect components globally after all migrators run. They also do not prove that the custom rule preserves those connections. No source edits were made; do not claim archive migration complete until a host conversion confirms endpoint preservation.

## Headless GH_Document conversion boundary (2026-11-26 20:10 Europe/Bucharest)

- Installed GH2 SDK reference XML documents non-public static `Grasshopper2.Doc.DocumentIO.Convert1(Grasshopper2.Interop.IGH_Document, Grasshopper2.Doc.Migration.MigrationLevel)` as converting a GH1 document to an inert GH2 document while preserving wires. Reflection confirms the exact method exists on the installed Grasshopper2 SDK; it is not public.
- Tried a minimal in-memory fixture: construct GH1 `Grasshopper.Kernel.GH_Document`, add `Nuclei4.SolverGPU`, connect one generic source parameter to each input, and pass an `IGH_Document` wrapper to `Convert1`. It fails before object addition or conversion because the `GH_Document` static initializer calls `Rhino.RhinoDoc.ActiveDoc`, which invokes `UnsafeNativeMethods.CRhinoDoc_ActiveDocId()` and raises `DllNotFoundException` for `rhcommon_c` initialization (0x8007045A). Probe: `.codex-temp-gh2-reference/probe_convert1_synthetic_solver.ps1`; log `.codex-temp-gh2-reference/convert1-synthetic-solver.log`.
- Retried allocation via `RuntimeHelpers.GetUninitializedObject`; type initialization still fails at `GH_Document..cctor()` with the same native dependency. Log `.codex-temp-gh2-reference/convert1-synthetic-solver-uninitialized.log`.
- No supported headless fixture route was found: the SDK document-conversion entry point requires an `IGH_Document`, but creating the concrete GH1 document required by that wrapper crosses into Rhino native active-document state before `Convert1` can run. This is an observed host boundary, not evidence that migration wires/data fail. Existing direct migrator tests remain rule-level only.
- Follow-up hostless API check (2026-11-27): `IGH_Document` is a concrete wrapper with a public `Object` constructor, not an interface that can be stubbed; it exposes `Underlying`, `FilePath`, `ObjectCount`, `Objects`, and `Wires`. `Convert1` therefore reads an underlying GH1 document/archive representation, and the wrapper constructor alone does not remove the `GH_Document` native initialization requirement. Reflection output is `.codex-temp-gh2-reference/inspect_ighdoc_members.log`. No supported hostless archive-to-document conversion route was discovered.
- Next definitive test requires a real Rhino-hosted GH1 document: call `DocumentIO.Convert1` at `MigrationLevel.Total` for the Slime Intro Solver and 2/3/4-input Union/Intersection cases; assert mapped input/output wires, persisted values, GH2 Solver Tree access, and dynamic port order. No UI was opened, and no source, package, or Git files were changed.

## Migration test guidance and parameter inventory (2026-11-28)

- Corrected the migration table's source comment: hostless direct-rule probes cover component schemas/defaults/values only; whole-document endpoint reconstruction must be verified through Rhino-hosted `DocumentIO.Convert1`. The comment also keeps the two GH1 hidden Particle/ParticleGroup parameter IDs distinct from component IDs. `git diff --check` passes.
- A follow-up audit found the archive coverage script does not independently scan the two custom parameter IDs, even though the earlier archive scan reported no standalone instances. The coordinator is extending that read-only inventory scan; this still will not prove parameter conversion or archive wire transfer.
- The inventory script now checks both hidden parameter GUIDs separately. Rerun log `.codex-temp-gh2-reference/gh1-migration-coverage-params-recheck.log`: 18 archives, 211/211 component instances mapped by the 40 registered rule IDs, 697 input connections, no missing component IDs, and zero standalone `ParticleParameter` or `ParticleGroupParameter` instances. These two IDs are explicitly outside the component rule count. Archive conversion/data/wire transfer and placeholder behavior remain unverified; use the short Rhino-host check in the immediate-next-action section.
- Post-comment serial Release+Yak build passed with 0 warnings/errors (`.codex-temp-gh2-reference/gh2-nov28-migration-guidance-build.log`); all 41 exported GH2 component constructors pass (`gh2-nov28-migration-guidance-constructors.log`). The build does not close GH2-31; only a Rhino-host whole-document conversion can prove endpoint and saved-value transfer.

## Solver schema follow-up (2026-11-26 20:04 Europe/Bucharest)

- Hostless direct migration of the fresh V4 GH1 `SolverGPU` (`Item,Item,List,List`) through the registered table rule creates GH2 `SolverGpu` with eight inputs. The destination access is `Item,Tree,Item,Item,Item,Item,Item,Tree`; the full Particle Groups and Solver Settings Tree schema survives `TransferInputs` for this fixture.
- Migrated defaults are Run=True, Step=False, Maximum Iterations=100000 and Pause=False. Probe/log: `.codex-temp-gh2-reference/test_solver_migration_access.ps1`, `.codex-temp-gh2-reference/solver-migration-access.log`.
- This calls the per-component migration rule directly. All destination connection counts are zero in the fixture, so it does not prove GH2 DocumentIO's global wire reconnection or mapped persistent data. Continue to treat complete GH1 archive conversion as open.

## Migration data review (2026-11-26 20:08 Europe/Bucharest)

- A follow-up direct-rule fixture shows a persistent Boolean on legacy Solver Reset is not present as persistent data on the mapped GH2 Reset input. The evidence is component-only: no document-level conversion pass ran. SDK documentation for `DocumentIO.Convert1` says it migrates all objects while preserving wires; it does not say whether persistent input values are transferred.
- For Union/Intersection, the custom migrator maps the first two ports, creates the remaining GH2 Voxel inputs, then calls `TransferInputs` for the legacy extras. Direct fixture input connection counts are still zero and the fresh port GUIDs differ from legacy GUIDs. Global archive reconstruction remains untested.
- Next action: run actual document conversion on representative SolverGPU and 2–4-input Union/Intersection GH1 archives; assert target IoIds, all source/destination wire endpoints, persisted values, Tree accesses and input order. Current headless attempt stops at Rhino native `rhcommon_c` initialization (`0x8007045A`), so do not treat conversion as verified.
- The coordinator updated `Nuclei-v4/Nuclei4.GH2/README.md` with current package/RHP hashes and explicit limitations. The update was a documentation-only change; no source or package artifacts were rebuilt.

## Rhino plugin-manager route checkpoint (2026-11-27 19:52 Europe/Bucharest)

- No supported hostless archive-conversion route was found. GH2 `IGH_Document.Objects` requires `Grasshopper1.Instance`, supplied by the Rhino GH1 plug-in manager; directly constructing the installed `GrasshopperPlugin` is rejected by Rhino's base `PlugIn` class.
- Separate headless probes remain blocked at Rhino native initialization (`rhcommon_c` 0x8007045A and `RhinoCore()` ZooClient COM 0x80004005). Evidence: `.codex-temp-gh2-reference/probe-fake-ighdoc.log`, `probe-bridge-constructor.log`, `probe-grasshopper-plugin-interop.log`.
- Smallest definitive acceptance check in running Rhino 9.1: invoke `DocumentIO.Convert1(..., MigrationLevel.Total)` on representative archives, then assert mapped component IDs, inputs/outputs and access/order, wire endpoints, and saved values. Direct component-rule tests are not archive-conversion evidence. No UI used for this checkpoint.

## Whole-document migration API re-audit (2026-11-28 15:32 Europe/Bucharest)

- An independent audit of the installed Rhino 9 GH2 SDK confirms `DocumentIO.Convert1(IGH_Document, MigrationLevel)` is non-public and documents migrating all objects while preserving wires. `MigrationCleanup.Run(Document)` is documented to run on a freshly migrated and wired document. This corroborates that wire reconstruction is a whole-document stage after the individual component migrators.
- `IGH_Component.TransferInputs` is documented as transferring input parameter properties. Therefore, zero connection counts in isolated component-rule probes do not establish a whole-document wire loss; those probes do not execute `Convert1` or its cleanup stage.
- Rechecking the installed APIs found no supported hostless route around constructing the GH1 document; `GH_Document` still initializes Rhino's native `rhcommon_c` API. No source changes were made.
- Next definitive test remains `Convert1(..., MigrationLevel.Total)` in Rhino 9 on the actual Slime Intro and variable Union/Intersection examples. Inspect mapped component IDs, every wire endpoint, port order/access and persistent values. Retain the GH1 files unchanged and do not claim migration verified until the host conversion completes.

## Rhino probe preparation (2026-11-28 15:34 Europe/Bucharest)

- Prepared a temporary Rhino command plug-in at `.codex-temp-gh2-reference/RhinoMigrationProbe` to open existing GH1 `.gh` archives through `GH_DocumentIO`, invoke the GH2 total-conversion API, and record component input connection counts. It reads the original archive files and does not save them. Build passed with 0 warnings/errors; log `.codex-temp-gh2-reference/rhino-migration-probe-build.log`.
- This probe has not been loaded or run in Rhino. The next check requires explicit action-time confirmation because it runs a newly built plug-in inside Rhino. No conversion, wire, or value result is yet established.

## Endpoint topology logging update (2026-11-28 17:48 Europe/Bucharest)

- Expanded the temporary command report to list each legacy and migrated component's input nickname, connection count, and connected source parameter/owner identity, instead of counts alone. This lets the in-host run compare specific wire endpoints.
- Build passes 0 warnings/0 errors: `.codex-temp-gh2-reference/rhino-migration-probe-topology-build.log`. The plugin has not been run. The latest CUA availability check showed the Windows lock screen, so no unlock or Rhino interaction occurred.
- At this 17:48 checkpoint, saved-data equality was not yet covered. Digest logging was added in the following update.

## Saved-data digest logging update (2026-11-28 17:50 Europe/Bucharest)

- The probe now also records each GH1/GH2 input's persistent-data count, branch count when exposed, SHA-256 over serialized goo values in order, and first eight values. This supports side-by-side data comparison as well as topology inspection without saving either document.
- Rebuild passes 0 warnings/0 errors; log `.codex-temp-gh2-reference/rhino-migration-probe-topology-build.log`. It still has not run in Rhino. A successful compile is not migration evidence.
- Before invoking this newly built probe in Rhino, request action-time confirmation; it will load the local probe plugin and the current GH2 RHP, read the two named GH1 archives, perform conversion in memory and write only the temporary result log.

## Rhino availability and confirmation request (2026-11-28 18:24 Europe/Bucharest)

- A fresh read-only Rhino 9 inventory found the GH1 `01_Slime Intro` editor and GH2 empty editor open together. The Rhino command history shows `_Open` in progress; no command or document action was taken.
- The current probe project and source were inspected. It opens `01_Slime Intro.gh` and `15_Function Voxels.gh` read-only, invokes total migration in memory, and writes the result only to `.codex-temp-gh2-reference/rhino-gh2-migration-probe.log`; it contains no save call for either source archive.
- Action-time confirmation to load/run this temporary plug-in has been requested and is pending. Do not run it before the user replies. Meanwhile, continue only host-independent repository work.

## Fresh GH1 reference guard (2026-11-28)

- The exact fresh GH1 reference is `C:\Nuclei\Nuclei-v4\Nuclei4\bin\Release\net7.0-windows\Nuclei4.gha`, SHA-256 `1BD798A5E1E5A364FEB383E6298892E95B9F92F4E72A69501CAE798D08EDBFD2`.
- The disposable probe now reports the actual `Assembly.Location` and SHA-256 of `Nuclei4` types in each opened GH1 document; it skips conversion if the loaded assembly does not match the fresh reference. It also checks the reference file against the recorded hash before proceeding.
- Probe build command: `dotnet build .codex-temp-gh2-reference/RhinoMigrationProbe/RhinoMigrationProbe.csproj -c Release -m:1 --no-restore`; result: 0 warnings/0 errors, log `.codex-temp-gh2-reference/rhino-migration-probe-reference-guard-build.log`.
- Independent review found that hashing `Assembly.Location` alone reads the current file on disk and does not prove the in-memory module if the file is replaced after Rhino loads it. The guard now compares the loaded module's `ManifestModule.ModuleVersionId` with the MVID read from the fresh reference PE, while retaining the SHA-256 checks; a mismatch or missing Nuclei4 module skips conversion.
- Build command: `dotnet build .codex-temp-gh2-reference/RhinoMigrationProbe/RhinoMigrationProbe.csproj -c Release -m:1 --no-restore`; result: 0 warnings/0 errors, log `.codex-temp-gh2-reference/rhino-migration-probe-mvid-guard-build.log`.
- Helper check confirms the fresh reference SHA-256 `1BD798A5E1E5A364FEB383E6298892E95B9F92F4E72A69501CAE798D08EDBFD2`, reference PE MVID `8a406ca1-ece4-4334-a662-5212b26885d6`, and independently loaded assembly MVID all match. Script/log: `.codex-temp-gh2-reference/test_gh1_reference_mvid.ps1`, `.codex-temp-gh2-reference/gh1-reference-mvid-helper-check.log`.
- An initial ad hoc PowerShell attempt invoked `GetMetadataReader` as an instance method and failed because it is a C# extension method; the compiled helper above exercises the same PE metadata API and passes.
- The edits and build are host-independent. The existing action-time confirmation requirement still applies before loading or running the probe inside Rhino; confirmation remains pending.

## Synthetic custom-parameter conversion probe (2026-11-29 10:36 Europe/Bucharest)

- Extended the temporary command plugin so one short Rhino run also builds an in-memory GH1 graph using the fresh-reference `ParticleGroupParameter`, with two saved values on `{0}` and `{2;1}` plus an empty `{4}` branch, connected to the GH1 Solver GPU Particles input.
- It invokes `DocumentIO.Convert1(..., MigrationLevel.Total)` and asserts the GH2 Solver GPU's mapped Particle Group input has one connected GH2 Generic Parameter, the two original values, and all three branch paths. It logs the migrated endpoints and data summary alongside the existing Slime Intro and Function Voxels archive checks.
- Build passes 0 warnings/errors: `.codex-temp-gh2-reference/rhino-migration-probe-custom-parameter-build.log`. The command has not been run in Rhino. It writes only `.codex-temp-gh2-reference/rhino-gh2-migration-probe.log` and does not save the source or synthetic graph.
- Next: when the user is not using the computer and the correct Rhino surface is available, run `NucleiProbeGh2Migration` once and inspect the result log. Preserve the current action-time confirmation requirement; no live Rhino action is implied by this build.

## Rhino availability update (2026-11-29 10:42 Europe/Bucharest)

- The user has already authorized Rhino use for the migration checks; do not treat the old pending-confirmation text above as current authorization state.
- Current UI observation found Rhino 9 with both GH1 `01_Slime Intro` and a GH2 empty document. Rhino command history shows `_Open` active. No UI command was sent and neither graph was changed, to avoid interrupting the user's current computer use.
- Next action: once `_Open` completes and the Rhino surface is free, run the prepared `NucleiProbeGh2Migration` once, then read `.codex-temp-gh2-reference/rhino-gh2-migration-probe.log`. The probe checks two archives plus a synthetic ParticleGroup wire/payload/branch reconnection and writes only its temp log.
- Follow-up CUA capture at 10:43 showed an app mismatch: Rhino accessibility state was returned while the screenshot displayed Edge/LinkedIn. No input or plugin load was attempted. Do not use this CUA session for Rhino control until the selected app and screenshot correlate; investigate Rhino MCP or resume only with a reliable Rhino target. The user has already authorized these checks.

## Latest short Rhino availability check (2026-11-29 11:37 Europe/Bucharest)

- Read-only inventory still lists the Rhino 9 `Grasshopper - 01_Slime Intro` window and an untitled Rhino 9 window. Selecting the reported GH1 window and requesting its accessibility/screenshot state returned no accessibility tree and two fully black screenshots. No click, keystroke, plugin load, or document action was sent.
- Rhino MCP is not exposed in the current tools. The conversion probe remains built and ready, and the user's prior Rhino authorization persists. Resume only when CUA provides a screenshot that visibly matches the selected Rhino 9 window; keep the probe short and read-only.

## Desktop availability recheck (2026-11-29 16:57 Europe/Bucharest)

- The prepared read-only `NucleiProbeGh2Migration` remains the only definitive whole-document wire/value check. A short CUA recheck returned Rhino/Grasshopper text for the requested window while both screenshot surfaces showed Bambu Studio and its active print. No click or command was sent. This surface mismatch is concrete; retry the Rhino probe only when the screenshot visibly matches the selected Rhino 9 window. Rhino use remains user-authorized; avoid interacting with the unrelated active print.
- Independent archive-conversion audit reconfirmed there is no supported headless substitute: all GH1 `GH_Document`/`DocumentIO.Convert1` routes fail before conversion at Rhino native initialization (`rhcommon_c`, 0x8007045A). Component-level probes cannot establish document-wide wire reconnection. No source change is indicated until host evidence exists.

## Mapped persistent-input transfer gap (2026-11-29 17:32 Europe/Bucharest)

- Task ID GH2-31; status implementing. Expected behavior: for every supported GH1 component map, retain each mapped legacy input's saved persistent values, ordered branch paths and empty branches. Preserve GH2 constructor defaults/WithValue data when a legacy input has no serialized tree. Special migrations must transform saved data exactly as they transform connected values; legacy Voxel Settings Slime Gradual maps as `1-x`.
- Evidence: GH2-26's direct GH1→GH2 Union/Intersection matrix proved all mapped persistent trees are empty after base `Gh1MigrationRule` migration unless explicitly copied; its shared read helper now preserves them for merge inputs. The current shipped archive scan `.codex-temp-gh2-reference/gh1-mapped-persistent-inputs.log` records `14_3D Intro.gh` Voxel Preview input `max` (index 3, no sources) as persistent double `100` at lines 2101-2105. Current V4 `Preview_Voxel.cs` default and GH2 `Gh2VoxelPreviewComponent.cs` default are both `1`, so losing the saved value changes preview behavior. The full scan counts 579 mapped inputs with persistent data.
- Planned task-owned source: reusable component-input migration wrapper/helper plus `NucleiGh1VoxelAttractorMigrator.cs`, `NucleiGh1VoxelSettingsSlimeMigrator.cs` and `NucleiGh1SolverMigrator.cs` only where specialized mapping needs copying/transformation. `NucleiGh1VoxelMergeMigrator.cs` already copies its mapped and dynamic data. Coordinator owns `NucleiV4Gh1MigrationTable.cs`, this handover and `docs/ACTIVE_WORK.md`. No GH1 source/archive edits, GitHub operations, publication or Rhino UI in this slice.
- Immediate next action: complete focused direct tests for exact Voxel Preview max=100, typed point/curve/mesh attractor inputs, current/pre-Gradual/legacy-order Slime Settings inputs and a standard identity component; confirm seeded GH1 paths/items before interpreting destination. Then implement explicit-map persistent copying, retain no-data constructor defaults, transform legacy Gradual persistent values, and rerun those tests plus the existing 18-case GH2-26 matrix, 41 constructors, Slime Intro and Yak integrity.
- Rhino acceptance remains necessary after source checks: run the prepared hash/MVID guarded `NucleiProbeGh2Migration` command against original GH1 archives, inspect mapped values and wire endpoints, then verify the Slime Intro in GH2. The current UI surface is not matched (CUA shows Bambu Studio under Rhino AX state), so no Rhino input has been sent.
## Mapped persistent-input transfer implementation checkpoint (2026-11-29 17:46 Europe/Bucharest)

- Added `NucleiGh1ComponentDataMigrator` to copy mapped GH1 input PersistentData into the migrated GH2 ports, preserving ordered paths and empty branches. It skips truly absent legacy trees so GH2 constructor defaults and custom `WithValue` defaults remain intact. Identity and Explicit migration rules plus the custom Point/Curve/Mesh Attractor rules now use the wrapper.
- `NucleiGh1VoxelSettingsSlimeMigrator` now uses its schema-specific map through the wrapper and applies `1-x` to persistent legacy `Gradual` data at original index 3 and normalized legacy index 2. This transform is implemented but a valid focused runtime fixture has not yet verified it.
- Corrected Mesh Attractor's destination IoId typo found during migration-table construction.
- Serial Release+Yak build passes with 9 existing NuGet compatibility warnings and 0 errors: `.codex-temp-gh2-reference/gh2-31-persistent-input-build.log`.
- Direct preview migration check: a fresh GH1 Preview Voxel with exactly one unconnected `max=100` item transfers value 100 to GH2. Additional cases preserve path `{2;1}`, empty path `{4}`, and retain GH2 default 1 when GH1 persistent data is cleared. Log/script: `.codex-temp-gh2-reference/gh2-31-identity-persistent-transfer.log`, `.codex-temp-gh2-reference/test_gh2_identity_persistent_transfer.ps1`.
- Agent fixture attempts for geometry-valued inputs and an initial Slime fixture were inconclusive; no claims are made for those. Next: create a narrow valid Slime input fixture for persistent `Gradual`, then verify typed point/curve/mesh data where practical and run prepared `DocumentIO.Convert1` in Rhino when a correctly matched UI surface is available. This remains part of GH2-31. Overall progress remains 13/48 (27%).

### Slime persistent Gradual probe update (2026-11-29 17:48 Europe/Bucharest)

- Focused normalized legacy schema fixture passes: GH1 input named `Gradual`, saved value 0.25 at normalized input index 2, migrates to GH2 `Falloff` value 0.75 (`.codex-temp-gh2-reference/gh2-31-slime-gradual-persistent.log`). This verifies the wrapper transform for the normalized legacy path. The original pre-normalization index-3 schema is normalized by the V4 component before migration and was not independently seeded in this fixture.
- Point/curve/mesh geometry Goo value copying remains unverified. The generic wrapper uses the same Goo `Value` reflection and path reconstruction; current direct regression covers Number typed trees and empty branches only.
- Latest artifact hashes after GH2-31 source changes: RHP `418E525D13DE6ED672151BB035E1AA748D79122D01211DFD346FAE1D06D1A4C0`; Yak `923580EE87A64444A3D1FC3AB0872CD2CA1C84E2CC97A9A1CE74206C1951FEC2`.

## Shared GH1 persistent input migration follow-up (2026-11-29 18:04 Europe/Bucharest)

- Shared tree reader now converts `System.Drawing.Color` values to `Grasshopper2.Types.Colour.Colour.FromGdi` before inserting values. Direct GH1 `Param_Colour` probe passes exact alpha/RGB equality: `.codex-temp-gh2-reference/gh2-31-color-value-conversion.log`.
- The shared component wrapper now throws for invalid destination map indices instead of silently discarding data. It still skips missing source ports, since older GH1 schemas can omit ports.
- Solver GPU migration is wrapped with `(legacy,Gh2)` inputs `(0,4),(1,0),(2,1),(3,7)`, preserving persistent Voxel/ParticleGroup/Reset/Settings trees when present; Reset/settings direct regression passes.
- Typed GH_Point and number/value/default/empty-path checks pass. Slime normalized legacy `Gradual=0.25` maps once to GH2 `Falloff=0.75`. Curve/Mesh geometry Goo copying and original-order Slime direct fixture remain unverified.
- Latest serial Release/Yak build log: `.codex-temp-gh2-reference/gh2-31-final-build.log` (6 dependency compatibility warnings, 0 errors). All 41 exported component constructors pass, Slime Intro archive restores 10 components, 10 wires, Count=1000, and Yak integrity passes with 24 entries, no host assemblies, and exact fresh GH1 embedded reference. Current RHP/Yak SHA-256: `D350B6D443F2418C1AF87A2609521874DF3148BFA63BCCB24EE184FCC803729A` / `732C03623E92ED1C9FF75D7455E7E55A2AE22FD5F70776935F573DFD9AF9E3CE`.
- Rhino whole-document `DocumentIO.Convert1`, wires, and live canvas remain unresolved. CUA could read Rhino AX but screenshot output was black; no computer input was sent. Retry in a short session only when a reliable viewport screenshot is available.

### Latest Rhino surface check (2026-11-29 18:28 Europe/Bucharest)

- User authorization for brief Rhino use persists. CUA selection for Rhino 9 `Grasshopper - 01_Slime Intro` returned expected GH accessibility text, but both screenshots showed a Formula 1 racing image in a photo viewer. No UI input was sent. Retry archive conversion and canvas checks only when the selected Rhino window and captured screenshot visibly agree.

### Direct mapped-type coverage update (2026-11-29 18:12 Europe/Bucharest)

- Point Attractor fixture migrates all mapped inputs: sentinel Voxel value, Point3d, min 0.25, max 2.5, invert true, and point paths `{2;4}` plus empty `{9}`. Menu mode cases pass GH1 Minimum/Maximum/Average/none → GH2 `0/1/2/-1`. Complete log `.codex-temp-gh2-reference/gh2-31-attractor-persistent-migration.log`; script `test_gh2_attractor_persistent_migration.ps1`.
- Solver direct fixture migrates persistent Voxel string and ParticleGroup object trees (with nested and empty paths), Reset=true and all three ordered Settings strings. Complete log `.codex-temp-gh2-reference/gh2-31-solver-all-persistent-migration.log`; script `test_solver_migration_all_persistent_gh2_31d.ps1`.
- Typed Point3d fixture confirms `{2;4}`/empty `{9}` tree preservation. Color reader fixture confirms GDI ARGB (125,220,255,0) converts exactly to GH2 Colour including alpha.
- Curve test remains inconclusive: `GH_Curve()` fixture yielded a null Value; it did not assert migrated value type/content. Mesh test was blocked before migration by `rhcommon_c` initialization `0x8007045A`. Curve/Mesh geometry trees still need an in-Rhino fixture or real valid host geometry values. The original-order Slime settings schema has not been independently seeded; V4 normalizes legacy input names before its current migrated state.

### Voxel Preview component color migration (2026-11-29 18:16 Europe/Bucharest)

- Added a direct component-level regression through current GH1 Preview Voxel → GH2 migration: one custom saved GH1 ARGB color `(125,220,255,0)` at input 4 arrives as GH2 `Grasshopper2.Types.Colour.Colour`, equal to `Colour.FromGdi`, at path `{0}`. Log `.codex-temp-gh2-reference/gh2-31-preview-color-component-migration.log`; fixture `.codex-temp-gh2-reference/test_gh2_preview_color_component_migration.ps1`.
- This closes the mapped GH1 color conversion integration check for Voxel Preview. Slime/Ant component-specific color ports share the same helper, but Slime Particle Group’s manual proxy registration in the synthetic hostless migration harness previously failed before the data helper; actual Slime archive loading and all 41 constructors pass.
- Curve and Mesh typed Goo trees remain unverified until valid RhinoCommon geometry can be constructed in a Rhino host.

### Direct Curve-construction host boundary (2026-11-29)

- The hostless Curve migration fixture previously used an empty `GH_Curve`, so it could not verify non-null value copying. A fresh minimal probe now shows constructing `Rhino.Geometry.LineCurve` itself fails before wrapping with `rhcommon_c` initialization error `0x8007045A`; log `.codex-temp-gh2-reference/rhino-curve-native-init.log`.
- Do not treat this as a product migration failure or a passing geometry test. A valid typed Curve/Mesh payload and whole-document `DocumentIO.Convert1` still require the prepared Rhino-host probe when the selected Rhino window has a matching screenshot. No UI input or source-document changes were made.

### Exact-reference GH1 and synthetic whole-graph migration pass — 2026-11-30

- Inside Rhino 594610, loaded V4 dependency Nuclei4.dll has SHA256 1BD798A5E1E5A364FEB383E6298892E95B9F92F4E72A69501CAE798D08EDBFD2 and MVID 8a406ca1-ece4-4334-a662-5212b26885d6, matching the fresh GH1 reference. The probe instantiates the actual GH1 SolverGPU and ParticleGroup parameter from that module beside the current GH2 adapter.
- Ran actual GH2 DocumentIO.Convert1(Total) on a synthetic GH1 graph with ParticleGroup parameter wired to SolverGPU, two payload branches and one empty branch. Corrected a disposable probe error: Connections is indexed, not IEnumerable; resolve its GUID with converted.Objects.FindParameter. No migration product source change was needed.
- Corrected probe builds with 2 nullable warnings / 0 errors: `.codex-temp-gh2-reference/RhinoMigrationProbe/bin/Release/migration4/RhinoMigrationProbe4.rhp`. Use Assembly.LoadFrom for its static helper; no second plugin registration needed. Script `run_rhino_synthetic_migration4.py`. Log `rhino-gh2-synthetic-migration.log`: SYNTHETIC_MIGRATION_PASS=True, MATCH_FRESH_REFERENCE=True, GH2_WIRE_COUNT=1, VALUES=2, PATHS={0}|{2;1}|{4}. This directly verifies one whole-graph custom-parameter reconnection/data path case in Rhino; it does not accept all saved archives or numerical parity.
- Next run saved Slime Intro and Function Voxels through Convert1 against this same exact module, validating endpoints and payloads. Existing EnsureNucleiGh2Loaded helper points to an old output directory; bypass/refresh it rather than loading a second adapter. General probe dumps of GH2 interface-only Name/Id are blank; use concrete parameter Nomen/UserName/InstanceId APIs before relying on those diagnostic columns. The explicit wire/data assertions above are valid. No archives or models saved. Progress remains 13/48.
