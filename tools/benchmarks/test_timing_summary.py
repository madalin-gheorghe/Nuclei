"""Synthetic, Rhino-free verification of the portable timing summary."""
import json
from pathlib import Path
import subprocess
import sys
import tempfile

from timing_summary import summarize_ticks


def modern_ticks(count=120):
    ticks = []
    end = 0.0
    for index in range(count):
        start = end + 2.0
        end = start + (index + 1)
        ticks.append({
            "start": start, "end": end, "voxel": 2.5, "brain": 3.5,
            "gc": index * .1, "rd": 4.5, "draws": index, "heap": index + 10,
        })
    return ticks


def run():
    report = summarize_ticks(modern_ticks(), private=[None, None])
    assert report["measured"] == 100 and report["warmup"] == 20 and report["count"] == 120
    assert report["endToEnd"] == {"median": 72.5, "p90": 112.0, "p95": 117.0, "max": 122.0, "worst": 120}
    assert report["gap"]["median"] == 2.0 and report["duration"]["median"] == 70.5
    assert report["draws"] == 100 and report["heap"][0] == 30
    assert len(report["slow"]) == 22

    legacy = []
    end = 0.0
    for index in range(120):
        start = end + 1.0
        end = start + 2.0
        legacy.append({
            "start": [start], "end": [end], "voxelMs": 0.5, "brainMs": 0.75,
            "gcSolvePauseMs": 0.1, "totalGcPauseMs": index * .2,
            "totalPaintMs": index * .3, "viewportDraws": index * 2,
            "canvasPaints": index * 3,
        })
    old = summarize_ticks(legacy, legacy=True)
    assert old["endToEnd"]["median"] == 3.0 and old["GCinSolve"]["median"] == .1
    assert old["viewportDraws"] == 200 and old["canvasPaints"] == 300

    for bad in (modern_ticks(119), []):
        try:
            summarize_ticks(bad)
        except ValueError:
            pass
        else:
            raise AssertionError("short captures must fail")
    malformed = modern_ticks()
    malformed[20]["end"] = float("nan")
    try:
        summarize_ticks(malformed)
    except ValueError:
        pass
    else:
        raise AssertionError("non-finite clock values must fail")

    root = Path(__file__).resolve().parent
    cli = root / "timing_summary.py"
    with tempfile.TemporaryDirectory(dir=root.parents[1] / "development" / "timing-validation" / "scratch") as directory:
        folder = Path(directory)
        source, target = folder / "input.json", folder / "summary.json"
        source.write_text(json.dumps({"ticks": modern_ticks()}), encoding="utf-8")
        subprocess.run([sys.executable, "-B", str(cli), str(source), "--output", str(target)],
                       check=True, capture_output=True, timeout=30)
        assert json.loads(target.read_bytes()) == report
        try:
            subprocess.run([sys.executable, "-B", str(cli), str(source), "--output", str(target)],
                           check=True, capture_output=True, timeout=30)
        except subprocess.CalledProcessError:
            pass
        else:
            raise AssertionError("existing reports must not be overwritten")
    print("Portable timing summary passed modern, legacy, invalid-input, CLI, and overwrite checks.")


if __name__ == "__main__":
    (Path(__file__).resolve().parents[2] / "development" / "timing-validation" / "scratch").mkdir(parents=True, exist_ok=True)
    run()
