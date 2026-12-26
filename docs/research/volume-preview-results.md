# V4 volume preview measurements, 10 December 2026

These historical GH1 measurements separate GPU drawing from the time spent making a field available. They do not predict frame rates or qualify a later renderer.

## Switching ant fields

The original food pheromone mint-green and base pheromone pink materials have been restored. The ant/slime color-port build did not show a large warmed ray-drawing regression in these tests. A separate cache defect was reproduced when alternating maps. The same RGBA atlas was republished on each field switch, changing its version and invalidating field-specific gradients even while the solver was paused. The fix preserves the shared atlas/version when only the selected channel changes. Actual solver updates still publish a new version, and each map keeps its own gradient texture.

The switch workload requests maps 8, 9 and 8 sequentially and fences the producer GPU context after each request. The paused workload holds iteration 200 fixed. The following-step workload advances the solver once before each trio; its measured access latency can include pending GPU work from that asynchronous update. These values therefore describe access/publication latency after an update, rather than isolated solver execution time. Both runs use the same authored ant example and 250³ grid, in separate fresh Rhino processes. The steady paused table uses observations 1–14. Observation 0 includes completion of queued 200-step warmup work and is excluded from that table: 3631.547 ms before and 3199.505 ms after. All 15 following-step observations are retained. Cross-process field/pixel identity is not assumed.

| Synchronized field-access latency, ms/update | Before | Cache fix | Speedup |
|---|---:|---:|---:|
| Paused food → base → food | 61.186 (60.156–62.075) | 0.143 (0.128–0.308) | **×428.33** |
| Food → base → food following a solver step | 159.286 (156.271–164.178) | 62.187 (61.359–62.815) | **×2.56** |

A speedup of 428.33× applies only to repeatedly accessing paused fields. For live updates the median improvement was 2.56×. Recheck both cases when changing texture ownership.

## Warmed drawing

The actual GH1 definitions were copied and reopened in independent hidden Rhino 9.1.26315.13001 processes. Each successful dynamic run loaded its original objects and identifiers. The source definitions were hash-checked. Slime used `14_3D Intro`; ants used `18_Ants 3D Intro`. After 200 solver iterations, every renderer received one cold draw and six warmups. Twelve advancing solver states and twelve paused camera angles from −30° to +30° followed. All six three-variant draw orders occurred twice per phase. Shared density/gradient handles and versions were identical within every measured trio. Each renderer used its own warm cache and half-resolution target.

Tests used a Radeon 660M with driver 32.0.21030.11004. D3D11 timestamps measured rendering through compositing. Disjoint timestamps were discarded. Each range gives the observed minimum and maximum. The comparison uses the previous and restored ant materials and the previous and current slime display. Running food pheromones were slower at the median. Treat small differences cautiously given the spread.

| Workload, completed GPU ms/draw | Before, median (range) | After, median (range) | Speedup |
|---|---:|---:|---:|
| Food pheromones, running | 15.797 (8.045–55.608) | 17.161 (8.793–54.353) | **×0.92** |
| Food pheromones, paused orbit | 15.137 (13.487–24.966) | 15.157 (12.323–19.346) | **×1.00** |
| Base pheromones, running | 16.440 (14.115–39.005) | 14.576 (12.742–45.328) | **×1.13** |
| Base pheromones, paused orbit | 15.418 (10.505–19.704) | 14.944 (12.144–20.590) | **×1.03** |
| Slime, running | 72.477 (32.893–87.386) | 65.582 (20.662–85.643) | **×1.11** |
| Slime, paused orbit | 53.873 (50.149–58.630) | 52.886 (50.738–55.651) | **×1.02** |

## Solver-free fields

The installed build was current, but GH1 and GH2 only obtained volume textures from registered simulation providers. A directly assigned voxel field therefore fell back to points. The earlier Maximum Density/Speed tests had exercised solver-owned fields and did not cover this case.

A shared D3D11 upload source now packs authored 3D fields into the same atlas layout used by the existing volume renderer. A host-neutral backend accepts samples and dimensions; the shared voxel adapter supplies active-cell values. GH1 and GH2 request this source when no valid solver-provided frame exists. Existing solver textures retain their original route. Scalar fields use R32 textures; food and dynamic fields use RGBA channel packing. Texture dimensions and memory are bounded; unchanged fields reuse textures, upstream field/data changes invalidate them, and component clearing disposes resources. Volume styling remains half-resolution with 128 requested samples.

Both Release builds completed with zero errors. An independent hidden Rhino process loaded the installed GH1 assembly. A small disposable Grasshopper graph connected voxel data through normal component inputs, with zero solvers. It exercised Minimum Density, Maximum Density, Speed, Sensor Distance, Sensor Angle, Rotation Angle, Food and Ant Food. Every selection returned a valid volume frame and no point cloud. Each rendered a visible volume from two camera angles through the half-resolution renderer (400 by 300 target for an 800 by 600 capture). A second request reused the texture/version. Replacing the upstream field advanced the version. Selecting two maps retained the second layer. GH2 compiled against the same adapter; a live GH2 graph was not exercised.
