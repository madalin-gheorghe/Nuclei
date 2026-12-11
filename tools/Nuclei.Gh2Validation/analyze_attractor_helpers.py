"""Explain interval adapters in the Attractor Curves archive conversion."""
import json
import sys
from pathlib import Path

root = Path(sys.argv[1])
result = {"status": "blocked", "scope": "interval-to-range adapter explanation only"}
try:
    data = json.loads((root / "archive-pilot.json").read_text())
    case = next(c for c in data["cases"] if c["name"] == "10_Attractor Curves 1")
    def port_index(host, sides):
        index = {}
        for obj in case[host + "_inventory"]:
            for side in sides:
                for n, port in enumerate((obj["ports"] or {}).get(side, [])):
                    index[port["id"]] = (obj["id"], obj["type"].split(".")[-1], side, n)
        return index
    old = port_index("gh1", ("Input", "Output"))
    new = port_index("gh2", ("Inputs", "Outputs"))
    legacy = [(a, b) for a, b in case["gh1_edges"] if old.get(a, (None, None))[1] == "Component_ConstructDomain" and old.get(b, (None, None))[1] == "Component_Range"]
    helpers = [o for o in case["gh2_inventory"] if o["type"].endswith(".DissectInterval")]
    chains = []
    edges = [tuple(e) for e in case["gh2_edges"]]
    for helper in helpers:
        ins, outs = helper["ports"]["Inputs"], helper["ports"]["Outputs"]
        incoming = [a for a, b in edges if b == ins[0]["id"] and new.get(a, (None, None))[1] == "IntervalFromLimits"]
        targets = [(new.get(b), a) for a, b in edges if a in {p["id"] for p in outs} and new.get(b, (None, None))[1] == "RangeFromLimits"]
        valid = len(incoming) == 1 and len(targets) == 2 and targets[0][0][0] == targets[1][0][0] and {v[0][3] for v in targets} == {0, 1}
        chains.append({"helper": helper["id"], "valid": valid})
    result.update({"legacy_interval_edges": len(legacy), "helper_chains": chains,
                   "edge_count_difference": len(case["gh2_edges"]) - len(case["gh1_edges"])})
    result["status"] = "pass" if len(legacy) == len(chains) == 2 and all(c["valid"] for c in chains) and result["edge_count_difference"] == 4 else "mismatch"
except Exception as exc:
    result["reason"] = str(exc)
print(json.dumps(result, sort_keys=True))
