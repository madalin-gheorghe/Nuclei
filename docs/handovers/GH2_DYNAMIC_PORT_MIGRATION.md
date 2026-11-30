# GH2 Dynamic Port Migration Handover

Updated 2026-11-29 17:20 Europe/Bucharest

- Task ID: GH2-26; status: verifying.
- Objective: preserve GH1 Voxel Selection Union saved inputs and merge mode when migrating to GH2, including archives with 2–4 variable voxel inputs.
- Authorization: part of the user-authorized full local V4-to-GH2 port. No Rhino UI, GitHub operation, commit, install or publication.
- Contracts/source: root and `Nuclei-v4/AGENTS.md`; `Nuclei-v4/CODING_GUIDE.md`; `Nuclei-v4/REVIEW_GUIDE.md`; `docs/V4_ARCHITECTURE.md`; `docs/V4_PRESERVATION_CONTRACT.md`; `docs/V4_VOXEL_PREVIEW_GOLDEN_MASTER.md`; current V4 `Voxels_OR.cs` and GH2 `Gh2VoxelSelectionComponents.cs`.
- Acceptance: archive-derived input count/order and Average/Minimum/Maximum state map to a GH2 Voxel Union with the same number of Voxel inputs and matching mode; no connected input is lost. Add a repeatable hostless rule-level check and build. Full DocumentIO migration and GH2 host execution remain separate host gates.
- Starting branch/revision: `main` / `origin/main`. Preserve all existing worktree changes. Task-owned files: new `NucleiGh1VoxelUnionMigrator.cs`, `NucleiV4Gh1MigrationTable.cs`, and if necessary `Gh2VoxelSelectionComponents.cs`; this handover and `docs/ACTIVE_WORK.md` owned by coordinator.
- Evidence: all 18 V4 `.gh` archives parse with GH_IO; current scan finds 211 component instances, 27 archived component IDs, 697 input connections. The 12 saved Union instances have 2–4 inputs stored under `Container/ParameterData`; current table's 2-input identity map would omit extra input connections. GH1 `Voxels_OR.cs` exposes `min`, `max`, `average`; `ParameterData` stores `Average`, `Maximum`, `Minimum` flags.
- Immediate next action: re-establish a clean restore graph and compile the integrated GH2 adapter; then verify actual converted archive wiring and saved data in a GH2 host.
- Exclusions: no Rhino UI or computer control; no unrelated component or rendering changes; no claim of full archive conversion until host run.
- Verification plan: create a hostless component/migrator fixture for 2, 3 and 4 GH1 inputs and each saved mode, assert output mappings and GH2 port schemas; then serial Release build with `BuildYakPackage=false`. Log under `.codex-temp-gh2-reference/`.
- Remaining risks: fixture checks do not prove actual source wires map to extra variable inputs or that user-renamed input labels survive. GH2 host conversion remains unverified.

## Verification checkpoint (2026-11-26 18:36 Europe/Bucharest)

- Repeatable hostless fixture completed all 18 combinations (Union/Intersection × 2/3/4 inputs × Average/Minimum/Maximum); every destination had the matching Voxel input count plus Mode, and mode values remained 0/1/2. Log: `.codex-temp-gh2-reference/gh2-dynamic-merge-migration-check.log`.
- The check verifies schema and mode values only. It does not assert GH1-to-GH2 wire preservation, component nicknames, DocumentIO archive conversion, or GH2 execution. User-renamed dynamic port labels remain unverified and may be a parity gap.
- Integrated build attempt could not compile because current `obj/project.assets.json` contains `NU1301` for inaccessible NuGet service index; both `--no-restore` variants stop before compilation. Earlier isolated source build passed before agent restore attempts. Next: try offline/ignore-failed-sources restore using the existing package cache, then serial build. If restore remains unavailable, leave verification open and report the environmental blocker.
- Restore recovery attempts also failed before compilation with exit code 1 while traversing the GH2/Core project-reference graph, with no MSBuild diagnostic beyond `Build FAILED` and zero reported errors. Captured in `.codex-temp-gh2-reference/gh2-targeted-local-restore-diag.log`; follow up on SDK project graph restore separately.


## Investigation checkpoint (2026-11-26 18:13 Europe/Bucharest)

- GH2 SDK XML documents `Gh1MigrationRule` explicit index maps, `WithValue`, and `Dropping`; `IGH_Component` exposes `UnderlyingObject`, `InputCount`, and `TransferInputs`.
- GH2 merge components create a dynamic Voxel input immediately before Mode; hostless `DoCreateParameter(Side.Input, 2, null)` produces V1, V2, V3, Mode.
- Hostless base migration probe: a four-input GH1 `Voxels_OR` migrated with the existing two-input identity rule produced only GH2 V1, V2, Mode; two extra inputs were lost. Log `.codex-temp-gh2-reference/gh2-union-migration-probe.log`.
- GH1 Union and Intersection both support variable inputs (minimum two) and persist `min`, `max`, `average` flags. Both use V4 priority Minimum > Maximum > Average. GH2 merge input order is V1,V2,Mode, followed by dynamic V3+ inputs inserted before Mode.
- Current archive inventory: 18 `.gh`, 211 instances, 27 distinct archived component IDs, 697 input source references; Union appears 12 times with 2–4 inputs. The migration table contains 40 component IDs, and source inventory confirms 40/40 have GH2 IoId classes and migration entries.

## Implementation checkpoint (2026-11-26 18:20 Europe/Bucharest)

- Added `NucleiGh1VoxelMergeMigrator` and replaced fixed identity rules for Union and Intersection.
- Migrator uses the legacy `min`/`max` fields (V4 priority Minimum > Maximum > Average), sets the GH2 `Mode` input to 1/2/0, permits old dynamic inputs through the base rule, creates matching GH2 Voxel inputs before Mode, then copies extra GH1 input metadata/identity via `IGH_Component.TransferInputs`.
- First build attempt failed because `Gh1MigrationRule.Migrate` is an explicit `IMigrateComponent` implementation; fixed with the interface cast. Release rebuild passed, 0 errors, 8 existing NU1701 warnings. Log: `.codex-temp-gh2-reference/gh2-dynamic-merge-migrator-build.log`.
- Hostless four-input Union probe passed schema creation: GH2 inputs V1,V2,V3,V4,Mode. With GH1 Minimum flag true, GH2 Mode persistent data contains one item and the next probe resolves its value as 1. Log `.codex-temp-gh2-reference/gh2-union-migration-probe.log`.
- Next: run parameterized 2/3/4-port Union and Intersection cases in all three merge modes; assert migrated GH2 input InstanceIds match GH1 source parameter InstanceIds and Mode value matches. Then inspect any connected wire test feasible without Rhino document conversion.

## Compile recovery (2026-11-26 18:38 Europe/Bucharest)

- Offline temporary assets compile passed with 0 warnings/errors; exact command and scope are recorded in `docs/ACTIVE_WORK.md` and `.codex-temp-gh2-reference/gh2-parallel-audits-integrated-build.log`.
- GH1 variable input wire/value migration still needs actual document conversion and GH2 host verification.

## Nickname preservation checkpoint (2026-11-27 19:42 Europe/Bucharest)

- The direct component fixture exposed that GH1 custom `NickName` values were replaced by GH2-generated V1/V2/... labels on both fixed and dynamic input ports.
- `NucleiGh1VoxelMergeMigrator` now copies each saved GH1 input nickname to the corresponding GH2 input `UserName` after creating the variable ports and transferring extra inputs. Normal V4 defaults remain V1/V2/... because the GH1 parameters use those nicknames.
- Integrated Release+Yak build passed with 0 warnings and 0 errors; log `.codex-temp-gh2-reference/gh2-merge-nickname-migration-yak-build.log`. Current RHP/Yak SHA-256: `5C0D731FDFE936CB534F112868AFAB66FD45DD8CE00793A4DEB8A19DC7F63028` / `FE3B0E78B9EA8ABFF2E19542218DDACCF44D2D4703356EE04BC7AA58FCCA77D1`.
- The repeatable fixture now asserts every port nickname as well as input count and saved mode. Union/Intersection × 2/3/4 inputs × Average/Minimum/Maximum passes all 18 cases. Log `.codex-temp-gh2-reference/gh2-dynamic-merge-nickname-migration-check.log`. Current RHP constructors pass 41/41; log `.codex-temp-gh2-reference/gh2-merge-nickname-current-constructors.log`.
- This is direct component-rule evidence, not GH1 `DocumentIO.Convert1` proof. Global archive wire reconnection, saved data, full graph conversion and actual Rhino canvas labels remain GH2-31/UI gates.

## Saved persistent-input migration gap (2026-11-29 17:12 Europe/Bucharest)

- Task ID GH2-26; status verifying. Expected behavior: preserve every GH1 Union/Intersection Voxel input's saved persistent data values, branch paths and empty branches while retaining input count/order, custom nicknames, merge mode and wire mappings.
- Confirmed before any source edit using the current built adapter and exact GH1 V4 assembly: all 18 Union/Intersection × 2/3/4 inputs × Average/Minimum/Maximum cases preserve schema, labels and mode, but lose all GH2 input `PersistentDataWeak` values and paths. The harness verifies the GH1 seed for every port before migration: 54 port trees, each with three distinct GH_ObjectWrapper values across `{port;1}`, `{port;3}` and an empty `{port;7}` branch; 54/54 destinations are empty. Full log `.codex-temp-gh2-reference/gh2-merge-persistent-tree-matrix.log`; runner `.codex-temp-gh2-reference/audit_gh2_merge_persistent_tree_matrix.ps1`.
- Exact invocation from `C:\Nuclei`: `pwsh -NoProfile -File .codex-temp-gh2-reference/audit_gh2_merge_persistent_tree_matrix.ps1 2>&1 | Tee-Object -FilePath .codex-temp-gh2-reference/gh2-merge-persistent-tree-matrix.log | Select-String 'SEED=Union/2/0|VALUE_LOSS|PATH_LOSS|PASS=|TOTAL_CASES|Exception'`. `Tee-Object` retains the complete run; filtered console output is not the full transcript. Final run completes `TOTAL_CASES=18` without seed/parser errors.
- Task-owned production files: `Nuclei-v4/Nuclei4.GH2/NucleiGh1VoxelMergeMigrator.cs` and `Nuclei-v4/Nuclei4.GH2/NucleiGh1GenericParameterMigrator.cs` (reuse the existing GH1 persistent-tree reader rather than duplicate branch conversion). Coordinator owns this handover and `docs/ACTIVE_WORK.md`. No GH1 source changes, archive rewrites, Rhino UI, package publication or GitHub operations.
- Fix is implemented and verified. Immediate next action: when Rhino is visibly available, run the prepared GH1-to-GH2 DocumentIO conversion/wire probe and verify saved input tree values in converted definitions; until then continue other independent hostless GH2 port checks.
- Scope limit: direct rule-level persistent data now has a proven loss. Whole-document GH1 DocumentIO conversion/wire reconstruction and actual Rhino graph execution remain GH2-31 host gates. If the fix regresses, revert only the two task-owned production edits.
## Persistent-input fix verification (2026-11-29 17:20 Europe/Bucharest)

- Made `NucleiGh1GenericParameterMigrator.ReadPersistentData` reusable and applied its path-preserving GH1 `PersistentData` conversion to each mapped and dynamic Union/Intersection input after destination ports are created/transferred. No GH1 source or archive was edited.
- Hardened the direct rule-level matrix to throw on any value/path mismatch. Current Release+Yak build succeeds with 0 warnings/0 errors; command: `dotnet build Nuclei-v4/Nuclei4.GH2/Nuclei4.GH2.csproj -c Release -m:1 --no-restore -p:ProjectAssetsFile=C:\Nuclei\.codex-temp-gh2-reference\obj\project.assets.json -p:BuildProjectReferences=false -p:BuildYakPackage=true -p:SkipGrasshopperInstall=true`; log `.codex-temp-gh2-reference/gh2-26-persistent-data-fix-build.log`.
- Fresh matrix command: `pwsh -NoProfile -File .codex-temp-gh2-reference/audit_gh2_merge_persistent_tree_matrix.ps1 2>&1 | Tee-Object -FilePath .codex-temp-gh2-reference/gh2-26-persistent-data-fix-matrix.log | Select-String 'VALUE_PASS|PATH_PASS|PASS=|TOTAL_CASES|Exception'`. Result `TOTAL_CASES=18`, every input value/path and empty branch matches, and all mode/schema/nickname assertions pass.
- Additional checks pass: `test_nuclei_generic_parameter_migration.ps1` (`NUCLEI_CUSTOM_PARAMETER_RULES_PASS=True`, including ParticleGroup branches `{0}|{2;1}|{4}`); `verify_gh2_component_constructors.ps1` (41/41); `verify_gh2_slime_intro_shortnames.ps1` (49 ports, zero short-name mismatches); `verify_gh2_slime_intro_current.ps1` (10 components/10 wires/Particle Count=1000); `verify_gh2_yak_integrity.ps1` (24 entries, no host assemblies, exact fresh GH1 reference SHA `1BD798A5E1E5A364FEB383E6298892E95B9F92F4E72A69501CAE798D08EDBFD2`). Follow-up logs: `.codex-temp-gh2-reference/gh2-26-generic-migration-recheck.log`, `gh2-26-constructors-recheck.log`, `gh2-26-slime-intro-recheck.log`, `gh2-26-slime-intro-current.log` and `gh2-26-yak-integrity-recheck.log`.
- Current RHP/Yak SHA-256: `0A67D0FB9E3D6463E7DCD11F46104FE8C666DCDC80FD8F0AE18C584F1959F10B` / `31B3E1186CF69B9AFBBD9B6450358B9B7A66AA2B53AA32FF9A3A864F5737AAA1`.
- Limitation: this proves direct component migrator handling of persistent values, paths, and empty branches. It does not prove complete GH1 DocumentIO conversion or wire reconnection; those remain in GH2-31 and require Rhino 9.