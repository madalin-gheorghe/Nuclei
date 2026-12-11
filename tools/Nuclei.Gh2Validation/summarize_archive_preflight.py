"""Merge per-run archive preflights without claiming full archive acceptance."""
import json
import subprocess
import sys
from pathlib import Path

result = {"status": "blocked", "scope": "conversion and save/reopen preflight; not full archive acceptance", "cases": []}
result["replay"] = subprocess.list2cmdline([sys.executable, str(Path(__file__).resolve()), *sys.argv[1:]])
try:
    roots = [Path(p) for p in sys.argv[1:]]
    candidate = None
    cases = {}
    replaced = []
    for root in roots:
        summary = json.loads((root / "summary.json").read_text(encoding="utf-8-sig"))
        if candidate is None: candidate = summary["candidate"]
        if summary["candidate"] != candidate: raise ValueError("different candidate binaries in preflight inputs")
        data = json.loads((root / "archive-pilot.json").read_text(encoding="utf-8-sig"))
        for case in data["cases"]:
            name = case["name"]
            if name in cases: replaced.append({"name": name, "previous_run": cases[name]["source_run"], "selected_run": str(root)})
            cases[name] = {"name": name, "source_run": str(root), "status": case["status"],
                "gh1_wires": len(case.get("gh1_edges", [])), "gh2_wires": len(case.get("gh2_edges", [])),
                "reopened_types_match": case.get("reopened_types_match"), "reopened_edges_match": case.get("reopened_edges_match"),
                "gh1_interop_count": len(case.get("gh1_interop_objects", [])),
                "gh1_runtime": case.get("gh1_runtime", {}).get("status", "unrun"),
                "gh2_runtime": case.get("runtime", {}).get("status", "unrun")}
    directory = Path(r"C:\Nuclei\examples\v4")
    expected = {p.stem for p in directory.glob("*.gh")}
    result["candidate_sha256"] = candidate
    result["replaced_cases"] = replaced
    result["cases"] = [cases[k] for k in sorted(cases)]
    result["missing"] = sorted(expected - cases.keys())
    result["extra"] = sorted(cases.keys() - expected)
    if len(expected) != 18 or result["missing"] or result["extra"]: raise ValueError("archive inventory incomplete")
    if any(c["status"] != "converted_unverified" or not c["reopened_types_match"] or not c["reopened_edges_match"] for c in cases.values()):
        raise ValueError("one or more conversion preflights did not complete")
    result["status"] = "preflight_complete"
    result["first_unrun"] = "independent original-to-converted endpoint mapping, dependencies and nonempty runtime checks for each definition"
except Exception as exc:
    result["reason"] = str(exc)
print(json.dumps(result, sort_keys=True))
