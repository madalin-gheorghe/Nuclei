"""Explore starter-output metric sensitivity; never score migration acceptance.

Reads existing captures only. Output mutations operate on temporary numpy copies.
Calibration maxima are descriptive, not statistically justified tolerances.
"""
import argparse
import json
from pathlib import Path

import numpy as np

from compare import load


def get_capture(folder, number, iteration):
    value = load(folder / f"repeat{number}-iteration{iteration}.json")
    if value["dimensions"] != [100, 100, 1] or not value.get("wrap"):
        raise ValueError("requires the wrapped 100 x 100 starter fixture")
    if value["iteration"] != iteration or value["particle_count"] != 1000:
        raise ValueError("capture does not match the requested starter frame")
    positions = np.asarray([p["position"] for p in value["particles"]], dtype=np.float64)
    if ((positions[:, :2] < 0) | (positions[:, :2] >= 100)).any():
        raise ValueError("particle outside periodic x/y domain")
    return positions, np.asarray(value["density"], dtype=np.float64)


def metrics(capture, anchor):
    positions, density = capture
    delta = np.abs(positions - anchor[0])
    delta[:, :2] = np.minimum(delta[:, :2], 100 - delta[:, :2])
    return {
        "periodic_position_mean": float(np.linalg.norm(delta, axis=1).mean()),
        "density_mean_abs": float(np.abs(density - anchor[1]).mean()),
        "support_difference": int(np.count_nonzero((density != 0) != (anchor[1] != 0))),
        "density_total_difference": float(abs(density.sum() - anchor[1].sum())),
        "support_count_difference": int(abs(np.count_nonzero(density) - np.count_nonzero(anchor[1]))),
    }


def mutate(capture, kind):
    positions, density = (part.copy() for part in capture)
    if kind == "position_x_plus_1":
        positions[:, 0] = (positions[:, 0] + 1) % 100
    elif kind == "density_scale_0_9":
        density *= 0.9
    elif kind == "remove_10_percent_nonzero":
        indices = np.flatnonzero(density)
        count = len(indices) // 10
        if count:
            density[indices[np.linspace(0, len(indices) - 1, count, dtype=int)]] = 0
    else:
        raise ValueError("unknown mutation")
    return positions, density


def summarize(samples, thresholds):
    return {key: {"median": float(np.median([s[key] for s in samples])),
                  "minimum": float(min(s[key] for s in samples)),
                  "maximum": float(max(s[key] for s in samples)),
                  "above_calibration_max": sum(s[key] > thresholds[key] for s in samples),
                  "sample_count": len(samples)} for key in thresholds}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("run", type=Path)
    parser.add_argument("--repeats", type=int, default=30)
    parser.add_argument("--iteration", type=int, choices=(3, 10), default=10)
    args = parser.parse_args()
    if args.repeats < 6:
        parser.error("at least six captures per host are needed for a split")
    folders = []
    for host in ("gh1", "gh2"):
        matches = list(args.run.glob(host + "-tiny-*"))
        if len(matches) != 1:
            raise ValueError(f"expected exactly one {host} capture folder")
        folders.append(matches[0])
    gh1, gh2 = ([get_capture(folder, n, args.iteration)
                 for n in range(1, args.repeats + 1)] for folder in folders)
    anchor = gh1[0]
    calibration_end = 1 + (args.repeats - 1) // 2
    calibration = [metrics(x, anchor) for x in gh1[1:calibration_end]]
    heldout = [metrics(x, anchor) for x in gh1[calibration_end:]]
    candidate = [metrics(x, anchor) for x in gh2]
    thresholds = {key: max(sample[key] for sample in calibration) for key in calibration[0]}
    result = {
        "status": "exploratory_not_acceptance",
        "limitations": [
            "Calibration maxima are descriptive cutoffs, not validated acceptance tolerances.",
            "Repeated captures in one host process may not be independent; do not treat pair counts as sample counts.",
            "Offline output mutations test these metrics, not how the GPU responds to changed inputs.",
            "The anchor and split are fixed by capture order; results depend on that choice and candidate identity.",
            "A non-exceedance or weak response is not evidence of behavioral equivalence."
        ],
        "run": str(args.run.resolve()), "iteration": args.iteration, "repeats_per_host": args.repeats,
        "anchor": "GH1 repeat 1", "calibration_gh1_repeats": [2, calibration_end],
        "heldout_gh1_repeats": [calibration_end + 1, args.repeats],
        "calibration_maxima": thresholds,
        "gh1_heldout": summarize(heldout, thresholds),
        "gh2_unmodified": summarize(candidate, thresholds),
        "gh2_offline_mutations": {kind: summarize([metrics(mutate(v, kind), anchor) for v in gh2], thresholds)
                                  for kind in ("position_x_plus_1", "density_scale_0_9", "remove_10_percent_nonzero")},
    }
    print(json.dumps(result, indent=2, allow_nan=False))


if __name__ == "__main__":
    main()
