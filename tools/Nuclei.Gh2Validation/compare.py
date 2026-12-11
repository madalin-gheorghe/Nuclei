"""Compare two captured, ordered tiny-fixture frames without tolerances."""
import argparse
import json
import math
from pathlib import Path


def load(path):
    data = json.loads(Path(path).read_text(encoding="utf-8"))
    dims = data["dimensions"]
    if len(dims) != 3 or any(type(v) is not int or v <= 0 for v in dims):
        raise ValueError("invalid dimensions")
    count = math.prod(dims)
    mask, density, particles = data["active_mask"], data["density"], data["particles"]
    if len(mask) != count or any(type(x) is not bool for x in mask):
        raise ValueError("invalid or truncated active mask")
    if len(density) != count or not particles:
        raise ValueError("empty or truncated capture")
    if len(particles) != data["particle_count"]:
        raise ValueError("particle count mismatch")
    def finite(values):
        return all(type(x) in (int, float) and math.isfinite(x) for x in values)
    if not finite(density):
        raise ValueError("nonfinite density")
    for particle in particles:
        for key in ("position", "direction", "plane_y"):
            if len(particle[key]) != 3 or not finite(particle[key]):
                raise ValueError("invalid particle " + key)
    return data


def compare(a, b):
    for key in ("dimensions", "active_mask", "particle_count", "iteration"):
        if a[key] != b[key]:
            return {"status": "mismatch", "reason": key}
    result = {"status": "pass"}
    for key in ("position", "direction", "plane_y"):
        distances = [math.dist(x[key], y[key]) for x, y in zip(a["particles"], b["particles"])]
        result[key] = {"max": max(distances), "mean": sum(distances) / len(distances)}
        if any(distances):
            result["status"] = "mismatch"
    diffs = [abs(x-y) for x, y in zip(a["density"], b["density"])]
    first = next((i for i, d in enumerate(diffs) if d), None)
    support_a = {i for i, x in enumerate(a["density"]) if x != 0}
    support_b = {i for i, x in enumerate(b["density"]) if x != 0}
    result["density"] = {"max": max(diffs), "mean": sum(diffs) / len(diffs),
                         "first_difference": first,
                         "values": None if first is None else [a["density"][first], b["density"][first]],
                         "support_a": len(support_a), "support_b": len(support_b),
                         "support_only_a": len(support_a-support_b), "support_only_b": len(support_b-support_a)}
    if first is not None:
        result["status"] = "mismatch"
    return result


def check_simulation_frame(reference, frame, initial, deposition_iteration=3):
    """Check a bounded slime fixture. Only the authored reset is paired exactly."""
    if frame["iteration"] == 0:
        result = compare(reference, frame)
        if result["status"] != "pass":
            result["reason"] = "reset state differs"
        return result

    # Each host can take a different path after the first GPU step.
    density = frame["density"]
    result = {"status": "pass", "total_density": sum(density),
              "positive_density_cells": sum(value > 0 for value in density)}
    if frame["iteration"] >= 3:
        before = sorted(p["position"] for p in initial["particles"])
        after = sorted(p["position"] for p in frame["particles"])
        missing_deposit = frame["iteration"] >= deposition_iteration and result["positive_density_cells"] == 0
        if after == before or missing_deposit:
            result.update(status="mismatch", reason="expected motion and positive slime deposition")
    return result


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("reference")
    parser.add_argument("candidate")
    args = parser.parse_args()
    try:
        result = compare(load(args.reference), load(args.candidate))
    except (OSError, ValueError, KeyError, TypeError, json.JSONDecodeError) as exc:
        result = {"status": "blocked", "reason": str(exc)}
    print(json.dumps(result, allow_nan=False, sort_keys=True))
    return {"pass": 0, "mismatch": 1, "blocked": 2}[result["status"]]


if __name__ == "__main__":
    raise SystemExit(main())
