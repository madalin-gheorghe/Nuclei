# Migrating a GH1 definition on a copy

1. Save a duplicate and pause its Trigger. Keep the original as a comparison. Record the Setup outputs, recipe destinations and any consumers outside the group you plan to copy.
2. Connect one **Construct Voxels** grid to particle construction and each new **Simulation Setup**. Place one Setup per independent simulation. Give each a descriptive nickname.
3. For slime or ants, wire the groups for that species to **Initial Conditions** and particle settings to **Settings**. For reaction–diffusion, use **RD Seed** and **RD Settings**. When the Setup receives the shared grid, the seed’s optional Grid input can stay empty.
4. Reconnect Brain, Field Reference, Apply Field and Simulation Result to their respective Setup outputs. In copied groups reconnect internal owners to their new instances. Keep external wires attached to the original owners they describe. Check the destination field and write mode on every Apply Field.
5. For a standalone solver, connect its Setup input. On the particle solver disconnect the old Voxels, Particles and Solver Settings wires first. Keep a single Trigger targeting only the intended solver.
6. Verify Setup type labels, grid alignment, owner identities, saved lists and preview layers. Reset, pulse once and check counters. Retire obsolete components from the duplicate only when their consumers have been remapped.

Older Setup components retain their original identities for loading existing files. On graphs saved with the new clock policy, recipe changes wait for the next accepted pulse. Older manual workflows can combine a recipe change with a forced solve.

A previous cold Explorer opening failed on this machine. Open Rhino 9 first, launch Grasshopper and use **File → Open** while the cause remains under investigation.
