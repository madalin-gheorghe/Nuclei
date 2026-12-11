"""Compare ordered 02/03 Transport Networks wires against explicit port mappings.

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
 "Nuclei4.VoxelConstructor": ("Nuclei4.GH2.ConstructVoxels", None, None),
 "Nuclei4.Particle_Settings_Population": ("Nuclei4.GH2.Gh2ParticlePopulationSettings", None, None),
 "Nuclei4.Preview_Voxel": ("Nuclei4.GH2.Gh2VoxelPreviewComponent", None, None),
 "Nuclei4.Voxel_Values": ("Nuclei4.GH2.Gh2DefineVoxelValues", None, None),
 "Nuclei4.Preview_Particle": ("Nuclei4.GH2.Gh2ParticlePreviewComponent", None, None),
 "Nuclei4.SolverGPU": ("Nuclei4.GH2.SolverGpu", [4,0,1,7], [1,0,3]),
 "Nuclei4.Voxels_OR": ("Nuclei4.GH2.Gh2VoxelSelectionUnion", None, None),
 "Nuclei4.Voxel_MeshInclusion": ("Nuclei4.GH2.Gh2VoxelMeshInclusion", None, None),
 "Nuclei4.Voxel_Attractor_Point": ("Nuclei4.GH2.Gh2VoxelAttractorPoint", None, None),
 "Nuclei4.Voxel_Extractor_Box": ("Nuclei4.GH2.Gh2ExtractVoxelBoundingBox", None, None),
 "Nuclei4.EnivronmentSettings": ("Nuclei4.GH2.Gh2VoxelSettingsSlime", None, None),
 "Nuclei4.ParticleGroup_Constructor_Slime": ("Nuclei4.GH2.SlimeParticleGroup", None, None),
 "Nuclei4.Iterations": ("Nuclei4.GH2.Gh2Iterations", None, None),
 "Nuclei4.Preview_Particle_Trails_GPU": ("Nuclei4.GH2.ParticleTrailPreview", None, None),
 "Nuclei4.Particle_Settings_Trail": ("Nuclei4.GH2.ParticleTrailSettings", None, None),
 "Grasshopper.Kernel.Special.GH_NumberSlider": ("Grasshopper2.Parameters.Special.NumberSliderObject", None, None),
 "Grasshopper.Kernel.Special.GH_BooleanToggle": ("Grasshopper2.Parameters.Special.ToggleObject", None, None),
 "Grasshopper.Kernel.Special.GH_ValueList": ("Grasshopper2.Parameters.Special.ValueListObject", None, None),
 "Grasshopper.Kernel.Parameters.Param_Mesh": ("Grasshopper2.Parameters.Standard.MeshParameter", None, None),
 "Grasshopper.Kernel.Parameters.Param_Brep": ("Grasshopper2.Parameters.Standard.SurfaceParameter", None, None),
 "Grasshopper.Kernel.Parameters.Param_Point": ("Grasshopper2.Parameters.Standard.Point3Parameter", None, None),
 "CurveComponents.Component_CircleCNR": ("CurveComponents.Circles.CircleNormal", None, None),
 "MathComponents.ExpressionComponents.Component_Expression": ("MathsComponents.Scripting.ExpressionComponent", None, None),
 "LinearXForms.Component_Project": ("TransformComponents.Affine.Project", None, None),
 "VectorComponents.PlaneComponents.Component_XYPlane": ("VectorComponents.Planes.WorldXY", None, None),
 "SurfaceComponents.SurfaceComponents.Component_Extrude": ("SurfaceComponents.Freeform.ExtrudeLinear", None, None),
 "VectorComponents.VectorComponents.Component_UnitVectorZ": ("VectorComponents.Vectors.VectorWorldZ", None, None),
 "SurfaceComponents.AnalysisComponents.Component_AreaProperties": ("AnnotationComponents.Analysis.AreaCentroid", None, None),
 "SurfaceComponents.SurfaceComponents.Component_CapPlanarHoles": ("SurfaceComponents.Breps.CapHoles", None, None),
 "SurfaceComponents.MeshComponents.Component_MeshBRep": ("MeshComponents.Freeform.MeshFromSurface", [0,None], None),
 "CurveComponents.Component_Polygon": ("CurveComponents.Polygons.PolygonRadius", [0,1,2,None], [0,None]),
 "AnalysisComponents.Component_ExplodeCurve": ("CurveComponents.Analysis.ExplodeCurve", [0,None], None),
 "VectorComponents.PointComponents.Component_CullDuplicate": ("VectorComponents.Points.CullDuplicatePoints", None, None),
 "Pufferfish.Components.Components_Curve._5_Curve.BoundingRectangle": ("Grasshopper2.Components.Standard.GH1InteropComponent", None, None),
 "VectorComponents.PointComponents.Component_PopulateRectangle": ("Grasshopper2.Components.Standard.GH1InteropComponent", None, None),
 "AnalysisComponents.Component_PointInRegion": ("Grasshopper2.Components.Standard.GH1InteropComponent", None, None),
 "MathComponents.ArrayComponents.Component_CullPattern": ("DataComponents.Filter.CullByPattern", None, None),
}
SPECIAL_POSITIONS = {
 "02_Minimizing Transport Networks Simple": {
  "Grasshopper.Kernel.Special.GH_BooleanToggle": [((3221,144),(6734,338))],
  "Grasshopper.Kernel.Parameters.Param_Mesh": [((1934.093,309.813),(1904,308))],
  "Grasshopper.Kernel.Parameters.Param_Brep": [((696.601,260.254),(672,259))],
  "Grasshopper.Kernel.Parameters.Param_Point": [((1149.831,270.450),(1189,269))],
  "Grasshopper.Kernel.Special.GH_NumberSlider": [((1816.308,471.842),(1827,471))],
 },
 "03_Minimizing Transport Networks Complex": {
  "Grasshopper.Kernel.Special.GH_BooleanToggle": [((3315,85),(6922,219))],
  "Grasshopper.Kernel.Parameters.Param_Mesh": [((1990.857,253.354),(1960,252))],
  "Grasshopper.Kernel.Parameters.Param_Brep": [((753.365,203.795),(730,202))],
  "Grasshopper.Kernel.Parameters.Param_Point": [((1206.595,213.991),(1247,212))],
  "Pufferfish.Components.Components_Curve._5_Curve.BoundingRectangle": [((1448,407),(1454,406))],
  "VectorComponents.PointComponents.Component_PopulateRectangle": [((1574,498),(1574,497))],
  "AnalysisComponents.Component_PointInRegion": [((1666,433),(1677,432))],
 },
}


def compare(case):
    result = {"status": "blocked", "scope": "02/03 Transport Networks ordered connected endpoints",
              "scope_limits": "connected endpoints only; stored values, timers, geometry, runtime behavior and unconnected helpers unverified; interop owners inferred from position and port signature"}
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
            positions = [dest for source, dest in SPECIAL_POSITIONS[case["name"]].get(obj["type"], []) if math.dist(source, obj["pivot"]) <= 2]
            if positions:
                if len(positions) != 1:
                    raise ValueError("ambiguous explicitly positioned object")
                target_pivot, limit = positions[0], 2
            elif obj["type"] in SPECIAL_POSITIONS[case["name"]] and obj["type"] != "Grasshopper.Kernel.Special.GH_NumberSlider":
                raise ValueError("unrecognized displaced object")
            elif obj["type"] in ("Grasshopper.Kernel.Special.GH_NumberSlider", "Grasshopper.Kernel.Special.GH_ValueList"):
                target_pivot, limit = obj["pivot"], 6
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
                mapping[obj["id"]] = target["id"]
                continue
            if target["ports"] is None:
                raise ValueError("converted ports unavailable")
            if target_type.endswith("GH1InteropComponent"):
                for legacy_side, target_side in (("Input", "Inputs"), ("Output", "Outputs")):
                    if [p["name"] for p in old_ports[legacy_side]] != [p["name"] for p in target["ports"][target_side]]:
                        raise ValueError("interop port signature mismatch")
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
