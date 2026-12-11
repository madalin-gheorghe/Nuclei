"""Summarize within-host and cross-host variation without imposing tolerance."""
import argparse
import itertools
import json
import statistics
from pathlib import Path
from compare import compare, load


def summarize(values):
    values = sorted(values)
    return {"min": values[0], "median": statistics.median(values), "max": values[-1]}


def metrics(pairs):
    position_max, position_mean, density_max, density_mean, changed, support_delta = [], [], [], [], [], []
    for a, b in pairs:
        result = compare(a, b)
        if "position" not in result:
            raise ValueError("capture metadata mismatch: " + result["reason"])
        position_max.append(result["position"]["max"])
        position_mean.append(result["position"]["mean"])
        density_max.append(result["density"]["max"])
        density_mean.append(result["density"]["mean"])
        changed.append(sum(x["position"] != y["position"] for x, y in zip(a["particles"], b["particles"])))
        support_delta.append(result["density"]["support_only_a"] + result["density"]["support_only_b"])
    return {"pair_count": len(position_max), "position_max": summarize(position_max),
            "position_mean": summarize(position_mean), "density_max": summarize(density_max),
            "density_mean": summarize(density_mean), "changed_particles": summarize(changed),
            "density_support_symmetric_difference": summarize(support_delta)}


parser = argparse.ArgumentParser()
parser.add_argument("run", type=Path)
parser.add_argument("--repeats", type=int, default=10)
args = parser.parse_args()
folders = {name: next(args.run.glob(name + "-tiny-*")) for name in ("gh1", "gh2")}
output = {"qualification": "Descriptive pairwise variation only; pairs are correlated and no acceptance tolerance is inferred.", "frames": {}}
for iteration in (0, 1, 2, 3, 10):
    captures = {name: [load(folder / f"repeat{n}-iteration{iteration}.json") for n in range(1, args.repeats + 1)]
                for name, folder in folders.items()}
    output["frames"][str(iteration)] = {
        "gh1_within": metrics(itertools.combinations(captures["gh1"], 2)),
        "gh2_within": metrics(itertools.combinations(captures["gh2"], 2)),
        "between": metrics(itertools.product(captures["gh1"], captures["gh2"]))}
print(json.dumps(output, indent=2, allow_nan=False))
