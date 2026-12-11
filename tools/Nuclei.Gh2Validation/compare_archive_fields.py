"""Describe differences in GH1/GH2 reset-input buffers, without inventing tolerance."""
import json
import sys
from pathlib import Path
import numpy as np

root = Path(sys.argv[1])
result = {"status": "blocked", "scope": "selected authored reset-input buffers", "cases": []}
try:
    pilot = json.loads((root / "archive-pilot.json").read_text())
    for case in pilot["cases"]:
        comparison = {"name": case["name"], "fields": {}}
        result["cases"].append(comparison)
        if "gh1_input_fields" not in case or "gh2_input_fields" not in case: raise ValueError("missing reset-input capture")
        for name, a in case["gh1_input_fields"].items():
            b = case["gh2_input_fields"].get(name)
            if a is None or b is None:
                comparison["fields"][name] = {"status": "pass" if a is None and b is None else "mismatch", "presence": [a is not None, b is not None]}
                continue
            if a["element_type"] != b["element_type"] or a["length"] != b["length"]: raise ValueError("buffer schema mismatch: " + name)
            types = {"Single": "<f4", "UInt32": "<u4", "Int32": "<i4"}
            if a["element_type"] not in types: raise ValueError("unsupported buffer type " + a["element_type"])
            left = np.fromfile(a["path"], dtype=types[a["element_type"]])
            right = np.fromfile(b["path"], dtype=types[b["element_type"]])
            if len(left) != a["length"] or len(right) != b["length"]: raise ValueError("truncated buffer")
            if not np.isfinite(left).all() or not np.isfinite(right).all(): raise ValueError("nonfinite buffer")
            diff = np.abs(left.astype(np.float64) - right.astype(np.float64))
            changed = np.flatnonzero(diff != 0)
            comparison["fields"][name] = {"status": "pass" if changed.size == 0 else "mismatch", "count": int(left.size),
                "changed": int(changed.size), "max_abs": float(diff.max(initial=0)), "mean_abs": float(diff.mean()) if diff.size else 0,
                "first_difference": None if changed.size == 0 else {"index": int(changed[0]), "gh1": float(left[changed[0]]), "gh2": float(right[changed[0]])}}
            if name == "ActiveVoxelFlags" and a["element_type"] == "UInt32":
                only_a = np.bitwise_and(left, np.bitwise_not(right))
                only_b = np.bitwise_and(right, np.bitwise_not(left))
                comparison["fields"][name]["gh1_only_active_bits"] = int(np.unpackbits(only_a.view(np.uint8)).sum())
                comparison["fields"][name]["gh2_only_active_bits"] = int(np.unpackbits(only_b.view(np.uint8)).sum())
            if name == "VoxelDensityLimits":
                comparison["fields"][name]["unset_marker_disagreements"] = int(np.count_nonzero((left == -1) != (right == -1)))
        override = case.get("curve_override_diagnostic", {})
        if override.get("status") == "captured":
            name = "VoxelDensityLimits"
            left = np.fromfile(case["gh1_input_fields"][name]["path"], dtype="<f4")
            right = np.fromfile(override["fields"][name]["path"], dtype="<f4")
            if len(left) != len(right): raise ValueError("override buffer length mismatch")
            delta = np.abs(left.astype(np.float64) - right.astype(np.float64))
            comparison["identical_curve_override"] = {"changed": int(np.count_nonzero(delta)), "max_abs": float(delta.max(initial=0)),
                                                       "unset_marker_disagreements": int(np.count_nonzero((left == -1) != (right == -1)))}
        mesh_override = case.get("mesh_override_diagnostic", {})
        if mesh_override.get("status") == "captured":
            name = "ActiveVoxelFlags"
            left = np.fromfile(case["gh1_input_fields"][name]["path"], dtype="<u4")
            right = np.fromfile(mesh_override["fields"][name]["path"], dtype="<u4")
            if len(left) != len(right): raise ValueError("mesh override buffer length mismatch")
            comparison["identical_mesh_override"] = {"active_bit_disagreements": int(np.unpackbits(np.bitwise_xor(left, right).view(np.uint8)).sum())}
        if "gh1_scalar" in case and "gh2_scalar" in case:
            a, b = case["gh1_scalar"], case["gh2_scalar"]
            if a["field_index"] != b["field_index"] or a["count"] != b["count"]: raise ValueError("scalar field schema mismatch")
            left = np.fromfile(a["values_path"], dtype="<f8"); right = np.fromfile(b["values_path"], dtype="<f8")
            active_a = np.fromfile(a["active_path"], dtype="u1"); active_b = np.fromfile(b["active_path"], dtype="u1")
            if len(left) != a["count"] or len(right) != b["count"] or len(active_a) != len(left) or len(active_b) != len(right): raise ValueError("truncated scalar field")
            if not np.isfinite(left).all() or not np.isfinite(right).all(): raise ValueError("nonfinite scalar field")
            delta = np.abs(left - right)
            comparison["authored_scalar"] = {"field_index": a["field_index"], "count": len(left), "active_gh1": int(active_a.sum()), "active_gh2": int(active_b.sum()),
                "active_disagreements": int(np.count_nonzero(active_a != active_b)), "changed": int(np.count_nonzero(delta)),
                "max_abs": float(delta.max(initial=0)), "mean_abs": float(delta.mean()),
                "status": "pass" if np.array_equal(active_a, active_b) and not np.any(delta) else "mismatch"}
        elif case["name"] == "15_Function Voxels":
            raise ValueError("function voxel scalar capture missing in at least one host")
        if "gh1_multiplier" in case and "gh2_multiplier" in case:
            a, b = case["gh1_multiplier"], case["gh2_multiplier"]
            left = np.fromfile(a["path"], dtype="<f8"); right = np.fromfile(b["path"], dtype="<f8")
            if len(left) != a["count"] or len(right) != b["count"]: raise ValueError("truncated multiplier data")
            if len(left) != len(right):
                comparison["multiplier"] = {"status": "mismatch", "gh1_count": len(left), "gh2_count": len(right), "branches": [a["branches"], b["branches"]]}
            else:
                delta = np.abs(left - right)
                comparison["multiplier"] = {"status": "pass" if not np.any(delta) and a["branches"] == b["branches"] else "mismatch",
                    "count": len(left), "branches": [a["branches"], b["branches"]], "changed": int(np.count_nonzero(delta)), "max_abs": float(delta.max(initial=0))}
        if "gh1_remap_input" in case and "gh2_remap_input" in case:
            a, b = case["gh1_remap_input"], case["gh2_remap_input"]
            left = np.fromfile(a["path"], dtype="<f8"); right = np.fromfile(b["path"], dtype="<f8")
            if len(left) != a["count"] or len(right) != b["count"]: raise ValueError("truncated remap input")
            if len(left) != len(right):
                comparison["remap_input"] = {"status": "mismatch", "gh1_count": len(left), "gh2_count": len(right)}
            else:
                delta = np.abs(left - right)
                comparison["remap_input"] = {"status": "pass" if not np.any(delta) else "mismatch", "count": len(left),
                    "changed": int(np.count_nonzero(delta)), "max_abs": float(delta.max(initial=0)),
                    "gh1_range": [float(left.min()), float(left.max())], "gh2_range": [float(right.min()), float(right.max())]}
    result["status"] = "mismatch" if any(f["status"] != "pass" for c in result["cases"] for f in list(c["fields"].values()) + ([c["authored_scalar"]] if "authored_scalar" in c else []) + ([c["multiplier"]] if "multiplier" in c else [])) else "pass"
except Exception as exc:
    result["reason"] = str(exc)
print(json.dumps(result, sort_keys=True))
