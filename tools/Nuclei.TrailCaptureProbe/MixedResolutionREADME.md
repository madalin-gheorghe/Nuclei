# Mixed-resolution volume-renderer check

This opt-in extension starts its own hidden Rhino process and uses an unsaved synthetic scene. It does not open, save, or modify any user Grasshopper definition, and it does not close another Rhino process.

The fixture is a deterministic 96 x 96 x 96 filament density atlas with a diagnostic CPU-generated gradient texture. Rendering calls the actual built `GpuDensityFieldD3DRenderer.TryDraw` on Rhino's D3D11 device and immediate context. It is not a solver benchmark or proof of appearance on a real definition.

```powershell
dotnet build tools/Nuclei.TrailCaptureProbe/Nuclei.TrailCaptureProbe.csproj -c Release -m:1 -p:BuildInParallel=false -nr:false

dotnet tools/Nuclei.TrailCaptureProbe/bin/Release/net8.0-windows/Nuclei.TrailCaptureProbe.dll --mixed-resolution --preview density-volume --renderer-mode baseline --case parallel-1201x801 --label baseline --output .codex-temp/mixed-resolution-check

dotnet tools/Nuclei.TrailCaptureProbe/bin/Release/net8.0-windows/Nuclei.TrailCaptureProbe.dll --mixed-resolution --preview density-volume --renderer-mode new --case parallel-1201x801 --label new --reference .codex-temp/mixed-resolution-check/volume-parallel-1201x801-baseline.png --output .codex-temp/mixed-resolution-check
```

Use `--renderer <dll>` to test a staged build or a preserved baseline. The default is `src/v4/Nuclei4.Display.D3D11/bin/Release/net7.0-windows/Nuclei4.Display.D3D11.dll`. Baseline mode also works with the old frame assembly that has no `UseNewRenderer` field. New or toggle mode requires that field and refuses to silently fall back to an old assembly.

Available projection prefixes are `parallel` and `perspective`; the size suffix may be `native` or `WIDTHxHEIGHT`. By default all warmup, measured and final image draws run inside one real Rhino capture callback at the requested raster size. Before every draw, a GPU copy restores the original background outside the timed interval, so translucent copies do not accumulate. JSON records the actual raster dimensions for every draw. These are controlled repeated GPU draws, not interactive frame times. Run one capture per process because this Rhino WIP can stall on a second capture. The probe flushes evidence then terminates only itself.

Options:

- `--volume-fixture ant-pheromones`: synthetic green food trails and magenta base trails; defaults to combined field 10. Use `--value-index 8`, `9`, or `11` for individual or mixed previews. Gradients follow the selected channels; these CPU diagnostic gradients test display behavior separately from the GPU atlas checks in `tools/Nuclei.AntVolumePreviewProbe`.
- `--warmup-draws 8 --timing-draws 24`: request more controlled renderer calls; defaults are 4 and 12.
- `--interactive-timing`: request ordinary hidden-view redraws instead of a capture batch. This installed WIP can issue no callbacks for those requests; the probe then fails timing validation rather than fabricating samples.
- `--static-version`: do not refresh the frame version. By default the same density data gets a new version each draw so the occupancy update cost is included; this is not genuinely evolving simulation data.
- `--samples 128` or `256`: keep the same along-ray sample budget in both modes.
- `--reference <png>`: report image differences without requiring pixel equality. The half-resolution path is intentionally approximate.
- `--expect-identical`: require exact pixel equality against a reference. Use only for checking the unchanged original renderer against its preserved build.
- `--renderer-mode toggle`: alternate old/new mode each draw to check switching and resource cleanup. This is a lifecycle regression check, not a representative performance comparison.
- `--label <unique-name>`: preserve repeat runs in the same output directory. The probe refuses to overwrite existing PNG or JSON evidence.

Hardware timestamp queries surround the complete `TryDraw` call on the actual Rhino draw context. They include its occupancy work and, for the new renderer, its reduced-resolution pass and reconstruction. They exclude the solver, density/gradient atlas generation, presentation, CPU submission time, background restoration, and image capture/readback. Disjoint or invalid GPU-clock samples fail validation. Warmup and final image draws are kept in the report but excluded from the measured median. The report includes the GPU adapter, renderer, shader-source and original compiled pixel-shader hashes, all raw timings, and a state-restoration check for viewports, render targets, depth target, pixel constant buffers 0/1, pixel resources 0-7, samplers 0/1, blend/rasterizer objects, and vertex/pixel shaders. A deliberate b1 subrange (first constant 16, count 16) checks both buffer identity and slice restoration; the host's original b1 binding is restored afterward. New mode also verifies that the reduced-target helper was actually used, so a silent fallback to the old renderer cannot pass.

The state check records native binding identities, not the contents of buffers or textures. It does not prove every possible D3D state or all tiled/multiview captures. A successful synthetic result must not be described as a measured speedup for a user's Grasshopper file.
`--volume-fixture ant-pheromones --food-shapes` renders a thin food slab, an L-shaped patch and a small low-strength block. Compare `--value-index 13` with `11` using `--expect-identical` to check shared food rendering. `--food-overlap` adds stronger pheromones at the same food voxels. Food fixtures validate visible neutral pixels rather than requiring the chromatic colours used by trail fixtures.

## Adaptive volume references

- `--renderer-mode no-skip` renders a fixed along-ray lattice with skipping disabled. `--samples` controls its initial lattice budget.
- `--renderer-mode quality-reference --reference-grid 2 --reference-voxel-fraction 0.5` renders a finer raster with shorter intervals and no skipping. Grids 2, 4 and 8 give reproducible subpixel positions. Grids 16 and 32 use evenly offset passes on the 8× raster and require linear capture. Check the reported actual raster and compare across refinements before accepting the reference.
- Add `--linear-rgba` to either reference or `new` mode to save headerless, tightly packed little-endian RGBA32F rows, premultiplied over transparent black. The quality reference averages the subpixels in linear space at the requested dimensions. Its PNG shows the larger Rhino raster. The float readback has its own diagnostic draw outside the measured batches.
- `--volume-fixture detail-bridge --fixture-frame 0` selects the disconnected first of four defined frames. Frames 1 and 2 contain the faint bridge at different positions and frame 3 removes it. Use `--azimuth <degrees>` to orbit a fixed frame. The report carries the bridge centreline in atlas sample coordinates. Additional fixtures are `detail-corners`, `detail-empty`, `detail-dense`, `detail-threshold` and `detail-far`. Use `--allow-empty` with a known empty fixture and verify its float alpha independently.
- Run `node tools/Nuclei.TrailCaptureProbe/measure-adaptive-volume.mjs <reference-prefix> <test-prefix> <alpha-noise-floor>` to compare matching float captures. Pass paths without extensions. The script measures linear RGBA error, bridge coverage, 8-connected endpoints and extraneous visible pixels. Pass the previous capture prefixes after an explicit mask radius for a temporal comparison.

## Flat brick traversal checks

- Compare `--renderer-mode flat` with `no-skip` on the same raster, fixture and explicit sample budget. Add `--camera-inside` for an interior perspective ray origin, `--reverse-view` to reverse the camera offset, or `--axis-view --case parallel-193x129` for the axis-aligned view. `detail-seams` puts density samples on atlas slice edges and across slice rows.
- `--sample-ids --linear-rgba` writes four 24-bit sample masks per pixel in RGBA32F. Use the same sample budget of at most 96 for each version and compare all components exactly. The masks cover contributing lattice samples. Check premultiplied images separately to cover the entry and exit caps.
- `--sequence-cache-check --volume-fixture detail-bridge --linear-rgba --warmup-draws 0 --timing-draws 0` updates the density and gradient bytes across four frames in the same GPU textures and increments the field version. Each saved float frame and its source hashes appear in the report. This checks renderer cache invalidation independently of the live solver.

## Adaptive tiles

- `--renderer-mode adaptive --adaptive-grid 2 --adaptive-spacing 0.125` replaces marked pixels with 2×2 subpixel rays at up to one eighth of a voxel between samples. A grid of 1 uses one native ray and zero spacing uses the configured fixed lattice.
- `--adaptive-tiles` saves the mask, tile coverage, ray counts and the paired projection matrix from the final capture draw. `--adaptive-detail` enables the detail classifier and `--adaptive-variation` sets its variation tolerance. `--adaptive-native-pass` requests a native-only comparison at the same ray settings.
- `--raster-offset-x 11 --raster-offset-y 9 --adaptive-tiles` exercises a cropped raster with a nonzero origin. The offset diagnostic uses the PNG and mask report. Linear RGBA export requires an origin-aligned capture.
