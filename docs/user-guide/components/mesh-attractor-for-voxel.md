# Mesh Attractor for Voxel

Select voxels near mesh surfaces.

**Location:** Nuclei4 → Environment

![Mesh Attractor for Voxel with its connected controls and wires.](../assets/components/mesh-attractor-for-voxel-wired.png)

## Use it

Connect a field to **voxels** and meshes to **attractorMeshes**. Set the minimum and maximum distances from the mesh surfaces to select voxels.

For cells inside a closed mesh, use [Voxel Inclusion in Mesh](voxel-inclusion-in-mesh.md).

## Inputs

Defaults describe a newly placed component.

| Input                                          | Type / access       | Default  | Meaning                                              |
| ---------------------------------------------- | ------------------- | -------- | ---------------------------------------------------- |
| **Voxels** (`voxels`)                          | Generic Data / item | Required | Voxel field or selection to use.                     |
| **Attractor Meshes** (`attractorMeshes`)       | Mesh / list         | Required | Meshes defining the selected surface regions.        |
| **Minimum Range** (`minRange`)                 | Number / item       | 0        | Minimum distance from the attractor, in model units. |
| **Maximum Range** (`maxRange`)                 | Number / item       | 1        | Maximum distance from the attractor, in model units. |
| **Invert Voxel Selection** (`invertSelection`) | Boolean / item      | False    | Keep the other cells of the input field instead.     |

## Outputs

| Output                                           | Type / access       | Meaning                                                          |
| ------------------------------------------------ | ------------------- | ---------------------------------------------------------------- |
| **Output Voxels** (`voxels`)                     | Generic Data / item | Selected or modified voxel field.                                |
| **Output Voxel Positions** (`voxelPosition`)     | Point / tree        | Centers of the selected voxels.                                  |
| **Output Distances to Voxels** (`voxelDistance`) | Number / tree       | Distances paired with the selected voxel centers.                |
| **Output Voxel Indices** (`voxelIndex`)          | Integer / tree      | Indices of the selected voxels, paired with the position output. |

## Distance and resolution

**Minimum Range** and **Maximum Range** set how close to and how far from the mesh surfaces voxels are selected, measured in Rhino model units. The selection follows the voxel resolution, so its boundary may extend beyond the exact requested distance. **Invert Voxel Selection** keeps the other input cells.

Position, distance, and index outputs use matching branches. Keep them together when assigning values from the distances.

## If something is wrong

| Symptom                            | Action                                                  |
| ---------------------------------- | ------------------------------------------------------- |
| Selection follows the surface only | Use Voxel Inclusion in Mesh when you need the interior. |
| No selected voxels                 | Check the mesh location and distance range.             |

## Continue

[Component reference](./)

<details>

<summary>Machine-readable reference (JSON)</summary>

[Download JSON](../reference/components/mesh-attractor-for-voxel.json) · [JSON Schema](../reference/component.schema.json) · [How to read this JSON](../reference/reading-json.md)

Component metadata for scripts and AI tools. Indices are zero-based; defaults are display strings. [Full catalog](../reference/component-contracts.json).

```json
{
  "$schema": "../component.schema.json",
  "schemaVersion": 1,
  "pluginVersion": "4.1.0.0",
  "ghaSha256": "700C1620FD839DD1511E67359961787C8EC08EA595812B2EDED27828F96800C5",
  "component": {
    "name": "Mesh Attractor for Voxel",
    "category": "Nuclei4",
    "subcategory": " Environment",
    "componentGuid": "6bb5c231-45a2-4fd8-8698-93da2b8631aa",
    "dotnetType": "Nuclei4.Voxel_Attractor_Mesh",
    "inputs": [
      {
        "index": 0,
        "name": "Voxels",
        "nickname": "voxels",
        "ghType": "Generic Data",
        "access": "item",
        "optional": false,
        "mapping": "None",
        "defaults": []
      },
      {
        "index": 1,
        "name": "Attractor Meshes",
        "nickname": "attractorMeshes",
        "ghType": "Mesh",
        "access": "list",
        "optional": false,
        "mapping": "Flatten",
        "defaults": []
      },
      {
        "index": 2,
        "name": "Minimum Range",
        "nickname": "minRange",
        "ghType": "Number",
        "access": "item",
        "optional": false,
        "mapping": "None",
        "defaults": [
          "0"
        ]
      },
      {
        "index": 3,
        "name": "Maximum Range",
        "nickname": "maxRange",
        "ghType": "Number",
        "access": "item",
        "optional": false,
        "mapping": "None",
        "defaults": [
          "1"
        ]
      },
      {
        "index": 4,
        "name": "Invert Voxel Selection",
        "nickname": "invertSelection",
        "ghType": "Boolean",
        "access": "item",
        "optional": false,
        "mapping": "None",
        "defaults": [
          "False"
        ]
      }
    ],
    "outputs": [
      {
        "index": 0,
        "name": "Output Voxels",
        "nickname": "voxels",
        "ghType": "Generic Data",
        "access": "item",
        "optional": false,
        "mapping": "None",
        "defaults": []
      },
      {
        "index": 1,
        "name": "Output Voxel Positions",
        "nickname": "voxelPosition",
        "ghType": "Point",
        "access": "list",
        "optional": false,
        "mapping": "None",
        "defaults": []
      },
      {
        "index": 2,
        "name": "Output Distances to Voxels",
        "nickname": "voxelDistance",
        "ghType": "Number",
        "access": "list",
        "optional": false,
        "mapping": "None",
        "defaults": []
      },
      {
        "index": 3,
        "name": "Output Voxel Indices",
        "nickname": "voxelIndex",
        "ghType": "Integer",
        "access": "list",
        "optional": false,
        "mapping": "None",
        "defaults": []
      }
    ]
  }
}
```

</details>
