# Nuclei

## Nuclei 5 development branch

Explore the [12 GH1 examples](examples/v5/README.md), run the [offline checks](tools/benchmarks/README.md) or inspect the [renderer experiments](docs/performance/v5/README.md).

This branch includes the Grasshopper 1 Brain solver, reaction–diffusion, slime and ant coupling, the Direct3D volume preview, and an experimental Grasshopper 2 adapter. Start with the [V5 build guide](src/v5/README.md) and [validation summary](src/v5/BASELINE.md). The GH1 Partition Voxels component supports independent periodic slime simulation domains inside one global voxel grid, while preserving global behavior maps. No V5 release binaries are distributed here. The installation instructions below apply to earlier releases.

Nuclei is a generative-design plugin for Grasshopper that combines behavior-based particle simulations with highly customizable voxel environments. Inspired by slime-mold transport networks and ant foraging systems, it allows particles to respond to spatial fields, producing branching networks, evolving patterns, and volumetric structures.

**Development:** Madalin Gheorghe · [LinkedIn](https://www.linkedin.com/in/madalin-gheorghe-5026884a/) · [Instagram](https://www.instagram.com/madalin_gheorghe/)

Install Nuclei through Rhino’s Package Manager. See [installation and compatibility](docs/user-guide/installation.md) for the exact package names and the Food4Rhino listing.

For Rhino 9 on Windows in modern .NET mode, install **Nuclei4 4.2.2** for Grasshopper 1 and **Nuclei4-GH2 4.2.2** for Grasshopper 2. Update GH1 first and restart Rhino before opening both editors.

**Tutorial:** [Biomorphic Networks V3.0](https://www.youtube.com/watch?v=Hl2Dd9yihHw\&t=7424s) — an older version, but the same principles apply.


## Nuclei 5 internal development baseline

This branch preserves work in progress for Grasshopper 1 on Windows. The [simulation source](src/v5) includes live particle and reaction–diffusion controls, a shared voxel grid and two-way field recipes through Brain. The [renderer changes](src/v5/preview) add opaque and translucent volume modes, viewport color correction and more stable floor shadows.

The installation instructions above apply to V4. V5 has no public package in this snapshot. Private 5.0.0-preview.1 is the [internal GH1 baseline for Rhino 9 SR3](src/v5/BASELINE.md). All 12 simulation opening trials passed. Formal renderer and release qualification remain open.

## User documentation

The [Nuclei V4 GitBook Guide](https://nuclei.gitbook.io/docs/) includes installation instructions, reviewed slime and ant walkthroughs, core concepts, a 40-component reference, and a visual gallery of 18 downloadable examples. Component pages document inputs, outputs, Value List choices, and troubleshooting, with a collapsed machine-readable JSON reference. Optimized screenshots show connected wires and aligned controls; full definition diagrams preserve the original Grasshopper layouts.

The [V3](examples/v3) and [V4](examples/v4) example folders follow the revised example order and include refreshed definitions and result images. Every V4 example also provides its saved components, controls, and connections as downloadable JSON, with shared JSON Schemas and a reading guide.

The GH1 example pages are regenerated from the 18 source definitions with `tools/docs/Refresh-Gh1GitBook.ps1`; the batch checks the saved graph against a native Grasshopper capture before publication.


## Versions

| Version         | Compatibility      | Description                                                                                                                       | Examples                                                                                    |
| --------------- | ------------------ | --------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------- |
| **V2 — Legacy** | Rhino 6–9, Windows | Original slime-mold simulation tool. Displays an “old v2” banner in Rhino 8/9.                                                    | [V2 examples](examples/v2) |
| **V3.4 — CPU**  | Rhino 8/9          | Major CPU-speed milestone with SIMD field updates, refined ant behavior, voxel controls, trails, and Dendro integration. Displays an “old v3” banner in Rhino 9. | [V3 examples](examples/v3) |
| **V4.2 — GPU**  | Rhino 9, Windows   | Major GPU-speed and feature milestone with scalable previews, image mapping, periodic surfaces, expanded voxel tools, and volume-to-mesh conversion. | [V4 examples](examples/v4) |

## Source Layout

- `src/v2-legacy` — archived V2 compatibility source, plugin binary, and icon.
- `src/v3` — archived V3 source, Visual Studio project, and assets.
- `src/v4` — GPU implementation. Improved functionality and speed
- `examples` — examples organized by version.
- `docs` and `tools` — technical documentation, build tools, and verification utilities.



## Performance Evidence

Recorded comparisons of the V3.4 CPU and V4.2 GPU implementations using matched solver settings:

| Workload | V3.4 CPU | V4.2 GPU | GPU speedup |
| --- | ---: | ---: | ---: |
| Slime · 500 × 500 · 25,000 particles | 17.012 ms | 1.026 ms | **16.58×** |
| Slime · 64³ · 1,572 particles | 4.487 ms | 0.713 ms | **6.29×** |
| Ants · 500 × 500 · 25,000 particles | 17.511 ms | 1.453 ms | **12.05×** |
| Ants · 64³ · 1,572 particles | 9.164 ms | 1.120 ms | **8.18×** |

Test system: AMD Ryzen 5 7535HS, Radeon 660M integrated GPU, 32 GB RAM, Windows 11.

These historical results measure completed solver work—not startup, Grasshopper scheduling, meshing, or viewport rendering. Results vary by hardware and workload.

See the [Performance Summary](https://github.com/madalin-gheorghe/Nuclei/blob/main/docs/performance/README.md) for methods, development stages, and limitations.



## Milestones

- **V2 · 2022** — initially published on Food4Rhino; now maintained as the legacy version.
- **V3.0** — improved hand-coded baseline by Madalin Gheorghe. includes 2D ant simulations
- **V3.1** — CPU solver stabilization and performance measurement.
- **V3.2** — CPU diffusion and preview optimization.
- **V3.3** — refined CPU behavior and compatibility.
- **V3.4** — SIMD-accelerated slime and ant fields, improved ant mechanics, refreshed examples, and expanded documentation.
- **V4.0** — introduction of GPU simulation and previews.
- **V4.1** — GPU performance improvements and expanded functionality.
- **V4.2** — faster GPU simulation and previews, image mapping, periodic surfaces, expanded voxel tools, and a new volume renderer.
- **V4.2.2 · December 2026** — Aligned the Grasshopper 1 and Grasshopper 2 releases for Rhino 9 on Windows. The repository now includes paired GH1 and GH2 example definitions and a reusable workflow for converting and reviewing new or updated GH1 examples.

After V3.0, ChatGPT/Codex assisted with testing, optimization, and GPU development.



## License and Feedback

Free to use. Hundreds of hours and thousands of lines of code have gone into this tool. 
**Please include credits wherever appropriate.**

Found a bug or have an idea? [Report it or suggest an improvement](https://github.com/madalin-gheorghe/Nuclei/issues)



## Acknowledgements

The Physarum algorithm mechanics are based on Jeff Jones’ paper, [Characteristics of Pattern Formation and Evolution in Approximations of Physarum Transport Networks](https://uwe-repository.worktribe.com/output/980579/characteristics-of-pattern-formation-and-evolution-in-approximations-of-physarum-transport-networks). The ant logic is inspired by [Pezzza’s Simple Ants Simulator](https://github.com/johnBuffer/AntSimulator).

Special thanks to **DesignMorphine** for supporting the plugin’s development, and to all students who participated in the webinars—especially those in the [DM Masters Programme](https://designmorphine.com/education).
