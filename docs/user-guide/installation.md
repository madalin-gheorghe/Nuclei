# Installation & compatibility

This guide uses **Nuclei V4 in Rhino 9 on Windows**. V4 runs its simulation on the GPU and provides GPU previews for working with particles and voxel fields.

## Choose the matching version

| Edition | Package Manager name | Public Yak release | Supported Rhino | Grasshopper |
| --- | --- | --- | --- | --- |
| V4 GPU | [Nuclei4](https://yak.rhino3d.com/packages/Nuclei4) | 4.2.2 | Rhino 9 on Windows, modern .NET | Grasshopper 1 |
| V4 GPU for GH2 | [Nuclei4-GH2](https://yak.rhino3d.com/packages/Nuclei4-GH2) | 4.2.2 | Rhino 9 on Windows, modern .NET | Grasshopper 2 |
| V3 CPU | [Nuclei3](https://yak.rhino3d.com/packages/Nuclei3) | 3.4.0 | Rhino 8 and 9 | Grasshopper 1 |
| V2 legacy | [Nuclei2](https://yak.rhino3d.com/packages/Nuclei2) | 2.0.5 | Rhino 6–9 on Windows | Grasshopper 1 |

Use the examples for your edition. If you already have Nuclei4 4.2.0 or 4.2.1, update
it to 4.2.2 and restart Rhino before opening Grasshopper 2. The GH2 package
contains the matching V4 runtime, so both editors can open in the same Rhino
session. Do not keep an older direct-file `Nuclei4.gha` beside the package.

## Install V4 with Rhino Package Manager

Use Package Manager in Rhino 9 to install the public V4 release used in this guide.

1. Open **Rhino 9 on Windows**.
2. Run the **PackageManager** command.
3. Search for **Nuclei4** and check the package name and version before installing.
4. Install the package and restart Rhino when prompted.
5. Open Grasshopper 1 and check for the **Nuclei4** tab.

For Grasshopper 2, install **Nuclei4-GH2** from the same Package Manager,
restart Rhino, and open Grasshopper 2. Existing GH1 V4 definitions can then be
converted in GH2; save converted work as a new file to preserve the original.

## Food4Rhino

For older downloads, see the [Nuclei listing on Food4Rhino](https://www.food4rhino.com/en/app/nuclei) and check the edition and Rhino version listed on the download. Use the Yak package names above when you need the exact releases in the table.

## Check your setup

Open Grasshopper in Rhino 9 and look for the **Nuclei4** tab. Confirm that you can find these components:

* **Construct Voxels**
* **Construct Slime Particles**
* **Nuclei4 Solver GPU**
* **Particle Trail Preview**

Use the V4 examples rather than examples from the V2 or V3 folders. If Grasshopper reports missing components when opening a definition, check the installed version before continuing.

If the solver reports an error, read its runtime message and include that message when asking for help.

## Ready to start

Continue to [Your first slime simulation](getting-started/first-slime-simulation.md). It follows the original Slime Intro definition, including its saved groups, controls, and flat simulation field.
