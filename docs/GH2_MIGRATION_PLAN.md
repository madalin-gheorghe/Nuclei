# Nuclei V4 → Grasshopper 2 execution plan

**First delivery: a Slime Intro definition Madalin can open, step and see in Rhino 9.** All 41 exported GH2 components construct in the installed runtime. The saved starter restores 10 components, 10 wires and Count = 1,000 there. In a live session Rhino previously reported six missing types. The first decision depends on which adapter Rhino actually loaded.

**Progress:** 13/48 tracked tasks accepted (27%). This counts tasks of different sizes. Report the active milestone and its outstanding check alongside the bar. [Verification history](ACTIVE_WORK.md)

## Priority and dependencies

| Order | Deliverable | Evidence to advance |
|---|---|---|
| 1 · Now | The current GH2 plug-in and exact-source GH1 reference load side by side in isolated Rhino 9. | Loaded paths and module IDs match the candidate files. The Nuclei palette exposes the expected seven sections. Every starter node resolves and placed ports show short labels. |
| 2 · First user test | Construct Voxels → Slime Particle Group → Solver GPU → Particle Positions runs with real particles. | The shipped starter opens with its 10 wires, advances a step, produces nonempty positions and an updated density field, and shows the simulation in the viewport. Send Madalin the tested definition, matching plug-in path and a short reset/step instruction immediately. |
| 3 · Correctness | GH2 reproduces V4 slime results and owns one GPU session per solver. | Fixed-state numerical comparison passes, followed by the nonempty lifecycle checks below. Record numerical parity before accepting the solver lifecycle. |
| 4 · Appearance and speed | Voxel, particle and trail previews reproduce V4 at a known matching frame. | Paired Rhino captures agree, visibility changes clear stale frames, and every measured scenario meets the 5% median frame-time limit. |
| 5 · Full migration | The remaining GPU workflows solve, supported GH1 graphs convert correctly, and the local Windows Yak works in a clean test profile. | Run the workflow, archive and package checks below in that order. Preserve the original GH1 definitions and verify that they still open under GH1. |

### The next short Rhino session

Prepare working copies of both starters and the matching binaries listed below. Use an isolated Rhino 9 profile. Prefer Rhino MCP when available. One operator owns the host and releases the desktop after the check. If the visible target is ambiguous, continue the off-desktop preparation below and record exactly which live check is pending.

1. **Identify the build.** Read the assembly locations and loaded module IDs. Compare with the staged files, including the fresh GH1 reference. A version string alone cannot distinguish previous builds of the same release. If Rhino loaded an older copy, point the isolated profile at the candidate and restart that profile.
2. **Identify missing types.** Open a working copy of the GH2 starter. If any object is missing with the correct build loaded, record its ID and the plug-in load errors. Compare that ID with the adapter's registration and the saved archive. Fix the first discrepancy and retry the same file.
3. **Run the starter.** Check Count = 1,000, the four core components, their short port labels and their connections. Reset, release Reset, then step with Run off. Record iteration, particle count and density before and after, and capture the viewport. If the initial particles are empty, inspect group generation and its input field first. If particles exist and the iteration stalls, inspect solver input and scheduling. If numerical outputs advance and the viewport stays blank, inspect preview registration.
4. **Hand over the working pair.** Record the exact build, example path, capture and observed result. User testing can start here while fixed-frame comparisons continue.

### Reproducible solver and viewport checks

- **Numerical fixture.** Use disposable copies with a 16 × 16 × 1 walkable field, voxel size 1, one slime group, and initial points at (4.5, 4.5, 0.5) and (10.5, 10.5, 0.5), in that order. Use the same V4 group and field settings and disable wander for this fixture. Capture reset state and iterations 1 and 10. V4 derives an initial direction from each point's ordinal, so verify the initial planes as well as positions. Compare ordered positions, particle counts, field dimensions, active cells and density by flat index. Record the first divergent iteration, index and values. Keep the 1,000-particle starter as a separate check of count-based seeding. [V4 seeding code](../Nuclei-v4/Nuclei4/ParticleGenerator.cs)
- **Diagnosis.** A mismatch at reset directs work to GH2 input translation, seeding or packing. A later divergence directs work to step ordering, solver settings or the GH2 output sink. Compare on the same machine/backend and repeat the GH1 reference if results vary. Document any justified numeric tolerance before using it for acceptance.
- **Lifecycle.** With nonempty particles, exercise reset while running, single-step, pause and extract, iteration cap, changed inputs, cancellation during work, closing a definition and two independent definitions. Check session disposal, serialized context access and output demand. A preview-only step should keep state resident. Paused extraction should read the requested data at the same iteration.
- **Visual and timing fixtures.** Use the same verified frame, camera, viewport mode, size, settings, Rhino build, GPU and driver. Capture voxel, particle and trail views, including 3D slime with trails off and on. Exercise hide/show and document closure. Discard warm-up and first draw, run at least three synchronized steady-state runs per configuration, and compare each GH2 median with its paired V4 median (limit 1.05×). Keep timings serial and separate from diagnostic readbacks. [Preview contract](V4_VOXEL_PREVIEW_GOLDEN_MASTER.md) · [Performance contract](V4_PRESERVATION_CONTRACT.md)

### Finish the remaining workflows in dependency order

| Work | First fixture | Acceptance |
|---|---|---|
| Ants → dynamic population | 16_Ants Intro and 06_Multiple Populations, then mixed/3D cases | Compare nonempty ant movement, food and pheromone fields, division/death and counts at fixed iterations. |
| Voxel tools → extractors | 10_Attractor Curves 1, 12_Vector Fields 1, 15_Function Voxels, plus a mesh fixture | Compare active cells, scalar/vector values, group order, branch paths and extraction from a paused solver. Resolve empty-tree behavior against actual GH1 output here. |
| Volume export | One field with a known nonempty iso surface | Exercise continuous and discrete modes, Update off/on and cached output. Verify native Dendro output with a compatible Dendro installation and the mesh fallback in an isolated setup without Dendro. Record availability and actual output type for each run. |
| GH1 migration | Slime Intro and 14_3D Intro first, then the remaining supported shipped definitions | Convert copies in Rhino. Compare source/destination wire endpoints, saved values, port order, tree paths, variable inputs, settings and geometry. Record unsupported external dependencies per file. [Archive probe](handovers/GH2_ARCHIVE_WIRES.md) |
| Local Yak | Clean isolated Rhino 9 profile | The current local Yak contains the Slime Intro .ghz example with byte-identical content. Load that Yak, verify GH1 coexistence and palette, then open the starter from the installed package and rerun it. Record package hash, build log and evidence for all five original milestones in the tracker. |

## Work allocation

The coordinator owns the integrated candidate, Rhino session and first failing check. In parallel, one agent can prepare the GH1/GH2 numerical fixture and comparison output, and another can prepare archive expectations or matched viewport settings. Give each agent its own files and evidence log. Integrate a fix when the original failing graph passes on the candidate. Keep routine source builds local with `SkipGrasshopperInstall=true`.

Keep GH2 responsible for data translation, scheduling, output demand, document lifetime and migration. Reuse V4's packing, solver and D3D11 renderers. Preserve GH1 identities and defaults. Keep backend selection open for Metal. Cosmetic and speculative fixes stay behind the working starter, numerical parity and viewport checks unless they block one of those deliveries.

For every handover, record the last passed milestone, the candidate build, the first failing check or next unrun check, and its evidence path. Verify a milestone before moving the progress count. Keep the work and package local.

## Current first session inputs

- GH1 reference: [Nuclei4.gha](../Nuclei-v4/Nuclei4/bin/Release/net7.0-windows/Nuclei4.gha), SHA-256 `1BD798A5E1E5A364FEB383E6298892E95B9F92F4E72A69501CAE798D08EDBFD2`.
- GH2 adapter: [Nuclei4.GH2.rhp](../Nuclei-v4/Nuclei4.GH2/bin/Release/net8.0-windows-gh2-ant-message-parity/Nuclei4.GH2.rhp), SHA-256 `C669A6C3FBD66F3B8BEAF67F850963B75F31CB22252A9E71734D625E2C54CC16`. The adjacent GH1 dependency matches the reference.
- [GH1 Slime Intro](<../Nuclei Definitions/v4/01_Slime Intro.gh>) and [GH2 Slime Intro](../Nuclei-v4/Nuclei4.GH2/Examples/Nuclei4_Slime_Intro.ghz). Use [the Rhino session handover](handovers/GH2_RHINO_VALIDATION.md) for the test procedure and the artifact paths above for this build.
- Rhino MCP was unavailable at this check. The latest desktop capture showed an unrelated window after selecting Rhino. Resume live verification when the Rhino surface is available and use the next short session for item 1.
