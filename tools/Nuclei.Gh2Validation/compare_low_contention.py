"""Validate host identities and compare every frame in a paired runner result."""
import hashlib
import json
import math
import re
import sys
from pathlib import Path
from compare import check_simulation_frame, load


def sha(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


def loaded(log, name, prefix):
    pattern = rf"^{prefix}={re.escape(name)} LOCATION=(.*?) MVID=([0-9a-fA-F-]+)$"
    matches = re.findall(pattern, log, re.MULTILINE)
    if len(matches) != 1:
        raise ValueError(f"missing or ambiguous loaded {name} identity")
    return matches[0]


def frame_paths(log, repeats):
    paths = [Path(p.strip()) for p in re.findall(r"^CAPTURE=(.*)$", log, re.MULTILINE)]
    if len(paths) != 5 * repeats or len(set(paths)) != 5 * repeats:
        raise ValueError("capture list has missing or duplicate frames")
    return {p.name: p for p in paths}


def main(run, fixture, repeats):
    size, particle_count = 160, 1000
    gh1_id = (run / "gh1-identity.log").read_text(encoding="utf-8-sig")
    gh1_log = (run / "gh1-fixture.log").read_text(encoding="utf-8-sig")
    gh2_id = (run / "gh2-identity.log").read_text(encoding="utf-8-sig")
    gh2_log = (run / "gh2-fixture.log").read_text(encoding="utf-8-sig")
    if gh1_id.count("PROXY=True OBJECT=True") != 3:
        raise ValueError("required GH1 registry entries missing")
    a_core = loaded(gh1_log, "Nuclei4", "LOADED")
    b_core = loaded(gh2_id, "Nuclei4", "ASSEMBLY")
    a_gpu = loaded(gh1_log, "Nuclei4.Gpu.D3D11", "LOADED")
    b_gpu = loaded(gh2_id, "Nuclei4.Gpu.D3D11", "ASSEMBLY")
    adapter = loaded(gh2_id, "Nuclei4.GH2", "ASSEMBLY")
    if a_core[1].lower() != b_core[1].lower() or sha(a_core[0]) != sha(b_core[0]):
        raise ValueError("loaded shared Nuclei4 identities differ")
    if a_gpu[1].lower() != b_gpu[1].lower() or sha(a_gpu[0]) != sha(b_gpu[0]):
        raise ValueError("loaded D3D11 identities differ")
    if Path(a_core[0]).resolve() != (run / "gh1/Libraries/Nuclei4.gha").resolve():
        raise ValueError("GH1 did not load the staged GHA")
    if Path(adapter[0]).resolve() != (run / "gh2/Nuclei4.GH2.rhp").resolve():
        raise ValueError("GH2 did not load the staged adapter")
    a, b = frame_paths(gh1_log, repeats), frame_paths(gh2_log, repeats)
    pack_checks = []
    for repeat in range(1, repeats + 1):
        a_pack = json.loads((a[f"repeat{repeat}-iteration0.json"].parent / f"repeat{repeat}-packing.json").read_text())
        b_pack = json.loads((b[f"repeat{repeat}-iteration0.json"].parent / f"repeat{repeat}-packing.json").read_text())
        group = a_pack["fields"]["GroupData0"]
        if abs(group[0] - 0.1) > 1e-6 or abs(group[1] - 1.0) > 1e-6 or abs(group[3]) > 1e-6 or abs(a_pack["fields"]["GroupData1"][3]) > 1e-6:
            raise ValueError("speed, sensor distance or wander differs from low-contention fixture")
        different = sorted(k for k in a_pack["fields"].keys() | b_pack["fields"].keys()
                           if k not in a_pack["fields"] or k not in b_pack["fields"]
                           or a_pack["fields"][k] != b_pack["fields"][k])
        pack_checks.append({"repeat": repeat, "field_count": len(a_pack["fields"]), "different_fields": different,
                            "gh1_provenance": a_pack["provenance"], "gh2_provenance": b_pack["provenance"]})
    if any(check["different_fields"] or check["field_count"] < 60 for check in pack_checks):
        raise ValueError("reset packed inputs differ or are incomplete")
    comparisons = []
    for iteration in (0, 1, 2, 3, 10):
        ref = load(a[f"repeat1-iteration{iteration}.json"])
        for side, paths in (("gh1", a), ("gh2", b)):
            for repeat in range(1, repeats + 1):
                candidate = load(paths[f"repeat{repeat}-iteration{iteration}.json"])
                if candidate["dimensions"] != [size, size, 1] or candidate["particle_count"] != particle_count or candidate["iteration"] != iteration:
                    raise ValueError("capture does not match fixture specification")
                if not all(candidate["active_mask"]) or not candidate["wrap"] or candidate["settings"] != ref["settings"]:
                    raise ValueError("fixture mask or resolved settings differ")
                if any(float(candidate["settings"][key]) != expected for key, expected in
                       (("Diffuse", 0), ("DiffuseRange", 0), ("Decay", 0), ("DiffusionGradual", 1))):
                    raise ValueError("diffusion settings do not match fixture")
                initial = load(paths[f"repeat{repeat}-iteration0.json"])
                for i, particle in enumerate(initial["particles"]):
                    if particle["position"] != [2.5 + 5 * (i % 32), 2.5 + 5 * (i // 32), 0.5]:
                        raise ValueError("ordered starting points differ from fixture")
                # Bounds follow from 0.1 per step; this catches unexpected motion or wrap.
                max_movement = max(math.dist(x["position"], y["position"])
                                   for x, y in zip(initial["particles"], candidate["particles"]))
                if max_movement > 1.01:
                    raise ValueError("observed movement exceeds the isolation bound")
                if iteration == 10 and max_movement == 0:
                    raise ValueError("no particle movement after ten steps")
                result = check_simulation_frame(ref, candidate, initial, deposition_iteration=10)
                result["max_displacement_from_reset"] = max_movement
                result.update(host=side, repeat=repeat, iteration=iteration)
                comparisons.append(result)
    failure = next((row for row in comparisons if row["status"] != "pass"), None)
    return {"status": "mismatch" if failure else "pass",
            "reason": failure["reason"] if failure else None,
            "acceptance": "controlled reset and bounded motion/deposition",
            "comparisons": comparisons, "packing": pack_checks,
            "identity": {"gh1_core": a_core, "gh2_core": b_core, "gh1_gpu": a_gpu, "gh2_gpu": b_gpu, "adapter": adapter},
            "scope": "low-contention diagnostic only; not starter parity acceptance",
            "limitations": ["Complete starting planes, GPU/driver identity and source-to-binary freshness still require verification.",
                            "Later lifecycle, workflow and release gates are unrun."]}


if __name__ == "__main__":
    try:
        result = main(Path(sys.argv[1]), sys.argv[2], int(sys.argv[3]))
    except Exception as exc:
        result = {"status": "blocked", "reason": str(exc)}
    print(json.dumps(result, sort_keys=True, allow_nan=False))
    raise SystemExit({"pass": 0, "mismatch": 1, "blocked": 2}[result["status"]])
