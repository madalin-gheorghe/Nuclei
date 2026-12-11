# Nuclei interface parity

[Visual technical review](Nuclei_Exceptions_Review.html) · [Component guide](Nuclei_Component_Guide.html)

| Change | Current behavior |
|---|---|
| Point / Curve / Mesh Attractor | Five inputs; Minimum, Maximum and Average in the component menu. |
| Voxel Union / Intersection | Variable voxel inputs; Minimum, Maximum and Average in the component menu. |
| Extract Particle Positions | One visible extractor; the starter uses grouped extraction. |
| Solver GPU | Reset → Run → Voxels → Particles → Solver Settings. Automatic Run targets 30 updates/sec, requested 3 December 2026; late updates slow down without catch-up bursts. |

Verified in Rhino: 15 menu/save/reopen checks, 18 GH1 menu migrations, 29 saved mode upgrades, variable merge wires, 9 numerical comparisons and 18 definition conversions/reopens. Full simulation parity remains a separate check.

Evidence: `interface-menuall-5152e9809a7344d28ac7ee81f6717f28/result.json`. Older autosave observations below are historical, outside the new-definition parity scope.

[Full technical audit](GH2_COMPONENT_INTERFACES_DETAILS.md)
