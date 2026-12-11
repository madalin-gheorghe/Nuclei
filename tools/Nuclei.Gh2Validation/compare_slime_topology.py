"""Check Slime Intro endpoints against explicit GH1-to-GH2 port semantics."""
import json
import math
import sys
from pathlib import Path

root = Path(sys.argv[1])
result = {"status": "blocked", "scope": "01 Slime Intro ordered wire endpoints"}
try:
    pilot = json.loads((root / "archive-pilot.json").read_text())
    case = next(c for c in pilot["cases"] if c["name"] == "01_Slime Intro")
    # Explicit semantics: same-order ports except the GH2 solver's reordered API.
    types = {
        "Nuclei4.VoxelConstructor": ("Nuclei4.GH2.ConstructVoxels", None, None),
        "Nuclei4.SolverGPU": ("Nuclei4.GH2.SolverGpu", [4, 0, 1, 7], [1, 0, 3]),
        "Nuclei4.ParticleGroup_Constructor_Slime": ("Nuclei4.GH2.SlimeParticleGroup", None, None),
        "Nuclei4.EnivronmentSettings": ("Nuclei4.GH2.Gh2VoxelSettingsSlime", None, None),
        "Nuclei4.Preview_Particle_Trails_GPU": ("Nuclei4.GH2.ParticleTrailPreview", None, None),
        "Nuclei4.Particle_Settings_Trail": ("Nuclei4.GH2.ParticleTrailSettings", None, None),
        "Grasshopper.Kernel.Special.GH_NumberSlider": ("Grasshopper2.Parameters.Special.NumberSliderObject", None, None),
        "Grasshopper.Kernel.Special.GH_BooleanToggle": ("Grasshopper2.Parameters.Special.ToggleObject", None, None),
    }
    old_edges = case["gh1_edges"]
    referenced = {part for edge in old_edges for part in edge}
    new_objects = case["gh2_inventory"]
    mapping = {}
    mapped_objects = []
    for obj in case["gh1_inventory"]:
        old_ports = obj["ports"]
        ids = {obj["id"]}
        if old_ports:
            ids.update(port["id"] for ports in old_ports.values() for port in ports)
        if not (ids & referenced): continue
        if obj["type"] not in types: raise ValueError("unmapped connected source type " + obj["type"])
        target_type, input_map, output_map = types[obj["type"]]
        candidates = []
        typed = [t for t in new_objects if t["type"] == target_type]
        old_same_type = [o for o in case["gh1_inventory"] if o["type"] == obj["type"]]
        unique_type = len(typed) == 1 and len(old_same_type) == 1
        for target in new_objects:
            if target["type"] != target_type or obj["pivot"] is None or target["pivot"] is None: continue
            distance = math.dist(obj["pivot"], target["pivot"])
            if distance <= 15 or unique_type: candidates.append((distance, target))
        candidates.sort(key=lambda x: x[0])
        if len(candidates) != 1: raise ValueError("ambiguous or missing converted object at " + str(obj["pivot"]))
        target = candidates[0][1]
        mapped_objects.append({"source": obj["type"], "target": target_type, "distance": candidates[0][0]})
        if old_ports is None:
            mapping[obj["id"]] = target["id"]
            continue
        new_ports = target["ports"]
        if new_ports is None: raise ValueError("converted component ports unavailable")
        for old_side, new_side, port_map in (("Input", "Inputs", input_map), ("Output", "Outputs", output_map)):
            old_values, new_values = old_ports[old_side], new_ports[new_side]
            positions = port_map if port_map is not None else list(range(len(old_values)))
            if len(positions) != len(old_values) or any(i >= len(new_values) for i in positions):
                raise ValueError("incompatible port schema for " + obj["type"])
            for old_port, index in zip(old_values, positions): mapping[old_port["id"]] = new_values[index]["id"]
    missing = sorted(referenced - mapping.keys())
    if missing: raise ValueError("unmapped endpoint IDs: " + str(missing))
    expected = sorted((mapping[source], mapping[target]) for source, target in old_edges)
    actual = sorted(tuple(edge) for edge in case["gh2_edges"])
    result.update({"expected_count": len(expected), "actual_count": len(actual), "mapped_objects": mapped_objects,
                   "missing_edges": sorted(set(expected) - set(actual)), "extra_edges": sorted(set(actual) - set(expected))})
    result["unordered_status"] = "pass" if expected == actual else "mismatch"
    if "gh1_ordered_inputs" not in case or "gh2_ordered_inputs" not in case:
        raise ValueError("ordered source capture is absent; prior runs only establish unordered endpoints")
    ordered_expected = {}
    for target, sources in case["gh1_ordered_inputs"].items():
        mapped_target = mapping[target]
        if mapped_target in ordered_expected: raise ValueError("multiple GH1 inputs map to one GH2 input")
        ordered_expected[mapped_target] = [mapping[source] for source in sources]
    ordered_actual = case["gh2_ordered_inputs"]
    differences = {target: {"expected": ordered_expected.get(target), "actual": ordered_actual.get(target)}
                   for target in sorted(set(ordered_expected) | set(ordered_actual))
                   if ordered_expected.get(target) != ordered_actual.get(target)}
    result["ordered_differences"] = differences
    result["reopened_ordered_inputs_match"] = case.get("reopened_ordered_inputs_match")
    result["status"] = "pass" if expected == actual and not differences and case.get("reopened_ordered_inputs_match") is True else "mismatch"
except Exception as exc:
    result["reason"] = str(exc)
print(json.dumps(result, sort_keys=True))
