# Nuclei V4 to Grasshopper 2 — Claude handover

**Date:** 2026-11-30  
**Status:** Migration goal paused; resume from the blocker below.  
**Progress:** 13/48 tracked checks complete (27%).

## Goal and constraints

Complete the local Nuclei V4 to GH2 migration using reviewed V4 as the behavior and appearance reference. Keep the GH1 plugin and saved definitions compatible. Work through the milestones in the [migration plan](../GH2_MIGRATION_PLAN.md); the [active-work tracker](../ACTIVE_WORK.md) has the current evidence and detailed history.

Keep all work local. Do not pull, push, publish, commit, or discard existing changes without explicit authorization. Preserve unrelated workspace changes. The working tree contains substantial uncommitted GH2 and V4 work; inspect `git status` before editing.

## Verified work to date

- The shared `Nuclei4.Core` project exists at [`Nuclei-v4/Nuclei4.Core`](../../Nuclei-v4/Nuclei4.Core/). Its last recorded `grep -rn "Grasshopper\\|Rhino"` check had no matches. The GH1 project references it.
- The separate GH2 adapter is [`Nuclei-v4/Nuclei4.GH2`](../../Nuclei-v4/Nuclei4.GH2/), built from McNeel's GH2 template. It targets Rhino 9 / .NET 8 and references the shared compute/display projects. The adapter README describes setup.
- The last recorded GH1 exact-source reference build succeeded with 7 warnings and 0 errors. Its SHA-256 is `1BD798A5E1E5A364FEB383E6298892E95B9F92F4E72A69501CAE798D08EDBFD2`.
- The last recorded GH2 Release build succeeded with 6 warnings and 0 errors. See [`gh2-starter-display-package-build.log`](../../.codex-temp-gh2-reference/gh2-starter-display-package-build.log). Do not assume this output is the current source build; rebuild after fixing the blocker.
- `Construct Voxels` passed a standalone runtime check. The [Slime Intro starter](../../Nuclei-v4/Nuclei4.GH2/Examples/Nuclei4_Slime_Intro.ghz) restores 10 components and 10 wires in a headless archive check; its detailed check is [`GH2_CONSTRUCT_VOXELS_RUNTIME.md`](GH2_CONSTRUCT_VOXELS_RUNTIME.md).

These checks do **not** establish full in-Rhino workflow, numeric, lifecycle, visual, migration, or package acceptance.

## Immediate blocker: GH2 object registration

On 2026-11-30, a disposable Rhino 9 session found 41 concrete GH2 component classes but only 38 owned/registered by the plug-in. Missing types:

- `SlimeParticleGroup`
- `ConstructAntParticles`
- `Gh2ParticlePreviewComponent`

The diagnostic reports that each type is public, concrete, has a public parameterless constructor, and has an `IoId`; constructors succeed, but `Plugin.OwnsObject` is false and proxy registration returns false. For Slime, `IsKnownId` is false and `FindById` returns null. The exact GH2 harvest/ownership rejection point remains unknown. This prevents direct Slime migration and leaves the starter incomplete in Rhino.

Evidence: [`rhino-gh2-plugin-object-types.log`](../../.codex-temp-gh2-reference/rhino-gh2-plugin-object-types.log), [`rhino-gh2-rejected-type-details.log`](../../.codex-temp-gh2-reference/rhino-gh2-rejected-type-details.log), and [`rhino-slime-migration-direct.log`](../../.codex-temp-gh2-reference/rhino-slime-migration-direct.log). The [Rhino validation handover](GH2_RHINO_VALIDATION.md) describes the isolated host procedure.

## Next steps, in order

1. Inspect GH2's supported plug-in harvest and ownership path for the three missing classes. Compare their declarations to registered controls and verify the relevant API against the installed Rhino 9 GH2 assemblies/docs. Identify the exact rejection predicate before changing source.
2. Fix registration, rebuild locally, then restart only the disposable Rhino profile. Confirm all 41/41 component types are owned and open a working copy of Slime Intro. Do not alter user definitions.
3. Run the basic definition in Rhino: confirm the expected four core components, short port names, wires, Count=1,000, reset/step, nonempty particle positions and density, and a visible preview. Record the exact build and capture.
4. Continue parity gates in the [migration plan](../GH2_MIGRATION_PLAN.md): fixed-iteration particle positions and voxel density against the exact GH1 reference; solver reset/run/pause/cancellation/disposal and independent definitions; voxel/particle/trail viewport parity and the 5% median frame-time limit; then ants, population, voxel tools, extractors, volume/Dendro and mesh fallback, migration, and clean-profile Yak install.

## Known unresolved checks

- Numerical GH1/GH2 parity at fixed iterations is not accepted.
- Solver lifecycle under reset-while-running, paused extraction, cancellation, input change, close, and two definitions needs host verification.
- Voxel, particle, and trail appearance/performance parity is not accepted. GH2 locked-component preview behavior remains unresolved; see [`GH2_PREVIEW_LOCK_LIFECYCLE.md`](GH2_PREVIEW_LOCK_LIFECYCLE.md).
- Whole-document GH1 archive reconnection and Dendro plus mesh fallback need Rhino 9 checks.
- A local Yak exists in prior work, but clean-profile install and complete workflow acceptance remain outstanding.
- Current tracked phase completion is recorded in [`ACTIVE_WORK.md`](../ACTIVE_WORK.md); do not increase 13/48 until evidence satisfies each gate.

## Build and API notes

The last exact GH1 reference build log is [`gh1-full-net7-reference-build.log`](../../.codex-temp-gh2-reference/gh1-full-net7-reference-build.log). The GH2 build log is above. No build was run while preparing this handover.

The project records some GH2 APIs as confirmed against the installed Rhino 9 API XML, including plugin type harvesting/ownership, proxy lookup/registration, and component process hooks. Scheduling and viewport lifecycle behavior still has host-dependent or unverified details. Review the API notes in the tracker before relying on an unverified behavior. .NET Standard 2.0 is not currently the blocker: shared GPU abstractions target net48/net7 and the GH2 adapter targets net8. RhinoCommon compatibility warnings and runtime differences still require attention.

## Current workspace safety

The working tree is dirty with changes across shared V4 projects, GH2 source, docs, and examples. All are intentional or pre-existing migration work unless proven otherwise. Do not clean, reset, stage, or commit them as part of taking over. The only change made for this handover is this new document.
