"""Compare ordered 08/09 City Map wires against explicit port mappings.

This checks one captured archive, not all migration schemas or stored values.
Several converted objects are displaced by the host; explicit positions below
identify this archive without using its wires. Interop ownership is inferred.
"""
import json
import math
import sys
from collections import Counter
from pathlib import Path

TYPES = {
    "Nuclei4.Voxel_Settings_Wrap": ("Nuclei4.GH2.Gh2VoxelSettingsWrap", None, None),
    "Nuclei4.Iterations": ("Nuclei4.GH2.Gh2Iterations", None, None),
    "Nuclei4.Particle_Settings_Death": ("Nuclei4.GH2.Gh2ParticleDeathSettings", None, None),
    "Nuclei4.Particle_Settings_Division": ("Nuclei4.GH2.Gh2ParticleDivisionSettings", None, None),
    "Nuclei4.Particle_Settings_Population": ("Nuclei4.GH2.Gh2ParticlePopulationSettings", None, None),
    "Nuclei4.EnivronmentSettings": ("Nuclei4.GH2.Gh2VoxelSettingsSlime", None, None),
    "Nuclei4.ParticleGroup_Constructor_Slime": ("Nuclei4.GH2.SlimeParticleGroup", None, None),
    "Nuclei4.Preview_Particle_Trails_GPU": ("Nuclei4.GH2.ParticleTrailPreview", None, None),
    "Nuclei4.Particle_Settings_Trail": ("Nuclei4.GH2.ParticleTrailSettings", None, None),
    "Nuclei4.Voxel_ImageMapper": ("Nuclei4.GH2.Gh2VoxelImageMapper", None, None),
    "Nuclei4.VoxelConstructor": ("Nuclei4.GH2.ConstructVoxels", None, None),
    "Nuclei4.Voxel_Attractor_Point": ("Nuclei4.GH2.Gh2VoxelAttractorPoint", None, None),
    "Nuclei4.Voxel_Extractor_Box": ("Nuclei4.GH2.Gh2ExtractVoxelBoundingBox", None, None),
    "Nuclei4.ParticleGroup_Constructor_Ant": ("Nuclei4.GH2.ConstructAntParticles", None, None),
    "Nuclei4.EnivronmentSettings_Ant": ("Nuclei4.GH2.Gh2VoxelSettingsAnt", None, None),
    "Nuclei4.Voxel_Values": ("Nuclei4.GH2.Gh2DefineVoxelValues", None, None),
    "Nuclei4.Voxels_OR": ("Nuclei4.GH2.Gh2VoxelSelectionUnion", None, None),
    "Nuclei4.SolverGPU": ("Nuclei4.GH2.SolverGpu", [4, 0, 1, 7], [1, 0, 3]),
    "Nuclei4.Preview_Voxel": ("Nuclei4.GH2.Gh2VoxelPreviewComponent", None, None),
    "Nuclei4.Preview_Particle": ("Nuclei4.GH2.Gh2ParticlePreviewComponent", None, None),
    "Grasshopper.Kernel.Special.GH_NumberSlider": ("Grasshopper2.Parameters.Special.NumberSliderObject", None, None),
    "Grasshopper.Kernel.Special.GH_BooleanToggle": ("Grasshopper2.Parameters.Special.ToggleObject", None, None),
    "Grasshopper.Kernel.Special.GH_ColourSwatch": ("Grasshopper2.Parameters.Special.ColourSwatchObject", None, None),
    "Grasshopper.Kernel.Special.GH_ValueList": ("Grasshopper2.Parameters.Special.ValueListObject", None, None),
    "Grasshopper.Kernel.Parameters.Param_Point": ("Grasshopper2.Parameters.Standard.Point3Parameter", None, None),
    "MathComponents.ArrayComponents.Component_RandomReduce": ("DataComponents.Filter.RandomReduce", [0, 1, 3], [0]),
    "MathComponents.ArrayComponents.Component_ListLength": ("DataComponents.List.ListLength", None, None),
    "MathComponents.OperatorComponents.Component_VariableMultiplication": ("MathsComponents.Operators.Multiplication", None, None),
    "SurfaceComponents.AnalysisComponents.Component_AreaProperties": ("AnnotationComponents.Analysis.AreaCentroid", None, None),
}
SPECIAL_POSITIONS = {
    "Grasshopper.Kernel.Special.GH_BooleanToggle": [((1010,830),(2289,1680)), ((1466,279),(3243,608))],
    "Nuclei4.Voxel_ImageMapper": [((999,181),(990,188)), ((999,425),(990,433))],
    "Nuclei4.ParticleGroup_Constructor_Slime": [((1261,1001),(1266,1000)), ((1261,1014),(1266,1013)), ((1261,1290),(1266,1289))],
}


def compare(case):
    result = {"status": "blocked", "scope": "08/09 City Map ordered connected endpoints",
              "scope_limits": "connected endpoints only; image paths and content, persistent values, timers, runtime behavior and unconnected helpers unverified"}
    try:
        old_edges = case["gh1_edges"]
        referenced = {part for edge in old_edges for part in edge}
        mapping, mapped_objects, used_targets = {}, [], set()
        for obj in case["gh1_inventory"]:
            old_ports = obj["ports"]
            ids = {obj["id"]}
            if old_ports:
                ids.update(port["id"] for ports in old_ports.values() for port in ports)
            if not (ids & referenced):
                continue
            if obj["type"] not in TYPES:
                raise ValueError("unmapped connected type " + obj["type"])
            target_type, input_map, output_map = TYPES[obj["type"]]
            if obj["pivot"] is None:
                raise ValueError("source pivot missing")
            positions = [dest for source, dest in SPECIAL_POSITIONS.get(obj["type"], []) if math.dist(source, obj["pivot"]) <= 2]
            if positions:
                if len(positions) != 1:
                    raise ValueError("ambiguous explicitly positioned object")
                target_pivot, limit = positions[0], 2
            elif obj["type"] in ("Grasshopper.Kernel.Special.GH_BooleanToggle", "Nuclei4.Voxel_ImageMapper", "Nuclei4.ParticleGroup_Constructor_Slime"):
                raise ValueError("unknown interop or toggle identity")
            elif obj["type"].startswith("Nuclei4."):
                old_typed = [t for t in case["gh1_inventory"] if t["type"] == obj["type"]]
                new_typed = [t for t in case["gh2_inventory"] if t["type"] == target_type]
                if len(old_typed) != 1 or len(new_typed) != 1:
                    raise ValueError("ambiguous Nuclei type in case")
                target_pivot, limit = new_typed[0]["pivot"], 0.1
            elif obj["type"] in ("MathComponents.ArrayComponents.Component_RandomReduce", "MathComponents.ArrayComponents.Component_ListLength", "MathComponents.OperatorComponents.Component_VariableMultiplication", "SurfaceComponents.AnalysisComponents.Component_AreaProperties"):
                old_typed = [t for t in case["gh1_inventory"] if t["type"] == obj["type"]]
                new_typed = [t for t in case["gh2_inventory"] if t["type"] == target_type]
                if len(old_typed) != 1 or len(new_typed) != 1:
                    raise ValueError("ambiguous host component type")
                target_pivot, limit = new_typed[0]["pivot"], 0.1
            else:
                target_pivot, limit = obj["pivot"], 4
            candidates = [t for t in case["gh2_inventory"] if t["type"] == target_type
                          and t["pivot"] is not None and math.dist(t["pivot"], target_pivot) <= limit]
            if len(candidates) != 1:
                raise ValueError("ambiguous or missing converted " + obj["type"] + " at " + str(obj["pivot"]))
            target = candidates[0]
            if target["id"] in used_targets:
                raise ValueError("multiple legacy objects map to same converted object")
            used_targets.add(target["id"])
            mapped_objects.append({"source_type": obj["type"], "source_pivot": obj["pivot"],
                                   "target_type": target_type, "target_pivot": target["pivot"]})
            if old_ports is None:
                mapping[obj["id"]] = target["id"]
                continue
            if target["ports"] is None:
                raise ValueError("converted ports unavailable")
            for old_side, new_side, port_map in (("Input", "Inputs", input_map), ("Output", "Outputs", output_map)):
                old_values, new_values = old_ports[old_side], target["ports"][new_side]
                indices = port_map if port_map is not None else list(range(len(old_values)))
                if len(indices) != len(old_values) or len(set(indices)) != len(indices) or any(i < 0 or i >= len(new_values) for i in indices):
                    raise ValueError("incompatible port schema for " + obj["type"])
                for port, index in zip(old_values, indices):
                    mapping[port["id"]] = new_values[index]["id"]
        if referenced - mapping.keys():
            raise ValueError("unmapped endpoint IDs: " + str(sorted(referenced - mapping.keys())))
        if len(set(mapping.values())) != len(mapping):
            raise ValueError("endpoint mapping is not one-to-one")
        expected = Counter((mapping[a], mapping[b]) for a, b in old_edges)
        actual = Counter(tuple(edge) for edge in case["gh2_edges"])
        ordered_expected = {}
        for target, sources in case["gh1_ordered_inputs"].items():
            mapped_target = mapping[target]
            if mapped_target in ordered_expected:
                raise ValueError("duplicate target mapping")
            ordered_expected[mapped_target] = [mapping[source] for source in sources]
        ordered_actual = case["gh2_ordered_inputs"]
        differences = {target: {"expected": ordered_expected.get(target), "actual": ordered_actual.get(target)}
                       for target in sorted(set(ordered_expected) | set(ordered_actual))
                       if ordered_expected.get(target) != ordered_actual.get(target)}
        missing, extra = expected - actual, actual - expected
        result.update({"expected_edges": sum(expected.values()), "actual_edges": sum(actual.values()),
                       "mapped_objects": mapped_objects,
                       "missing_edges": [{"source": a, "target": b, "count": n} for (a, b), n in missing.items()],
                       "extra_edges": [{"source": a, "target": b, "count": n} for (a, b), n in extra.items()],
                       "ordered_differences": differences,
                       "reopened_ordered_inputs_match": case.get("reopened_ordered_inputs_match")})
        result["status"] = "pass" if not missing and not extra and not differences and case.get("reopened_ordered_inputs_match") is True else "mismatch"
    except Exception as exc:
        result["reason"] = str(exc)
    return result


if __name__ == "__main__":
    try:
        data = json.loads((Path(sys.argv[1]) / "archive-pilot.json").read_text(encoding="utf-8-sig"))
        case = next(c for c in data["cases"] if c["name"] == sys.argv[2])
        print(json.dumps(compare(case), sort_keys=True))
    except Exception as exc:
        print(json.dumps({"status": "blocked", "reason": str(exc)}))
