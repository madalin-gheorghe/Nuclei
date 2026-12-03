# Nuclei GH2 icon design system · 1.0

This is the current specification for new and revised component icons. It supersedes the earlier icon-review drafts. The baseline is the complete, user-approved family of 41 native artworks installed in GH2.

The system combines reusable geometry, palette tokens, native generation, approved reference hashes and a build gate. These enforce mechanical consistency and prevent accidental changes to approved artwork. Visual comparison remains necessary for meaning, balance, clipping and recognition at 24 px; a validator cannot judge those reliably.

## Authoritative files

| File | Purpose |
| --- | --- |
| `design/nuclei-icons/tokens.json` | Palette, line widths, canvas, lighting and typography tokens |
| `design/nuclei-icons/primitives/` | Shared carriers, extraction arrow, eye, grids, magnet and rounded X generator |
| `design/nuclei-icons/font-glyphs.json` | Consolas Bold outlines; no runtime font dependency |
| `design/nuclei-icons/sources/` | Approved, editable SVG masters |
| `design/nuclei-icons/reference/light/` and `dark/` | Native-exported comparison artwork |
| `design/nuclei-icons/approved-family.json` | Approved source/native hashes and artwork inventory |
| `Nuclei-v4/Nuclei4.GH2/Icons/Components/manifest.json` | Production resources and component mappings |

Start from the nearest approved icon or a recipe. Do not redraw a shared symbol by eye.

## Colour roles

Use semantic GH2 paints in authoring SVGs, rather than literal hex colours. The hex values below describe the current default palette for visual comparison.

| Role | Paint | Default |
| --- | --- | --- |
| General outline and data glyph | `gh:AnalysisDark` | #A61E4D |
| Operation, magnet and active region | `gh:Analysis` | #E64980 |
| Light surface / outlined-symbol infill | `gh:AnalysisLight` | #FAA2C1 |
| Pale carrier | `gh:AnalysisShine`, mixed by the builder | #FDC3D8 |
| Reflection / explicit white datum | `gh:Shine` | #FFFFFF |
| Neutral context / incoming branches | `gh:ForegroundFirm` | Theme dependent |
| Empty and inactive regions | `gh:Background`, `gh:BackgroundWeak` | Theme dependent |
| Slime identity | Output family | Yellow |
| Ant identity | Symbolic family | Green |

**Pale pink is a native expression: 55% AnalysisShine + 45% AnalysisLight.** Always use `Build-Icon.ps1`, which applies this mix. Raw SVG import through the older pilot builder would produce the obsolete, nearly white shade.

Outlines use the darkest relevant family colour in both themes. Do not use AnalysisEdge, OutputEdge or SymbolicEdge for new object contours: their theme-dependent result caused the earlier white-border inconsistency. The existing counter's legacy fill use is frozen as an approved exception, not a pattern for new artwork.

Preserve deliberate distinctions: scalar ranges use ordered shades, facets show depth, outside context may be neutral, and Slime–Ant interaction combines both identity families. These roles explain differences; component category alone does not choose a colour.

## Line widths and geometry

All values use a 24 × 24 canvas with `viewBox="0 0 24 24"`. Scale the icon as a whole for display.

| Stroke role | Width |
| --- | ---: |
| Detail: grids, small contours, seams, glints | 0.5 |
| Outline: carriers, objects, eyes, arrows, gears | 0.75 |
| Emphasis: network links, species arcs, separation ring | 1.0 |
| Structural symbol: open curves / bone exteriors | 2.0 |

Filled shapes have their own geometry; do not add arbitrary strokes to imitate boldness. The point marker's **body** widths are 1.5 small, 2.0 standard and 2.75 large. These are not extra general-purpose stroke widths. Its separation halo adds 0.5 clearance per side.

Use `primitives/rounded-x.cjs` for every point X. It produces twelve rounded corners with equal perpendicular arms. Particle/voxel Positions share the same standard geometry; size and role determine the permitted optical variant and fill. An X is geometry, not a font letter.

Reuse the exact extraction arrow, carrier silhouettes, eye, grids and right-facing magnet from `parts.json`. Keep the established cube projection and Dendro badge proportions by starting from their approved source. Keep all visible strokes within the canvas; aim for 0.75 inset and check tight existing layouts against the 0.125 review margin.

## Composition grammar

- **Particles:** organic carrier; yellow Slime or green Ant on group constructors. The direction cap belongs only to particle groups.
- **Extractors:** shared particle or voxel carrier, one data glyph, shared curved extraction arrow at bottom right.
- **Voxel constructors/settings:** line grid; values or vectors sit within cells. Settings add the existing gear and identity colour.
- **Attractors:** the object symbol plus the right-facing magnet. Outlined symbols have light pink infill and dark pink contour.
- **Preview:** the shared eye with one legible data symbol. The voxel square retains its approved reduced size.
- **Blend/selection:** preserve the existing input/result hierarchy and geometric meaning. Do not add a generic carrier unnecessarily.
- **Conversion:** reuse the approved badge, solid and extraction-arrow arrangement.

Keep one dominant idea per icon. Additional detail must survive at 24 px. Avoid badges, extra letters or ornament that do not explain the component's action.

## Reflections and typography

Reflections follow a single **upper-left** light direction. Use small Shine patches or 0.5 glints within the surface. Keep them away from glyph centres, grid divisions and contours. They must read as reflections, not white borders. White is also permitted for the approved discrete-vector hub and separation halo.

Use **Consolas Bold** for all letters and numbers, converted to paths. The glyph bank and approved N, f and 0.1 references establish the shapes and spacing. Preserve counters using the carrier colour. Do not use live SVG text, substitute fonts, redraw letters or invent alternate weights. The outlined f is an approved treatment with a 0.75 contour; its original font geometry remains unchanged.

## Creating an icon

From the repository root:

```powershell
node tools/Nuclei.IconDesignSystem/create.cjs --name NewVoxelVector --recipe voxel-extractor --glyph vector --out docs/icon-work/NewVoxelVector
pwsh -NoProfile -File tools/Nuclei.IconDesignSystem/Build-Icon.ps1 -SourcePath docs/icon-work/NewVoxelVector/NewVoxelVector.svg -OutputDirectory docs/icon-work/NewVoxelVector/built
```

Recipes: `voxel-extractor`, `particle-extractor`, `preview`, `grid`. Supported starting glyphs: `position`, `vector`, `count`, `values`, `none`; grid starts with none. The generator composes approved parts and produces a draft, not automatic design approval. Add other symbols from the closest approved source and glyph bank while following these rules.

The builder validates source style, emits a native `.ghicon`, checks native geometry/style/colour-expression roundtrips and exports light/dark SVG previews. It also writes a receipt containing source/native hashes and the system version. Sources and outputs are local; it does not install or publish them.

## Acceptance and integration

1. Compare against the nearest approved reference at **24, 48 and 96 px**, in both themes. Check recognition, visual weight, counters, spacing, clipping, reflection contrast and consistent shared symbols.
2. Record design review under the current task's authorization. Existing user approval can cover this; the tools do not grant approval or require an unnecessary new permission prompt.
3. Add the approved source and native-exported previews to the design-system inventory. Record source/native hashes, current version, component mappings and any justified exception in both approved-family and production manifests. Preserve the native build receipt as evidence.
4. Put the native archive in `Icons/Components/` and add the component's loader mapping. The regular GH2 build runs `Validate-Icons.ps1 -Production`; unregistered components/assets, changed approved hashes, palette violations and off-scale strokes fail the build.
5. Run the affected native loader check before installation. Update only the intended adapter/assets under the existing installation workflow; do not change definitions or unrelated runtime behavior.

Do not refresh hashes to silence validation failures. Revisions to shared tokens, font outlines or primitives require an intentional version/review change; `freeze-inputs.cjs` records the resulting shared-input hashes. Keep previous references when deliberately evolving the family.

## What is enforced

The gate checks a fixed canvas, explicit semantic fills, approved stroke widths/contour paints, rounded stroke settings, source/native identity, shared-input hashes, asset registration and component coverage. It rejects raster content, live text, external references, transforms, arbitrary colours and white object outlines. New drafts require a reflection.

The build gate locks the approved geometry by hash. Visual review determines whether a genuinely new symbol expresses the right idea and belongs in the family. Together, the shared authoring parts, tests and review record provide the consistency contract.
