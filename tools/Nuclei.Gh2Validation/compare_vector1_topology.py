"""Compare ordered 12 Vector Fields 1 wires against explicit port mappings.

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
    "Nuclei4.Particle_Settings_Death": ("Nuclei4.GH2.Gh2ParticleDeathSettings", None, None),
    "Nuclei4.Particle_Settings_Division": ("Nuclei4.GH2.Gh2ParticleDivisionSettings", None, None),
    "Nuclei4.Particle_Settings_Population": ("Nuclei4.GH2.Gh2ParticlePopulationSettings", None, None),
    "Nuclei4.EnivronmentSettings": ("Nuclei4.GH2.Gh2VoxelSettingsSlime", None, None),
    "Nuclei4.ParticleGroup_Constructor_Slime": ("Nuclei4.GH2.SlimeParticleGroup", None, None),
    "Nuclei4.Preview_Particle_Trails_GPU": ("Nuclei4.GH2.ParticleTrailPreview", None, None),
    "Nuclei4.Particle_Settings_Trail": ("Nuclei4.GH2.ParticleTrailSettings", None, None),
    "Nuclei4.Voxel_Attractor_Curve": ("Nuclei4.GH2.Gh2VoxelAttractorCurve", None, None),
    "Nuclei4.Voxel_Values": ("Nuclei4.GH2.Gh2DefineVoxelValues", None, None),
    "Nuclei4.Voxel_Values_BlendAll": ("Nuclei4.GH2.Gh2VoxelValuesBlendAll", None, None),
    "Grasshopper.Kernel.Parameters.Param_Curve": ("Grasshopper2.Parameters.Standard.CurveParameter", None, None),
    "Grasshopper.Kernel.Parameters.Param_Number": ("Grasshopper2.Parameters.Standard.NumberParameter", None, None),
    "MathComponents.DomainComponents.Component_ConstructDomain": ("MathsComponents.Intervals.IntervalFromLimits", None, None),
    "MathComponents.DomainComponents.Component_RemapNumbers": ("MathsComponents.Intervals.RemapNumber", None, [0,None]),
    "MathComponents.DomainComponents.Component_NumericBounds": ("MathsComponents.Intervals.NumericBounds", None, None),
    "Nuclei4.Voxel_Vectors": ("Nuclei4.GH2.Gh2DefineVoxelVectors", None, None),
    "Nuclei4.Iterations": ("Nuclei4.GH2.Gh2Iterations", None, None),
    "Grasshopper.Kernel.Parameters.Param_Point": ("Grasshopper2.Parameters.Standard.Point3Parameter", None, None),
    "Grasshopper.Kernel.Special.GH_GraphMapper": ("Grasshopper2.Components.Standard.GraphMapperComponent", None, None),
    "VectorComponents.VectorComponents.Component_Vector2Pt": ("VectorComponents.Vectors.VectorFrom2Points", [0,1,None], [0,None]),
    "MathComponents.OperatorComponents.Component_VariableMultiplication": ("MathsComponents.Operators.Multiplication", None, None),
    "CurveComponents.Component_Line": ("CurveComponents.Lines.Line2Points", None, None),
    "LinearXForms.Component_Move": ("TransformComponents.Rigid.Move", None, None),
    "SurfaceComponents.AnalysisComponents.Component_AreaProperties": ("AnnotationComponents.Analysis.AreaCentroid", None, None),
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
    "Grasshopper.Kernel.Special.GH_ValueList": ("Grasshopper2.Parameters.Special.ValueListObject", None, None),
    "Grasshopper.Kernel.Parameters.Param_Point": ("Grasshopper2.Parameters.Standard.Point3Parameter", None, None),
    "MathComponents.ArrayComponents.Component_RandomReduce": ("DataComponents.Filter.RandomReduce", [0, 1, 3], [0]),
    "MathComponents.ArrayComponents.Component_ListLength": ("DataComponents.List.ListLength", None, None),
    "MathComponents.OperatorComponents.Component_VariableMultiplication": ("MathsComponents.Operators.Multiplication", None, None),
    "SurfaceComponents.AnalysisComponents.Component_AreaProperties": ("AnnotationComponents.Analysis.AreaCentroid", None, None),
}
SPECIAL_POSITIONS = {
 "Grasshopper.Kernel.Special.GH_BooleanToggle": [((3542,91),(7381,232))],
 "Grasshopper.Kernel.Parameters.Param_Point": [((1398.511,291.172),(1368,290)), ((2229.219,291.055),(2199,290)), ((968.847,248.421),(964,247)), ((2228.829,352.245),(2198,351))],
 "Grasshopper.Kernel.Parameters.Param_Number": [((1398.011,477.428),(1368,476)), ((2012.274,482.892),(1982,481))],
 "Grasshopper.Kernel.Special.GH_GraphMapper": [((1774.309,408.139),(1859,482))],
 "MathComponents.DomainComponents.Component_ConstructDomain": [((2491,521),(2490,520)), ((2491,679),(2490,678))],
 "MathComponents.DomainComponents.Component_RemapNumbers": [((1668,496),(1709,495)), ((2573,659),(2616,658)), ((2571,501),(2616,500))],
}


def compare(case):
    result = {"status": "blocked", "scope": "12 Vector Fields 1 ordered connected endpoints",
              "scope_limits": "connected endpoints only; unconnected Remap Clipped and Vector2Pt Unitize/Length unsupported; graph mapper values and runtime unverified"}
    try:
        old_edges = case["gh1_edges"]
        referenced = {part for edge in old_edges for part in edge}
        mapping, mapped_objects, used_targets = {}, [], set()
        graph_target = None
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
            elif obj["type"] in SPECIAL_POSITIONS:
                raise ValueError("unrecognized archive-specific object position")
            elif obj["type"] in ("Grasshopper.Kernel.Special.GH_NumberSlider", "Grasshopper.Kernel.Special.GH_ValueList"):
                target_pivot, limit = obj["pivot"], 4
            else:
                old_typed = [t for t in case["gh1_inventory"] if t["type"] == obj["type"]]
                new_typed = [t for t in case["gh2_inventory"] if t["type"] == target_type]
                if len(old_typed) != 1 or len(new_typed) != 1:
                    raise ValueError("ambiguous object type " + obj["type"])
                target_pivot, limit = new_typed[0]["pivot"], 0.1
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
                if obj["type"] == "Grasshopper.Kernel.Special.GH_GraphMapper":
                    if target["ports"] is None or len(target["ports"]["Inputs"]) != 1 or len(target["ports"]["Outputs"]) != 1:
                        raise ValueError("unexpected graph mapper port schema")
                    mapping[obj["id"]] = target["ports"]["Outputs"][0]["id"]
                    graph_target = (obj["id"], target["ports"]["Inputs"][0]["id"])
                else:
                    mapping[obj["id"]] = target["id"]
                continue
            if target["ports"] is None:
                raise ValueError("converted ports unavailable")
            for old_side, new_side, port_map in (("Input", "Inputs", input_map), ("Output", "Outputs", output_map)):
                old_values, new_values = old_ports[old_side], target["ports"][new_side]
                indices = port_map if port_map is not None else list(range(len(old_values)))
                present = [i for i in indices if i is not None]
                if len(indices) != len(old_values) or len(set(present)) != len(present) or any(i < 0 or i >= len(new_values) for i in present):
                    raise ValueError("incompatible port schema for " + obj["type"])
                for port, index in zip(old_values, indices):
                    if index is None:
                        if port["id"] in referenced: raise ValueError("connected unsupported port in " + obj["type"])
                    else: mapping[port["id"]] = new_values[index]["id"]
        if referenced - mapping.keys():
            raise ValueError("unmapped endpoint IDs: " + str(sorted(referenced - mapping.keys())))
        if len(set(mapping.values())) != len(mapping):
            raise ValueError("endpoint mapping is not one-to-one")
        target_mapping = dict(mapping)
        if graph_target is not None: target_mapping[graph_target[0]] = graph_target[1]
        expected = Counter((mapping[a], target_mapping[b]) for a, b in old_edges)
        actual = Counter(tuple(edge) for edge in case["gh2_edges"])
        ordered_expected = {}
        for target, sources in case["gh1_ordered_inputs"].items():
            mapped_target = target_mapping[target]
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
        case = next(c for c in data["cases"] if c["name"] == "12_Vector Fields 1")
        print(json.dumps(compare(case), sort_keys=True))
    except Exception as exc:
        print(json.dumps({"status": "blocked", "reason": str(exc)}))
