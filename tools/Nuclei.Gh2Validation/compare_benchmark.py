"""Summarize serial solver-only host and synchronized GPU timing samples."""
import json
import math
import statistics
import sys
from pathlib import Path

root = Path(sys.argv[1])
result = {"status": "blocked", "scope": "solver only; no preview or extraction; 20 warmed steps per run"}
try:
    hosts = [json.loads((root / (host + "-benchmark.json")).read_text()) for host in ("gh1", "gh2")]
    if any(h["status"] != "captured" or len(h["runs"]) != 3 for h in hosts):
        raise ValueError("a host did not capture three complete timing runs")
    comparisons = []
    for i, (a, b) in enumerate(zip(hosts[0]["runs"], hosts[1]["runs"]), 1):
        entry = {"run": i}
        for kind in ("cpu_ms", "gpu_ms"):
            x, y = a[kind], b[kind]
            if len(x) != 20 or len(y) != 20 or any(not math.isfinite(v) or v <= 0 for v in x + y):
                raise ValueError("invalid timing samples")
            entry[kind] = {"gh1_median": statistics.median(x), "gh2_median": statistics.median(y),
                           "gh1_p95": sorted(x)[18], "gh2_p95": sorted(y)[18],
                           "ratio": statistics.median(y) / statistics.median(x)}
        comparisons.append(entry)
    result["runs"] = comparisons
    result["status"] = "pass" if all(x[k]["ratio"] <= 1.05 for x in comparisons for k in ("cpu_ms", "gpu_ms")) else "mismatch"
except Exception as exc:
    result["reason"] = str(exc)
print(json.dumps(result, sort_keys=True))
