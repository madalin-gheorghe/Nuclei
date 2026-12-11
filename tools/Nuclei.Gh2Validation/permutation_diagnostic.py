"""Permutation diagnostic for host-level shifts; this is not an equivalence test."""
import argparse
import json
import random
from pathlib import Path
import numpy as np
from compare import load


def matrix(captures, kind):
    n = len(captures)
    result = np.zeros((n, n), dtype=np.float64)
    for i in range(n):
        for j in range(i):
            if kind == "particle":
                delta = np.abs(captures[i]["positions"] - captures[j]["positions"])
                # This fixture wraps in x and y; report shortest toroidal distance.
                delta[:, :2] = np.minimum(delta[:, :2], 100 - delta[:, :2])
                distance = np.linalg.norm(delta, axis=1).mean()
            elif kind == "density":
                distance = np.abs(captures[i]["density"] - captures[j]["density"]).mean()
            else:
                distance = np.count_nonzero(captures[i]["support"] != captures[j]["support"])
            result[i, j] = result[j, i] = distance
    return result


def statistic(distances, group):
    other = np.setdiff1d(np.arange(len(distances)), group, assume_unique=True)
    return float(2 * distances[np.ix_(group, other)].mean()
                 - distances[np.ix_(group, group)].mean()
                 - distances[np.ix_(other, other)].mean())


parser = argparse.ArgumentParser()
parser.add_argument("run", type=Path)
parser.add_argument("--repeats", type=int, default=30)
parser.add_argument("--permutations", type=int, default=2000)
args = parser.parse_args()
folders = [next(args.run.glob(name + "-tiny-*")) for name in ("gh1", "gh2")]
output = {"qualification": "Exploratory label-permutation tests, not equivalence tests; repeated resets share a host process and are not fully independent. No automatic acceptance or tolerance is inferred.",
          "seed": 812491, "permutations": args.permutations, "frames": {}}
rng = random.Random(output["seed"])
for iteration in (3, 10):
    captures = []
    for folder in folders:
        for repeat in range(1, args.repeats + 1):
            data = load(folder / f"repeat{repeat}-iteration{iteration}.json")
            density = np.array(data["density"], dtype=np.float64)
            captures.append({"positions": np.array([p["position"] for p in data["particles"]], dtype=np.float64),
                             "density": density, "support": density != 0})
    output["frames"][str(iteration)] = {}
    for kind in ("particle", "density", "support"):
        distances = matrix(captures, kind)
        actual = statistic(distances, np.arange(args.repeats))
        at_least = 0
        for _ in range(args.permutations):
            labels = np.array(sorted(rng.sample(range(2 * args.repeats), args.repeats)))
            at_least += statistic(distances, labels) >= actual
        output["frames"][str(iteration)][kind] = {"energy_statistic": actual,
            "permutation_p": (at_least + 1) / (args.permutations + 1)}
print(json.dumps(output, indent=2, allow_nan=False))
