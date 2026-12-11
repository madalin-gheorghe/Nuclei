"""Check only the converted 07 image sampler's inserted colour helper chain.

This is not a full-graph topology comparison or an asset/value check.
"""
import json
import math
import sys
from pathlib import Path


def compare(case):
    result = {"status": "blocked", "scope": "07 image sampler helper chain only",
              "full_graph_status": "unverified", "asset_status": "unverified"}
    try:
        def find(host, type_name, pivot):
            matches = [o for o in case[host + "_inventory"] if o["type"] == type_name
                       and o["pivot"] is not None and math.dist(o["pivot"], pivot) < 3]
            if len(matches) != 1:
                raise ValueError("missing or ambiguous " + type_name)
            return matches[0]
        old_image = find("gh1", "Grasshopper.Kernel.Special.GH_ImageSampler", (1041.905, 280.411))
        old_scale = find("gh1", "LinearXForms.Component_ScaleNU", (952, 379))
        old_number = find("gh1", "Grasshopper.Kernel.Parameters.Param_Number", (1322.958, 355.241))
        image = find("gh2", "Grasshopper2.Parameters.Special.ImageSamplerObject", (1075, 280))
        scale = find("gh2", "TransformComponents.Affine.ScaleNonUniform", (974, 378))
        number = find("gh2", "Grasshopper2.Parameters.Standard.NumberParameter", (1376, 354))
        helper = find("gh2", "MigrationComponents.Core.ColourPropertyMigration", (1297, 355))
        if [p["name"] for p in helper["ports"]["Inputs"]] != ["Colour"] or [p["name"] for p in helper["ports"]["Outputs"]] != ["Property"]:
            raise ValueError("unexpected helper port signature")
        expected_old = {old_image["id"]: [old_scale["ports"]["Output"][0]["id"]],
                        old_number["id"]: [old_image["id"]]}
        expected_new = {image["id"]: [scale["ports"]["Outputs"][0]["id"]],
                        helper["ports"]["Inputs"][0]["id"]: [image["id"]],
                        number["id"]: [helper["ports"]["Outputs"][0]["id"]]}
        differences = []
        for host, expected in (("gh1", expected_old), ("gh2", expected_new)):
            actual = case[host + "_ordered_inputs"]
            for target, sources in expected.items():
                if actual.get(target) != sources:
                    differences.append({"host": host, "target": target, "expected": sources,
                                        "actual": actual.get(target)})
        result.update({"differences": differences,
                       "reopened_ordered_inputs_match": case.get("reopened_ordered_inputs_match"),
                       "source_total_edges": len(case["gh1_edges"]), "converted_total_edges": len(case["gh2_edges"])})
        result["status"] = "pass" if not differences and case.get("reopened_ordered_inputs_match") is True else "mismatch"
    except Exception as exc:
        result["reason"] = str(exc)
    return result


if __name__ == "__main__":
    try:
        data = json.loads((Path(sys.argv[1]) / "archive-pilot.json").read_text(encoding="utf-8-sig"))
        case = next(c for c in data["cases"] if c["name"] == "07_Gradient Map")
        print(json.dumps(compare(case), sort_keys=True))
    except Exception as exc:
        print(json.dumps({"status": "blocked", "reason": str(exc)}))
