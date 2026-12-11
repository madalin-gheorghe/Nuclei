# GH2 Function Attractor defaults

Date: 2026-11-29

## Finding and fix

GH2's `IDataAccess.GetItem<T>(index, out value)` returns `false` when an item is null or missing; it does not preserve the caller's initialized local. Function Attractor had assigned its V4-compatible defaults before reading optional inputs, but the `out` calls replaced them with zero values when the inputs were unwired. This changed the scale and range behavior.

`Gh2VoxelPeriodicSurface.Process` now checks the return value for Surface, Scale, Iso Value, Minimum Range, and Maximum Range and restores the corresponding V4 defaults when the item is absent. Connected or persisted values still override those defaults.

## Verification

- GH2 Release adapter build passed with 0 warnings and 0 errors using the existing offline assets graph. Log is `.codex-temp-gh2-reference/gh2-periodic-surface-defaults-build.log`.
- Actual GH2 9.1 headless solution with a 6x6x6 full field and unwired optional values selected 168 voxels, exactly matching `GpuPeriodicSurface.Select` called with V4 defaults (`scale=2*pi`, `iso=0`, `min=0`, `max=2`). Harness is `.codex-temp-gh2-reference/test_gh2_periodic_surface_component.ps1`; log is `.codex-temp-gh2-reference/gh2-periodic-surface-component-headless.log`.
- Explicit persisted values (`scale=3`, `iso=0.25`, `min=0.1`, `max=0.75`) selected 143 voxels, exactly matching the direct V4 GPU helper with those values.
- Release + local Windows Yak package build passed with 0 warnings and 0 errors. RHP SHA-256: `53F3F04523167CD21C02E7EB959051FBC9D19B7B69BE2584B5D661DEF4EB9A91`; Yak SHA-256: `343196793527DACB53FCFDB4C7AD96DDAA8B8F263F3F65AE51DF94F4110D18FC`. The package contains 24 entries, embeds the current RHP byte-for-byte, and embeds the fresh GH1 reference `Nuclei4.gha` byte-for-byte (SHA-256 `095A32DCB12D791B468E80F49791728DF30D9483CB5513D28B0952E8C67F306C`). It remains local and unpublished.
- The test exercises the current GH2 implementation and shared V4 GPU helper in one process. It is not an in-Rhino viewport comparison and does not establish GH1 archive migration.

## Newly confirmed input-contract differences (2026-11-29)

The broad 138-port input audit in `.codex-temp-gh2-reference/gh2-full-input-schema-audit.log` is diagnostic only: it over-reports requirement/access differences and cannot construct GH1 `Preview_Particle` outside Rhino. On Function Attractor it confirms:

- GH1 persists an empty string on optional Custom and numeric defaults `Scale=2*pi`, `Iso Value=0`, `Minimum Range=0`, `Maximum Range=2`; GH2 currently has no persistent values on those inputs (the numeric values are only UI hints and Process fallbacks).
- GH1 requires Voxels, Scale, Iso Value, Minimum Range and Maximum Range. GH2 currently declares all five `MayBeMissing`. Surface and Custom are optional in both versions.

## Remaining checks

- Confirm the unwired defaults in the Rhino 9 GH2 document UI and run the same selection in the fresh GH1 reference.
- The 2026-11-29 broad registration audit also compared 138 mapped input ports, but its initial requiredness predicate treats GH1 required ports with persistent defaults as mismatches against GH2 `MayBeMissing` ports; those cases are not automatically defects. One real saved-data-count difference is confirmed on this component: GH1 has persistent data for empty Custom, Scale `2*pi`, Iso Value `0`, Minimum Range `0`, and Maximum Range `2`, while GH2's corresponding `Custom`/numeric parameters currently have no persistent data. GH2 only sets the numeric UI `Hint` and restores the values in `Process`; earlier runtime fixtures prove output behavior for defaults and explicit values, not saved schema parity. The raw audit log is `.codex-temp-gh2-reference/gh2-full-input-schema-audit.log` and must not be treated as a pass because it includes known false positives and a GH1 Preview_Particle constructor failure at `rhcommon_c`.
- Current bounded task: persist all five GH1 values on GH2's `Gh2VoxelPeriodicSurface` inputs while retaining hints and Process fallbacks. Verify the exact five schema values and rerun the existing default/explicit actual GH2 Process fixture, then Release+Yak, constructors, Slime Intro archive and Yak integrity. This does not verify viewport output or GH1 archive conversion.
- Keep the broader Rhino host checks listed in `docs/ACTIVE_WORK.md` open.

## 2026-11-29 09:38 verification update

The bounded source/schema fix is implemented. `Gh2VoxelPeriodicSurface` now stores the empty Custom string and numeric Scale `2*pi`, Iso Value `0`, Minimum Range `0`, Maximum Range `2` values; Voxels, Scale, Iso Value, Minimum Range and Maximum Range are `MustExist`. Surface and Custom remain `MayBeMissing`. The earlier “Current bounded task” bullets above describe the pre-fix state; this update supersedes their status.

- Focused schema probe `.codex-temp-gh2-reference/test_gh2_periodic_surface_input_contract.ps1` passes all seven short labels, requiredness values and persisted defaults; log `.codex-temp-gh2-reference/gh2-periodic-surface-input-contract-schema.log`.
- Current installed GH2 Process fixture `.codex-temp-gh2-reference/test_gh2_periodic_surface_component.ps1` still matches V4 GPU selector indices for the default (168 voxels) and explicit (143 voxels) cases; log `.codex-temp-gh2-reference/gh2-periodic-surface-input-contract-process.log`.
- Serial Release+Yak build: six existing package compatibility warnings, 0 errors; log `.codex-temp-gh2-reference/gh2-periodic-surface-input-contract-build.log`.
- All 41 constructors pass; Slime Intro restores 10 components/10 wires/Count=1000; Yak integrity passes with 24 entries, no host assemblies, matching RHP and exact fresh GH1 reference. Logs `.codex-temp-gh2-reference/gh2-periodic-surface-input-contract-constructors.log`, `gh2-periodic-surface-input-contract-slime-archive.log`, `gh2-periodic-surface-input-contract-yak-integrity.log`.
- RHP/Yak SHA-256 `0D26AD3D55E7FDF323E22A38419BB38527996DE74F55047B91B2F8EF4987ADA8` / `551E42D04E42889037CA76814809DEA86B28386459DD7444C3AF86D2D36B1D5B`.

This verifies installed GH2 schema and Process outputs, not Rhino UI, viewport parity or full-document GH1 migration. The broad schema audit still needs careful follow-up for other requiredness differences.
