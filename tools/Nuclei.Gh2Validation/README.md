# Current interface verification

For the simplified five-input/three-output solver, use:

```powershell
tools/Nuclei.Gh2Validation/AuditSolverInterfaces.ps1
tools/Nuclei.Gh2Validation/VerifySolverArchiveUpgrade.ps1
tools/Nuclei.Gh2Validation/RunInterfaceReview.ps1 -Mode all -TimeoutSeconds 300
```

The host runner stages current local build output into a fresh private GH1/GH2
profile. It preserves other Rhino processes and reads originals only to produce
task-owned copies. Modes `pilot`, `audit`, `upgrade`, and `runtime` select checks.
Read `result.json`: process exit alone is not acceptance. Deferred Max-upgrade
callbacks are invoked after loading in the synchronous Python harness because
Rhino does not emit Idle while that command owns the command loop.

Current input order: **Reset, Run, Voxels, Particles, Solver Settings**.
The saved Run-last five-input fixture under `Fixtures/` verifies that the preceding
interface reopens with the same semantic port identities and connections.
Mode `normal` tests scheduling and Max upgrade on actual Rhino Idle events.
The visual guide is generated with `write_visual_interface_report.py <run> <capture-run>`;
`check_visual_report.cjs` checks its search, category filters, order and mobile layout.

Older Step/Max/Pause-index probes (including gh_iteration_limit_probe.py,
gh2_archive_pilot.py and their original launchers) describe the historical
eight-input solver. Keep them with their recorded candidates/results; they are
not current-interface acceptance tests. The current runner replaces those
interface checks without modifying historical numerical or performance evidence.

The complete source/host inventory and compatibility findings are linked from
[the interface task record](../../docs/handovers/GH2_INTERFACES_2026-12-02.md).
