"""Check the published timing summary without the original captures."""
import csv
import math
from pathlib import Path


def validate(path):
    runs = set()
    observations = 0
    count = 0
    with path.open(encoding="utf-8-sig", newline="") as stream:
        rows = csv.DictReader(stream)
        if rows.fieldnames != "Run Phase Workload Mode Pass Metric Count Median P95".split():
            raise ValueError("Unexpected columns")
        for count, row in enumerate(rows, 1):
            median, p95 = float(row["Median"]), float(row["P95"])
            n = int(row["Count"])
            if not (row["Run"] and row["Metric"] and n > 0 and
                    math.isfinite(median) and math.isfinite(p95) and median <= p95):
                raise ValueError(f"Invalid record {count}")
            runs.add(row["Run"])
            observations += n
    totals = (count, observations, len(runs))
    if totals != (27315, 678485, 96):
        raise ValueError(f"Unexpected totals {totals}")
    return totals


if __name__ == "__main__":
    table = Path(__file__).resolve().parents[2] / "docs/performance/v5/timing-results.csv"
    print("Validated summaries, observations and run labels", validate(table))
