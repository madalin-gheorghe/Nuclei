# GH2 Ant Null-Field Seeding Parity

Updated 2026-11-29 11:12 Europe/Bucharest

- Task: GH2-38 bounded parity fix for Construct Ant Particles when the connected voxel input cannot resolve.
- Source of truth: `Nuclei-v4/Nuclei4/ParticleGroup_Constructor_Ant.cs` and shared `ParticleGenerator.CreateFromPointsInField` behavior.
- Change: removed the GH2 null-field early exit. The shared V4 generator now handles null voxel input and GH2 still emits the ant group/count result.
- Verification: focused installed GH2 headless solution completed without faults and emitted one `Nuclei4.ParticleGroup` with `ant=True`, zero particles, and requested count zero (`.codex-temp-gh2-reference/gh2-ant-null-field-empty-seed-final.log`). Serial Release+Yak build passed with 6 dependency compatibility warnings and 0 errors (`gh2-image-mapper-ant-null-final-build.log`). Yak integrity passed with 24 entries, no host assemblies, and the exact fresh GH1 reference (`gh2-image-mapper-ant-null-final-yak-integrity.log`). All exported component constructors passed (`gh2-image-mapper-ant-null-final-constructors.log`).
- Limitation: nonempty seed positions, geometry conversion and Rhino viewport/runtime behavior remain unverified in Rhino.
- Scope: `Nuclei-v4/Nuclei4.GH2/AntWorkflowComponents.cs`; no GH1 edits, GitHub operations, commit, install or publication.

## Exact V4 status text recheck (2026-11-29 18:33 Europe/Bucharest)

- Matched GH2's ant count Remark text to GH1 this.Message = " Ant Particles: " + outputParticles.Count, including the leading space; the GH2 description detail remains available as supplemental help.
- Updated the installed GH2 9.1 headless null-field/empty-seed fixture to assert exact text. Pass: ANT_REMARK= Ant Particles: 0, one output group, ant flag true, zero particles and requested count zero. Harness/log: .codex-temp-gh2-reference/test_gh2_ant_message_parity.ps1, gh2-ant-message-parity.log.
- Fresh isolated Release+Yak build passes (165 existing analyzer/dependency warnings, 0 errors); 41 constructors pass; package integrity passes (24 entries, no host assemblies, exact GH1 embedded reference). Logs: gh2-ant-message-parity-yak-build.log, gh2-ant-message-parity-constructors.log, gh2-ant-message-parity-yak-integrity.log.
- Current RHP/Yak SHA-256: A67B61E1B744B549FBBF4F0E7E0880011A48DEC40C94F07BEFDEADD745E3C9CC / C6D4A44BEF895DDE62F4DA4FAE7F7D4B9CFDD22D449D4044BA0EFBCFE05AAF7C. The Rhino screen capture still mismatches the Rhino accessibility target, so no UI input was sent. Nonempty ant seeding and visual acceptance remain Rhino gates.
