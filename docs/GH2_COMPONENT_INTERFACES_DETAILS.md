<!-- menu-parity -->
# Nuclei interface parity

[Visual technical review](Nuclei_Exceptions_Review.html) · [Component guide](Nuclei_Component_Guide.html)

| Change | Current behavior |
|---|---|
| Point / Curve / Mesh Attractor | Five inputs; Minimum, Maximum and Average in the component menu. |
| Voxel Union / Intersection | Variable voxel inputs; Minimum, Maximum and Average in the component menu. |
| Extract Particle Positions | One visible extractor; the starter uses grouped extraction. |
| Solver GPU | Reset → Run → Voxels → Particles → Solver Settings. |

Verified in Rhino: 15 menu/save/reopen checks, 18 GH1 menu migrations, 29 saved mode upgrades, variable merge wires, 9 numerical comparisons and 18 definition conversions/reopens. Full simulation parity remains a separate check.

Evidence: `interface-menuall-5152e9809a7344d28ac7ee81f6717f28/result.json`. Older autosave observations below are historical, outside the new-definition parity scope.

<!-- /menu-parity -->

<!-- current-run-order -->
# Current solver order

**Reset → Run → Voxels → Particles → Solver Settings**

The visual guide is [here](Nuclei_Component_Guide.html). Current verification: `interface-menuall-5152e9809a7344d28ac7ee81f6717f28/result.json`. Both previous five-input and eight-input layouts are upgraded by semantic port identity. The evidence below retains the original icon/compatibility audit history.

<!-- /current-run-order -->

# Component interface audit — 2 December 2026

Loaded-candidate inventory. Port order is left to right; entries include name, short label, actual GH2 type, access, requiredness and serialized default. `∅` means no persistent default; runtime fallback values remain in the linked source inventory. GH2 `Nomen.Info` is help text, not a nickname; `DisplayName`/`UserName` below records the actual short component name.

Visible component and plugin names omit version/host prefixes; the tab is **Nuclei**. Assembly names, IDs, settings tokens and existing user filenames retain their compatibility identities.

| Component (canvas name) | Tab / panel | Inputs in order | Outputs in order | GH1 artwork |
|---|---|---|---|---|
| Construct Ant Particles (None) | Nuclei / Particles | Voxel Field (`voxels`): Generic/Item/MustExist=∅<br>Initial Particle Positions (`particlePos`): Point3/Twig/MustExist=∅<br>Speed (`speed`): Number/Item/MustExist=[1.3]<br>Sensor Distance (`sensorDistance`): Number/Item/MustExist=[6.0]<br>Sensor Angle (`sensorAngle`): Number/Item/MustExist=[45.0]<br>Rotation Angle (`rotationAngle`): Number/Item/MustExist=[45.0]<br>Deposit (`deposit`): Number/Item/MustExist=[1.0]<br>Wander (`wander`): Number/Item/MustExist=[0.0]<br>Colour (`colour`): Colour/Item/MayBeMissing=["RGB(0.259 0.925 0.478 49%)"] | Output Particle Group (`particles`): Generic/Item/MustExist=∅ | Particle_Ant |
| Voxel Settings Ant (None) | Nuclei / Environment | Food Pheromones Diffuse Rate (`foodDiffuse`): Number/Item/MayBeMissing=[0.05]<br>Food Decay Rate (`foodDecay`): Number/Item/MayBeMissing=[0.005]<br>Base Pheromones Diffuse Rate (`baseDiffuse`): Number/Item/MayBeMissing=[0.1]<br>Base Decay Rate (`baseDecay`): Number/Item/MayBeMissing=[0.01]<br>Falloff (`falloff`): Number/Item/MayBeMissing=[0.0]<br>Diffuse Range (`range`): Integer/Item/MayBeMissing=[1] | Voxel Settings (`voxelSettings`): Text/Twig/MustExist=∅ | EnvironmentSettings_Ant |
| Particle Settings Slime Ant Interaction (None) | Nuclei / Particles | Slime -> Ant Food (`slime ~ antFood`): Number/Item/MustExist=[0.5]<br>Slime -> Ant Base (`slime ~ antBase`): Number/Item/MustExist=[0.5]<br>Ant -> Slime (`ant ~ slime`): Number/Item/MustExist=[0.5] | Interaction Settings (`interactionSettings`): Text/Twig/MustExist=∅ | ParticleSettings_Interaction |
| Solver Iterations (Iterations) | Nuclei / Solver | Iterations (`iterations`): Integer/Item/MayBeMissing=[1] | Solver Settings (`solverSettings`): Text/Twig/MustExist=∅ | Counter |
| Point Charge (None) | Nuclei / Migration | Point (`P`): Point3/Item/MustExist=∅<br>Charge (`C`): Number/Item/MustExist=∅<br>Decay (`D`): Number/Item/MustExist=∅<br>Bounds (`B`): Box/Item/MayBeMissing=∅ | Field (`F`): Field/Item/MustExist=∅ | standard GH1 Point Charge (extracted actual Icon) |
| Extract Particle Positions (None) | Nuclei / Particles | Particles (`particles`): Generic/Item/MustExist=∅ | Particle Positions (`particlePos`): Point3/Tree/MustExist=∅ | ParticlePositions |
| Extract Particle Vectors (None) | Nuclei / Particles | Particles (`particles`): Generic/Item/MustExist=∅ | Particle Vectors (`particleVec`): Vector/Twig/MustExist=∅ | ParticleVectors |
| Extract Particle Neighbour Count (None) | Nuclei / Particles | Particles (`particles`): Generic/Item/MustExist=∅ | Particle Neighbour Count (`particleNC`): Number/Twig/MustExist=∅ | ParticleNeighborCount |
| Extract Particle Trails (None) | Nuclei / Particles | Particles (`particles`): Generic/Item/MustExist=∅ | Particle Positions (`trailPos`): Point3/Tree/MustExist=∅ | ParticleTrails |
| Extract Parent Voxel (None) | Nuclei / Utility | Points (`points`): Point3/Tree/MustExist=∅<br>Voxels (`voxels`): Generic/Item/MustExist=∅ | Point Parent Voxel (`parentVoxel`): Number/Tree/MustExist=∅ | Point_ParentVoxel |
| Particle Preview (None) | Nuclei / Preview | Particles (`particles`): Generic/Item/MustExist=∅<br>Point Size (`size`): Number/Item/MayBeMissing=[2.0] |  | PreviewParticles |
| Particle Death Settings (None) | Nuclei / Particles | Die (`die`): Boolean/Item/MustExist=[false]<br>Minimum Age (`minAge`): Integer/Item/MustExist=[10]<br>Die Range (`dieRange`): Integer/Item/MustExist=[3]<br>Minimum Neighbours (`minN`): Integer/Item/MustExist=[0]<br>Maximum Neighbours (`maxN`): Integer/Item/MustExist=[10]<br>Frequency (`dieFrequency`): Integer/Item/MustExist=[5] | Death Settings (`dieSettings`): Text/Twig/MustExist=∅ | ParticleDeath |
| Particle Division Settings (None) | Nuclei / Particles | Divide (`divide`): Boolean/Item/MustExist=[false]<br>Minimum Age (`minAge`): Integer/Item/MustExist=[10]<br>Division Range (`divRange`): Integer/Item/MustExist=[3]<br>Minimum Neighbours (`minN`): Integer/Item/MustExist=[0]<br>Maximum Neighbours (`maxN`): Integer/Item/MustExist=[10]<br>Frequency (`divFrequency`): Integer/Item/MustExist=[5] | Division Settings (`divSettings`): Text/Twig/MustExist=∅ | ParticleDivision |
| Particle Population Settings (None) | Nuclei / Particles | Minimum Population (`minPop`): Integer/Item/MayBeMissing=[100]<br>Maximum Population (`maxPop`): Integer/Item/MayBeMissing=[20000]<br>Random Division (`randomDiv`): Number/Item/MayBeMissing=[0.0]<br>Random Death (`randomDie`): Number/Item/MayBeMissing=[0.0]<br>Frequency (`frequency`): Integer/Item/MayBeMissing=[1] | Population Settings (`populationSettings`): Text/Twig/MustExist=∅ | ParticlePopulationSettings |
| To Dendro Volume (None) | Nuclei / Voxels | Voxels (`voxels`): Generic/Item/MayBeMissing=∅<br>Type (`type`): Integer/Item/MayBeMissing=[7]<br>Iso Value (`iso`): Number/Item/MayBeMissing=[0.8]<br>Method (`method`): Integer/Item/MayBeMissing=[0]<br>Maximum Elements (`max`): Integer/Item/MayBeMissing=[5000000]<br>Update (`update`): Boolean/Item/MayBeMissing=[false]<br>Smoothing Iterations (`smooth`): Integer/Item/MayBeMissing=[1] | Dendro Volume / Mesh (`volume`): Generic/Item/MustExist=∅ | NucleiToDendroVolume |
| Point Attractor for Voxels (None) | Nuclei / Environment | Voxels (`voxels`): Generic/Item/MustExist=∅<br>Attractor Points (`attractorPoints`): Point3/Twig/MustExist=∅<br>Minimum Range (`minRange`): Number/Item/MustExist=[0.0]<br>Maximum Range (`maxRange`): Number/Item/MustExist=[1.0]<br>Invert Voxel Selection (`invertSelection`): Boolean/Item/MustExist=[false] | Output Voxels (`voxels`): Generic/Item/MustExist=∅<br>Output Voxel Positions (`voxelPosition`): Point3/Tree/MustExist=∅<br>Output Distances to Voxels (`voxelDistance`): Number/Tree/MustExist=∅<br>Output Voxel Indices (`voxelIndex`): Integer/Tree/MustExist=∅ | VoxelPointAttractor |
| Curve Attractor for Voxels (None) | Nuclei / Environment | Voxels (`voxels`): Generic/Item/MustExist=∅<br>Attractor Curves (`attractorCurves`): Curve/Twig/MustExist=∅<br>Minimum Range (`minRange`): Number/Item/MustExist=[0.0]<br>Maximum Range (`maxRange`): Number/Item/MustExist=[1.0]<br>Invert Voxel Selection (`invertSelection`): Boolean/Item/MustExist=[false] | Output Voxels (`voxels`): Generic/Item/MustExist=∅<br>Output Voxel Positions (`voxelPosition`): Point3/Tree/MustExist=∅<br>Output Distances to Voxels (`voxelDistance`): Number/Tree/MustExist=∅<br>Output Voxel Indices (`voxelIndex`): Integer/Tree/MustExist=∅ | VoxelCurveAttractor |
| Mesh Attractor for Voxel (None) | Nuclei / Environment | Voxels (`voxels`): Generic/Item/MustExist=∅<br>Attractor Meshes (`attractorMeshes`): Mesh/Twig/MustExist=∅<br>Minimum Range (`minRange`): Number/Item/MustExist=[0.0]<br>Maximum Range (`maxRange`): Number/Item/MustExist=[1.0]<br>Invert Voxel Selection (`invertSelection`): Boolean/Item/MustExist=[false] | Output Voxels (`voxels`): Generic/Item/MustExist=∅<br>Output Voxel Positions (`voxelPosition`): Point3/Tree/MustExist=∅<br>Output Distances to Voxels (`voxelDistance`): Number/Tree/MustExist=∅<br>Output Voxel Indices (`voxelIndex`): Integer/Tree/MustExist=∅ | VoxelMeshAttractor |
| Extract Voxel Positions (None) | Nuclei / Environment | Voxels (`voxels`): Generic/Item/MustExist=∅ | Voxel Positions (`voxelPosition`): Point3/Twig/MustExist=∅ | VoxelPosition |
| Extract Voxel Bounding Box (None) | Nuclei / Environment | Voxels (`voxels`): Generic/Item/MustExist=∅ | Voxel Box (`BBox`): Box/Item/MustExist=∅ | VoxelBox |
| Voxel Values Blend (None) | Nuclei / Environment | Voxels (`voxels`): Generic/Item/MustExist=∅<br>Type (`type`): Integer/Item/MustExist=[0]<br>Blend Strength (`blendStrength`): Number/Item/MayBeMissing=[0.25]<br>Blend Range (`range`): Integer/Item/MayBeMissing=[1]<br>Blend Iterations (`iterations`): Integer/Item/MayBeMissing=[1]<br>Wrap Blend (`wrap`): Boolean/Item/MayBeMissing=[false] | Output Voxels (`voxels`): Generic/Item/MustExist=∅ | EnvironmentWithValues |
| Function Attractor (None) | Nuclei / Environment | Voxels (`voxels`): Generic/Item/MustExist=∅<br>Surface (`surface`): Integer/Item/MayBeMissing=[1]<br>Custom (`custom`): Text/Item/MayBeMissing=[""]<br>Scale (`scale`): Number/Item/MustExist=[6.283185307179586]<br>Iso Value (`isoValue`): Number/Item/MustExist=[0.0]<br>Minimum Range (`minRange`): Number/Item/MustExist=[0.0]<br>Maximum Range (`maxRange`): Number/Item/MustExist=[2.0] | Output Voxels (`voxels`): Generic/Item/MustExist=∅<br>Output Voxel Positions (`voxelPosition`): Point3/Twig/MustExist=∅<br>Output Voxel Indices (`voxelIndex`): Integer/Twig/MustExist=∅ | VoxelFunctionAttractor |
| Image Mapper for Voxels (None) | Nuclei / Environment | Voxels (`voxels`): Generic/Item/MustExist=∅<br>Type (`type`): Integer/Item/MustExist=[0]<br>Target Start (`targetStart`): Number/Item/MustExist=[0.0]<br>Target End (`targetEnd`): Number/Item/MustExist=[1.0] | Output Voxels (`voxels`): Generic/Item/MustExist=∅ | VoxelImageMapper |
| Voxel Inclusion in Mesh (None) | Nuclei / Environment | Voxels (`voxels`): Generic/Item/MustExist=∅<br>Inclusion Meshes (`inclusionMeshes`): Mesh/Twig/MustExist=∅<br>Invert Voxel Selection (`invertSelection`): Boolean/Item/MayBeMissing=[false] | Output Voxels (`voxels`): Generic/Item/MustExist=∅<br>Output Voxel Positions (`voxelPosition`): Point3/Tree/MustExist=∅<br>Output Voxel Indices (`voxelIndex`): Integer/Tree/MustExist=∅ | VoxelMeshInclusion |
| Voxel Preview (None) | Nuclei / Preview | Voxels (`voxels`): Generic/Item/MayBeMissing=∅<br>Type (`type`): Integer/Item/MustExist=[0]<br>Minimum Threshold (`min`): Number/Item/MayBeMissing=[0.0]<br>Maximum Threshold (`max`): Number/Item/MayBeMissing=[1.0]<br>Colour (`colour`): Colour/Item/MayBeMissing=["RGB(0.000 0.000 0.000 0%)"] |  | PreviewVoxelDensities |
| Voxel Selection Intersection (None) | Nuclei / Environment | Voxel (`V1`): Generic/Item/MustExist=∅<br>Voxel (`V2`): Generic/Item/MustExist=∅ | Output Voxels (`voxels`): Generic/Item/MustExist=∅ | VoxelsIntersection |
| Voxel Selection Union (None) | Nuclei / Environment | Voxel (`V1`): Generic/Item/MustExist=∅<br>Voxel (`V2`): Generic/Item/MustExist=∅ | Output Voxels (`voxels`): Generic/Item/MustExist=∅ | VoxelsUnion |
| Voxel Selection Difference (None) | Nuclei / Environment | Voxel (`V1`): Generic/Item/MustExist=∅<br>Voxel (`V2`): Generic/Item/MustExist=∅ | Output Voxels (`voxels`): Generic/Item/MustExist=∅ | VoxelsDifference |
| Voxel Settings Slime (None) | Nuclei / Environment | Diffuse Rate (`diffuse`): Number/Item/MayBeMissing=[0.1]<br>Decay Rate (`decay`): Number/Item/MayBeMissing=[0.03]<br>Falloff (`falloff`): Number/Item/MayBeMissing=[0.0]<br>Diffuse Range (`range`): Integer/Item/MayBeMissing=[1] | Voxel Settings (`voxelSettings`): Text/Twig/MustExist=∅ | EnvironmentSettings_Slime |
| Voxel Wrap Settings (None) | Nuclei / Environment | Wrap (`wrap`): Boolean/Item/MayBeMissing=[false] | Wrap Settings (`wrapSettings`): Text/Twig/MustExist=∅ | EnvironmentSettings_Wrap |
| Define Voxel Values (None) | Nuclei / Environment | Voxels (`voxels`): Generic/Item/MustExist=∅<br>Type (`type`): Integer/Item/MustExist=[0]<br>Multiplier Value (`multiplier`): Number/Tree/MustExist=∅ | Output Voxels (`voxels`): Generic/Item/MustExist=∅ | EnvironmentWithValues2 |
| Extract Voxel Values (None) | Nuclei / Environment | Voxels (`voxels`): Generic/Item/MustExist=∅<br>Type (`type`): Integer/Item/MustExist=[0] | Voxel Values (`voxelValues`): Number/Twig/MustExist=∅ | VoxelDensity |
| Define Voxel Vectors (None) | Nuclei / Environment | Voxels (`voxels`): Generic/Item/MustExist=∅<br>Voxel Vector (`vector`): Vector/Twig/MustExist=∅<br>Frequency (`frequency`): Integer/Twig/MustExist=[1] | Output Voxels (`voxels`): Generic/Item/MustExist=∅ | EnvironmentVectors3 |
| Extract Voxel Vector (None) | Nuclei / Environment | Voxels (`voxels`): Generic/Item/MustExist=∅ | Voxel Vectors (`voxelVector`): Vector/Twig/MustExist=∅ | VoxelVector |
| Voxel Vectors Blend (None) | Nuclei / Environment | Voxels (`voxels`): Generic/Item/MustExist=∅<br>Blend Strength (`blendStrength`): Number/Item/MayBeMissing=[0.25]<br>Blend Range (`range`): Integer/Item/MayBeMissing=[1]<br>Blend Iterations (`iterations`): Integer/Item/MayBeMissing=[1]<br>Wrap Blend (`wrap`): Boolean/Item/MayBeMissing=[false] | Output Voxels (`voxels`): Generic/Item/MustExist=∅ | VoxelBlendVectors2 |
| Define Discrete Vectors (None) | Nuclei / Environment | Voxel Discrete Vectors (`discreteVectors`): Vector/Twig/MustExist=∅ | Discrete Vector Settings (`discreteSettings`): Text/Twig/MustExist=∅ | discretize |
| Construct Voxels (None) | Nuclei / Environment | Voxel Size (`voxelSize`): Number/Item/MustExist=[1.0]<br>X Voxels (`xVoxels`): Integer/Item/MustExist=[100]<br>Y Voxels (`yVoxels`): Integer/Item/MustExist=[100]<br>Z Voxels (`zVoxels`): Integer/Item/MustExist=[1] | Output Voxels (`voxels`): Generic/Item/MustExist=∅ | Environment |
| Construct Slime Particles (None) | Nuclei / Particles | Voxel Field (`voxels`): Generic/Item/MustExist=∅<br>Initial Particle Positions (`particlePos`): Point3/Twig/MayBeMissing=∅<br>Particle Count (`count`): Integer/Item/MustExist=[0]<br>Speed (`speed`): Number/Item/MustExist=[1.3]<br>Sensor Distance (`sensorDistance`): Number/Item/MustExist=[6.0]<br>Sensor Angle (`sensorAngle`): Number/Item/MustExist=[45.0]<br>Rotation Angle (`rotationAngle`): Number/Item/MustExist=[45.0]<br>Deposit (`deposit`): Number/Item/MustExist=[1.0]<br>Wander (`wander`): Number/Item/MustExist=[0.0]<br>Colour (`colour`): Colour/Item/MayBeMissing=["RGB(0.863 1.000 0.000 49%)"] | Output Particle Group (`particles`): Generic/Item/MustExist=∅ | Particle_Slime |
| Solver GPU (None) | Nuclei / Solver | Reset (`reset`): Boolean/Item/MayBeMissing=∅<br>Run (`run`): Boolean/Item/MayBeMissing=∅<br>Voxels (`voxels`): Generic/Item/MayBeMissing=∅<br>Particles (`particles`): Generic/Tree/MayBeMissing=∅<br>Solver Settings (`settings`): Text/Tree/MayBeMissing=∅ | Output Particles (`particles`): Generic/Item/MustExist=∅<br>Output Voxels (`voxels`): Generic/Item/MustExist=∅<br>GPU Status (`status`): Text/Item/MustExist=∅ | Solver |
| Particle Trail Settings (None) | Nuclei / Particles | Trail Size (`trailSize`): Integer/Item/MayBeMissing=[5] | Trail Settings (`trailSettings`): Text/Twig/MustExist=∅ | ParticleTrailSettings |
| Particle Trail Preview (None) | Nuclei / Preview | Particles (`particles`): Generic/Item/MayBeMissing=∅<br>Alpha (`alpha`): Number/Item/MayBeMissing=[0.35]<br>Depth Focus (`depth`): Number/Item/MayBeMissing=[0.55] |  | PreviewParticleTrails |

## Deliberate adaptations

- Solver GPU: Reset, Run, Voxels, Particles, Solver Settings → Output Particles, Output Voxels, GPU Status. Step, Pause, Max and numeric Iteration are removed. A native advancement is one iteration. Settings retain the V4 default of 100000 when no limit token is supplied.
- Migrated graphs with absent/locked/manual GH1 timers retain one advancement per external solution, without scheduling continuously. Active targeting GH1 timers map to native Run, as previously accepted; GH1 timer cadence and shared-target scheduling are not reproduced.
- Point/Curve/Mesh Attractors and Voxel Union/Intersection now use GH1-style Minimum / Maximum / Average context menus; no extra mode ports remain.
- Generic and flattened tree inputs carry shared V4 objects and multi-source settings through GH2. Twig/tree output access follows GH2 data-tree APIs. Optional preview/solver inputs permit disconnected-input cleanup, reset fallback and cached output behavior; serialized requiredness/defaults are listed above.
- Point Charge is the GH1-field bridge under Migration; it uses the standard GH1 component's actual artwork. Its existing warning about merged field strength remains. The early flat Particle Positions ID is hidden and loadable only for older files; new definitions and the starter use Extract Particle Positions.
- Corrected particle-preview case, constructor output names, trail input name and interaction arrows. Threshold spelling is corrected from GH1's “Treshold”. Five adapter mode ports were subsequently removed in favor of GH1-style context menus.
- Icons use `IconInternal` and installed SDK `AbstractIcon.FromBitmap`; GH1 PNG artwork, colour and alpha are reused without redrawing. Intentionally shared artwork stays shared. Plugin artwork is separate. All 42 icons loaded without generic fallback; none was missing or illegible in the inspected palette.

## Compatibility exceptions

Old Max values and wires move to a real Solver Iterations component feeding Solver Settings, preserving the original integer parameter identity. Shared solver parameters retain IDs and their ordered wires. Removed Step/Pause dependencies or numeric Iteration consumers are recorded by parameter/source/recipient ID and stop the upgraded solver with an explicit error. They require manual semantic editing; no obsolete visible port or positional reconnection is retained. Originals and autosaves are untouched.

The six current review files and shipped starter copies were reopened/saved on task-owned copies. The following current review/autosave dependencies require review:

- `reviews\GH2-layouts\Example_Layouts_WORK_IN_PROGRESS\01_Slime Intro.Geometric.ghautosave`: Step port `946050e1-300e-4302-a009-40f1a992ba8f` ← `58f355ed-96a5-4fad-bac4-ebd515cdda0e`.
- `reviews\GH2-layouts\Example_Layouts_WORK_IN_PROGRESS\01_Slime Intro.Geometric.ghautosave`: Pause port `226a3d2e-5bc4-4fbc-9816-e00b0f080992` ← `608f0e46-1e68-4892-8d45-665155455537`.
- `reviews\GH2-layouts\07-aad22ed643ec408080eb2db33efc3f05\07_Gradient_Map_REVIEW.ghautosave`: Pause port `50183f8f-fe0a-4d74-945f-5469ab27f3d1` ← `85ed2399-0d2c-4d92-b306-363669745f21`.

Archive inventory: 849 files, 824 old solvers, 20 Step wires, 22 Pause wires, 8 Max wires and zero numeric Iteration consumers. Counts include historical test fixtures. All exact paths/IDs/values are in `.codex-temp-gh2-reference/interfaces-20261202/removed-ports.json`; all 824 archive transformations pass semantic-ID/wire checks, including the two pre-tree singular Particle Group schemas.

## Verification and captures

- Release build: `interfaces-20261202/final-build.log`, 0 errors; 8 existing dependency/API warnings. No install or publication.
- Actual loaded candidate and MVID: `interface-normal-b84f7639bb944a2e845d08a95edb710e/result.json` and `candidate.json`. Normal Rhino Idle verified Reset 0 → Held 1 → Complete 3, unchanged session/output identities while held, and automatic Max materialization. Explicit migrated solutions gave [1,2,3,3] without scheduling.
- Final all-definition run: see the current task handover for the exact run directory, outcome and scope. Original hashes are retained in the pre-change inventory. This is structural conversion/reopen plus bounded solver lifecycle verification; it is not a new full-size GPU/performance campaign.
- Source-to-artwork bitmap comparison: `interfaces-20261202/icon-source-comparison.json`. Numerical/rendering/performance results from earlier candidates retain their original scope; shared compute/display source was not changed by this task.
- The new `Examples/Slime_Intro.ghz` is copied to the established packaged starter path `Examples/Nuclei4_Slime_Intro.ghz`; their SHA256 values match. Original starter files and autosave remain preserved.

![Toolbar and canvas](images/interfaces-20261202/toolbar-canvas.png)

![Solver at native canvas size](images/run-after-reset-20261202/solver-canvas.png)

![Loaded palette icons at 24px](images/interfaces-20261202/palette-24.png)

## Exact compatibility issues from reopened copies

- `reviews\GH2-layouts\Example_Layouts_WORK_IN_PROGRESS\01_Slime Intro.Geometric.ghautosave`: Step port 946050e1-300e-4302-a009-40f1a992ba8f → 58f355ed-96a5-4fad-bac4-ebd515cdda0e: review required; Pause port 226a3d2e-5bc4-4fbc-9816-e00b0f080992 → 608f0e46-1e68-4892-8d45-665155455537: review required.
- `reviews\GH2-layouts\Example_Layouts_WORK_IN_PROGRESS\01_Slime Intro.DRAFT.ghautosave`: Step port 946050e1-300e-4302-a009-40f1a992ba8f → : review required.
- `reviews\GH2-layouts\07-aad22ed643ec408080eb2db33efc3f05\07_Gradient_Map_REVIEW.ghautosave`: Pause port 50183f8f-fe0a-4d74-945f-5469ab27f3d1 → 85ed2399-0d2c-4d92-b306-363669745f21: review required.
- `src\v4\Nuclei4.GH2\Examples\Nuclei4_Slime_Intro.ghautosave`: Step port 531e7981-0f92-4115-a980-178b35b6f39d → 768160df-0138-4e4e-bc45-0ff5ed3f0f55: review required; Pause port 3ff81dd5-94b1-499b-9c31-6bd4e8515437 → a3155905-88c3-4dd4-b3ef-0d25f4466068: review required.

Earlier candidate suite `interface-all-ec257f6c6a3249e2ab4b9e1f42b41b15/result.json`: PASS, 18 semantic conversion/reopen cases, 11 copied upgrade cases and bounded solver lifecycle. Candidate SHA256 `C8BB98242E9C98D076F849414F716850102514829D9D70E27C62F731F6F5C66A`.

Preservation audit: 821/824 inventoried paths stayed byte-identical. Three pre-existing autosaves changed during execution, still with eight-input solvers: the Geometric and DRAFT review autosaves above, and `.codex-temp-gh2-reference/SlimeIntro-preview7-working-copy-v5-20261201.ghautosave`. The origin of those changes is not established; they were left intact. The runner opens only task-owned copies. Exact hashes are in `interfaces-20261202/original-preservation.json`.

Label parity update: Construct Voxels output is now Output Voxels; Particle Trail Preview input is Particles. Both hosts expose zero outputs on Particle Trail Preview. Fresh constructors and saved readers passed in interface-labels-df7b0f5e84ed4222988930b8ef903f81/result.json, preserving port IDs and connections. The starter now uses the grouped Extract Particle Positions component. The early duplicate is hidden from the palette and retained only to load older files.
