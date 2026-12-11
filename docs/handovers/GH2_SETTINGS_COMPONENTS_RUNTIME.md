# GH2 Settings Components Runtime Handover

Updated 2026-11-29 09:38 Europe/Bucharest

- Tasks: GH2-18 (Death/Division/Population Settings) and GH2-20 (Solver Iterations); status: component Process and defaults verified through installed GH2 9.1 headless solution.
- Objective: execute settings producers, confirm V4 token strings and defaults, and exercise population probability/frequency clamps.
- Authorization: local Nuclei V4 to GH2 verification. No Rhino UI, install, GitHub operation, commit, or publication.
- Harness: `.codex-temp-gh2-reference/test_gh2_settings_components.ps1`; log `.codex-temp-gh2-reference/gh2-settings-components-headless.log`.
- Cases: configured and default cases for Iterations, Death, Division and Population all report `Completed` with no faults.
- Verified configured output: `SolverSettings 17`; `DeathSettings True 6 2 1 8 4`; `DivisionSettings True 8 3 2 11 6`; `PopulationSettings 5 10 1 0 1` (probabilities 1.4 and -0.2 clamp to 1 and 0; frequency 0 clamps to 1).
- Verified defaults: `SolverSettings 1`; `DeathSettings False 10 3 0 10 5`; `DivisionSettings False 10 3 0 10 5`; `PopulationSettings 100 20000 0 0 1`.
- Result: `GH2_SETTINGS_COMPONENTS_HOSTLESS=PASS`. This covers actual GH2 component Process and formatted strings; it does not test the GPU solver's dynamic population, which remains GH2-39's nonempty Rhino/GPU gate.

## 2026-11-29 required-input parity follow-up

Current reviewed GH1 source has no `Optional=true` assignment for any input in `Particle_Settings_Death` or `Particle_Settings_Division`; their six persistent defaults remain part of both components. The current GH2 counterparts persist all six values but declare them `Requirement.MayBeMissing`. This bounded change will set all 12 GH2 requirements to `MustExist`, preserving persistent data and Process formatting.

Acceptance: current-plugin schema confirms six `MustExist` inputs per component and unchanged V4 defaults; existing installed GH2 configured/default settings Process fixture remains byte-identical in tokens; serial Release+Yak build, all constructors, Slime Intro archive and Yak integrity pass. This does not prove Rhino UI or GPU population parity. Logs pending.
### 2026-11-29 — Requiredness parity follow-up

Death and Division now use `Requirement.MustExist` for all six inputs apiece, matching GH1. Their persisted defaults and Process behavior are unchanged. Fresh installed-plugin schema check passes; configured/default Process fixtures remain `DeathSettings True 6 2 1 8 4`, `DeathSettings False 10 3 0 10 5`, `DivisionSettings True 8 3 2 11 6`, and `DivisionSettings False 10 3 0 10 5`. Release+Yak build: six existing compatibility warnings, zero errors. All 41 constructors, Slime Intro restore (10 components, 10 wires, Count=1000), and Yak integrity pass. Build log: `.codex-temp-gh2-reference/gh2-death-division-required-inputs-build.log`; schema probe: `.codex-temp-gh2-reference/test_gh2_death_division_required_inputs.ps1`. This only aligns port requiredness; it does not test behavior when a connected source has empty coverage.
