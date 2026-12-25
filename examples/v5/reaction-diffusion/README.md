# Nuclei 5 for Grasshopper 1

Open Rhino 9, start Grasshopper and use **File → Open**. Start with **03A**. All eight examples open paused. Use the 50 ms Trigger to play or pause and press **Reset** to start from the current seed. The opening overview fits a 956 × 842 canvas. Select **Play and reset** to reach the Trigger, choose a group by name to edit its controls, and return to **Whole definition** to follow the wires.

## What to try

| File | Change | What to watch |
|---|---|---|
| [03A · Live controls](./03A_Live_Controls.gh) | Start at Speed 1.30 and Kill 0.065. Change Speed, then Kill. Move Substeps from 1 to 4. | Trails and chemistry continue from the same state. One shared step adds `0.003 × slime` to B once, then runs the chosen number of RD updates. |
| [03B · Slime to Feed](./03B_Slime_to_Feed.gh) | Compare a seeded area with a uniform patch beyond the seed. | Slime sets Feed to `0.02 + 0.04 × clamp(A,0,1)`. Feed alone cannot create B in a uniform region with A = 1 and B = 0. |
| [03C · Slime to B](./03C_Slime_to_B.gh) | Switch gain from 0.003 to 0.020. | A stronger deposit changes B outside the starting disks. |
| [03D · B to Speed](./03D_B_to_Speed.gh) | Change the authored Speed. | B multiplies that speed by `0.5 + 1.5 × clamp(B,0,1)`. At B = 0.25 the factor is 0.875. |
| [03E · Two way](./03E_Two_Way.gh) | On a duplicate, pause and disconnect one recipe wire from Brain. Resume, then reconnect it to compare. | Slime changes Feed and B. B changes movement, which changes later deposits. |
| [03F · Three systems](./03F_Three_Systems.gh) | Follow an ant from the food patch. Enable its food pheromone in Viewport layers. | A food pheromone above 0.5 adds 0.02 to B. Slime sets Feed and B adjusts slime speed. |
| [03G · RD presets](./03G_RD_Presets.gh) | Right-click RD Settings, select **Preset**, choose Spots, Stripes or Branching, then Reset. Compare after 2,000 updates. | Standalone RD uses five fixed disks of radius 6. Wired settings override the preset. The initial geometry affects the pattern. |
| [03H · Spatial controls](./03H_Spatial_Controls.gh) | Enable one map at a time, then switch Particle transport on. | Try the half-grid diffusion maps, reduced reaction patch, frozen strip, wall, directional diffusion and X advection. Particle motion drives Y velocity with a ±0.05 bound. |

Formula letters identify local input wires. The A input on a formula can mean slime, pheromone or a concentration. Follow its Field Reference to see which.

## Controls

- **Substeps** accepts integers from 1 to 64. One public tick always applies each recipe once. Substeps multiply the number of internal integrations. The timestep applies to each integration. For uniform diffusion keep `4 × dt × max(Da,Db) ≤ 1`. Spatial stability also depends on the local weights and outward flow.
- **Viewport layers** selects the fields. Right-click Voxel Preview and open **Layer settings** to adjust range, tint, visibility and opacity by owner. RD is the background. Slime and ant trails appear above it. Use **Request RD samples** explicitly when you need numerical values.
- **Spatial maps** take a single number or a full 128 × 128 flat map in these examples. Angles resolve to 0°, 45°, 90° or 135°. Velocity uses cells per RD time unit. A frozen cell retains its concentration while a wall also blocks exchange through its faces.
- **Reset** applies pending seeds, spawn positions and structural changes. During a pause, ordinary edits wait for the next accepted step. See [migration on a duplicate](MIGRATION.md) for older definitions.
