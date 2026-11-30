# GH2 Saved Definition Migration Coverage Audit

Updated 2026-11-29 10:33 Europe/Bucharest

- Task IDs: GH2-23 and GH2-31; status: verifying / investigating.
- Objective: compare Nuclei component IDs in existing GH1 definition archives against the IDs registered by the current GH2 plugin migration table.
- Authorization: read-only archive inspection and local installed GH2 headless registration; no Rhino UI, install, GitHub operation or publication.
- Source: `Nuclei-v4/Nuclei4.GH2/NucleiV4Gh1MigrationTable.cs`; current Release RHP; 18 `.gh` files under `Nuclei Definitions/v4`.
- Evidence: `.codex-temp-gh2-reference/verify_gh2_migration_registration.ps1` → `.codex-temp-gh2-reference/gh2-migration-registration-recheck.log`; archive audit `.codex-temp-gh2-reference/audit_gh1_migration_coverage.ps1` → `.codex-temp-gh2-reference/gh1-migration-coverage-recheck.log`.
- Audit correction: the prior audit parsed only `AddIdentity`/`Explicit` source text, omitting custom migrator IDs (Solver, Union and the V4 Slime Settings rule), which created false missing-ID reports. The harness now consumes the freshly registered `MIGRATOR_ID` set from the current GH2 plugin.
- Result: installed GH2 9.1 registers 40 migrators. Across 18 archives the scanner found 211 Nuclei component instances, all 211 IDs covered, 27 distinct component IDs, and 697 recorded input connections. `MISSING_COMPONENT_IDS` is empty.
- Limitation at the initial 2026-11-27 checkpoint: that audit did not enumerate standalone custom parameter objects or run Rhino `DocumentIO.Convert1`. The 2026-11-29 follow-up below adds two custom parameter rules and a separate archive scan confirming zero standalone instances in these 18 definitions; direct-rule data checks pass. Whole-document wire reconnection, archive-level values, output type conversion, and placeholder behavior remain unverified under GH2-31.
- Next action: use the agreed short Rhino-host session to convert representative Slime Intro, Union/Intersection variable-port, image-mapper and voxel-settings archives; assert all source/destination endpoints and saved data.

## Custom parameter rule follow-up (2026-11-29)

- The adapter now registers 42 rules: the 40 component rules above plus GH1 Particle (`9247c2b8-6a33-4f72-b385-ddd1a1e25323`) and ParticleGroup (`e480f2e7-279f-4b31-a16e-ca5058446daa`) parameter rules, both migrated as GH2 Generic Parameters.
- Installed GH2 9.1 direct-rule checks preserve names/descriptions, custom nicknames, Item/List/Tree access, modifiers, Particle and ParticleGroup payloads, and ParticleGroup `{0}` / `{2;1}` branch paths plus an empty `{4}` branch. Build/package and 41 component constructor checks pass.
- Re-run against the latest 42 registration IDs: 18 saved definitions contain 211/211 mapped Nuclei component instances and 697 input connections, with no standalone custom Particle/ParticleGroup parameters. Log `.codex-temp-gh2-reference/gh2-standalone-parameter-migration-coverage.log`.
- The direct parameter rule does not verify `DocumentIO.Convert1` topology, global wire reconnection, or real Rhino payload behavior. Those remain GH2-31 host checks.
