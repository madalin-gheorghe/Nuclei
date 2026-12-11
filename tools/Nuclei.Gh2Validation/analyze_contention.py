"""Find swapped destination cells between recorded iteration-3 runs.

This detects an observed pattern, not the actual GPU claims or their ordering.
"""
import argparse
import json
import math
from pathlib import Path


def load(folder, repeat, iteration):
    with (folder / f"repeat{repeat}-iteration{iteration}.json").open(encoding="utf-8") as stream:
        return json.load(stream)


def cell(position):
    return tuple(math.floor(value) for value in position)


def analyze(reference, candidate, repeat):
    start = load(reference, 1, 2)
    candidate_start = load(candidate, repeat, 2)
    if start["particles"] != candidate_start["particles"]:
        raise ValueError("ordered iteration-2 input states differ")
    a = load(reference, 1, 3)["particles"]
    b = load(candidate, repeat, 3)["particles"]
    changed = [i for i in range(len(a)) if a[i]["position"] != b[i]["position"]]
    swaps = []
    for offset, i in enumerate(changed):
        for j in changed[offset + 1:]:
            a_i, a_j = cell(a[i]["position"]), cell(a[j]["position"])
            b_i, b_j = cell(b[i]["position"]), cell(b[j]["position"])
            s_i, s_j = cell(start["particles"][i]["position"]), cell(start["particles"][j]["position"])
            if a_i == b_j and a_j == s_j and b_i == s_i and a_i != s_i and b_j != s_j:
                swaps.append({"indices": [i, j], "target": list(a_i), "reference_winner": i, "candidate_winner": j})
            elif a_j == b_i and a_i == s_i and b_j == s_j and a_j != s_j and b_i != s_i:
                swaps.append({"indices": [i, j], "target": list(a_j), "reference_winner": j, "candidate_winner": i})
    return {"repeat": repeat, "changed_particles": changed, "swapped_winners": swaps,
            "unpaired_changed": sorted(set(changed) - {i for pair in swaps for i in pair["indices"]})}


parser = argparse.ArgumentParser()
parser.add_argument("reference", type=Path)
parser.add_argument("candidate", type=Path)
parser.add_argument("--repeats", type=int, default=3)
args = parser.parse_args()
print(json.dumps({"analysis": [analyze(args.reference, args.candidate, n) for n in range(1, args.repeats + 1)],
                  "qualification": "Observed positions imply exchanged destination winners; proposed targets and GPU claim ordering were not recorded."}, indent=2))
