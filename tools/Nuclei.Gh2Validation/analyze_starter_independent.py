"""Frozen-calibration starter pilot; descriptive only, never parity acceptance.

Each sample is repeat 1 from a distinct runner-owned Rhino launch. Repeats 2/3
are retained as raw within-launch diagnostics and are not independent samples.
"""
import argparse
import json
import math
from pathlib import Path

import numpy as np
from compare import compare, load


def read_json(path):
    return json.loads(Path(path).read_text(encoding="utf-8-sig"))


def frame(entry, iteration):
    folder = Path(entry["capture_folder"])
    d = load(folder / f"repeat1-iteration{iteration}.json")
    if d["dimensions"] != [100, 100, 1] or d["particle_count"] != 1000 or d["iteration"] != iteration:
        raise ValueError("capture does not match the starter fixture")
    if not d.get("wrap") or not all(d["active_mask"]):
        raise ValueError("unexpected wrap or mask")
    return d


def check_sample(entry, anchor, anchor_packing):
    if entry["status"] != "captured": raise ValueError("host capture incomplete")
    folder = Path(entry["capture_folder"])
    packing = read_json(folder / "repeat1-packing.json")["fields"]
    if packing != anchor_packing or len(packing) < 60:
        raise ValueError("packed reset inputs differ or are incomplete")
    current = frame(entry, 0)
    if current["settings"] != anchor["settings"] or compare(anchor, current)["status"] != "pass":
        raise ValueError("reset settings, mask or ordered starting planes differ")
    for iteration in (1, 2, 3, 10):
        current = frame(entry, iteration)
        if current["settings"] != anchor["settings"]:
            raise ValueError("resolved settings changed")
    if not any(frame(entry, 10)["density"]):
        raise ValueError("type-7 density empty at iteration 10")


def vectors(d):
    return (np.asarray([p["position"] for p in d["particles"]], dtype=np.float64),
            np.asarray(d["density"], dtype=np.float64))


def metrics(value, anchor):
    pos, den = value; refpos, refden = anchor
    delta = np.abs(pos - refpos)
    if (delta[:, :2] > 100).any(): raise ValueError("position exceeds periodic domain")
    delta[:, :2] = np.minimum(delta[:, :2], 100 - delta[:, :2])
    return {"periodic_position_mean": float(np.linalg.norm(delta, axis=1).mean()),
            "density_mean_abs": float(np.abs(den - refden).mean()),
            "support_difference": int(np.count_nonzero((den != 0) != (refden != 0))),
            "density_total_difference": float(abs(den.sum() - refden.sum())),
            "support_count_difference": int(abs(np.count_nonzero(den) - np.count_nonzero(refden)))}


def mutate(value, kind):
    pos, den = (part.copy() for part in value)
    if kind == "position_x_plus_1": pos[:, 0] = (pos[:, 0] + 1) % 100
    elif kind == "density_scale_0_9": den *= 0.9
    elif kind == "remove_10_percent_nonzero":
        ids = np.flatnonzero(den); n = len(ids) // 10
        if n: den[ids[np.linspace(0, len(ids)-1, n, dtype=int)]] = 0
    else: raise ValueError("unknown mutation")
    return pos, den


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("manifest", type=Path)
    parser.add_argument("stage", choices=("freeze", "evaluate"))
    args = parser.parse_args()
    m = read_json(args.manifest); root = args.manifest.parent
    entries = m["launches"]
    calibration = [e for e in entries if e["phase"] == "calibration"]
    if len(calibration) != m["plan"]["calibration_gh1"] or any(e["host"] != "gh1" for e in calibration):
        raise ValueError("GH1 calibration launches incomplete")
    anchor_entry = calibration[0]
    anchor0 = frame(anchor_entry, 0)
    anchor_packing = read_json(Path(anchor_entry["capture_folder"]) / "repeat1-packing.json")["fields"]
    for entry in calibration: check_sample(entry, anchor0, anchor_packing)
    anchor = {str(i): vectors(frame(anchor_entry, i)) for i in (3, 10)}
    cal_values = {str(i): [metrics(vectors(frame(e, i)), anchor[str(i)]) for e in calibration[1:]] for i in (3, 10)}
    thresholds = {i: {key: max(x[key] for x in rows) for key in rows[0]} for i, rows in cal_values.items()}
    frozen_path = root / "calibration-frozen.json"
    if args.stage == "freeze":
        if any(e["phase"] != "calibration" for e in entries):
            raise ValueError("refusing to freeze after evaluation launches started")
        if frozen_path.exists(): raise ValueError("refusing to overwrite frozen calibration")
        data = {"status": "frozen_exploratory_not_acceptance", "anchor_launch_id": anchor_entry["id"],
                "calibration_launch_ids": [e["id"] for e in calibration], "thresholds": thresholds,
                "qualification": "Per-metric calibration maximum, not a validated tolerance; sample sizes are small."}
        frozen_path.write_text(json.dumps(data, indent=2, allow_nan=False), encoding="utf-8")
        print(json.dumps({"status": data["status"], "path": str(frozen_path)})); return
    frozen = read_json(frozen_path)
    if frozen["calibration_launch_ids"] != [e["id"] for e in calibration] or frozen["thresholds"] != thresholds:
        raise ValueError("calibration no longer matches frozen inputs")
    evaluated = [e for e in entries if e["phase"] == "heldout"]
    expected = m["plan"]["heldout_pairs"]
    if sum(e["host"] == "gh1" for e in evaluated) != expected or sum(e["host"] == "gh2" for e in evaluated) != expected:
        raise ValueError("held-out launches incomplete")
    rows = []
    for entry in evaluated:
        check_sample(entry, anchor0, anchor_packing)
        frames = {}
        for iteration in (3, 10):
            key = str(iteration); value = vectors(frame(entry, iteration))
            actual = metrics(value, anchor[key])
            mutants = {name: metrics(mutate(value, name), anchor[key]) for name in
                       ("position_x_plus_1", "density_scale_0_9", "remove_10_percent_nonzero")}
            frames[key] = {"metrics": actual,
                           "above_calibration_max": {k: actual[k] > thresholds[key][k] for k in actual},
                           "offline_mutations": {name: {"metrics": x, "above_calibration_max":
                               {k: x[k] > thresholds[key][k] for k in x}} for name, x in mutants.items()}}
        rows.append({"launch_id": entry["id"], "host": entry["host"], "order": entry["order"], "frames": frames})
    result = {"status": "exploratory_not_acceptance", "frozen_calibration": str(frozen_path), "launches": rows,
              "limitations": ["One repeat per independent process is the statistical sample; remaining repeats are diagnostic only.",
                              "Calibration maxima are not validated parity bounds; a pass/fail equivalence claim is not made.",
                              "Offline output mutations test metrics rather than live solver sensitivity.",
                              "Host launches may still share GPU/driver drift; temporal stationarity is unverified."]}
    output = root / "heldout-exploratory.json"
    output.write_text(json.dumps(result, indent=2, allow_nan=False), encoding="utf-8")
    print(json.dumps({"status": result["status"], "path": str(output)}))


if __name__ == "__main__":
    main()
