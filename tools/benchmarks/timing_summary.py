"""Portable timing summaries for captured tick JSON produced by GH1 review runs."""
import argparse
import json
import math
from pathlib import Path


def finite_number(value, name):
    if type(value) not in (int, float) or not math.isfinite(value):
        raise ValueError(f"{name} must be a finite number")
    return float(value)


def summarize_ticks(ticks, *, warmup=20, measured=100, legacy=False, private=None):
    """Summarize measured intervals while retaining the historical clock definitions."""
    if type(warmup) is not int or type(measured) is not int or warmup < 0 or measured < 1:
        raise ValueError("warmup must be nonnegative and measured must be positive integers")
    if len(ticks) < warmup + measured:
        raise ValueError(f"Need at least {warmup + measured} ticks, received {len(ticks)}")

    columns = {key: [] for key in ("endToEnd", "duration", "gap", "voxel", "brain")}
    if legacy:
        columns.update(GCinSolve=[], totalGC=[], canvasTime=[])
    else:
        columns["totalGC"] = []
        if "rd" in ticks[warmup]:
            columns["rd"] = []

    def field(row, key):
        value = row[key]
        if legacy and key in ("end", "start"):
            if not isinstance(value, list) or len(value) != 1:
                raise ValueError(f"legacy {key} must contain one timestamp")
            value = value[0]
        return finite_number(value, key)

    for index in range(warmup, warmup + measured):
        current, previous = ticks[index], ticks[index - 1] if index else ticks[index]
        end = field(current, "end")
        start = field(current, "start")
        previous_end = field(previous, "end")
        duration, gap = end - start, start - previous_end
        interval = end - previous_end
        if not math.isclose(duration + gap, interval, abs_tol=1e-5):
            raise ValueError(f"duration + gap does not equal end-to-end interval at tick {index}")
        columns["endToEnd"].append(interval)
        columns["duration"].append(duration)
        columns["gap"].append(gap)
        for key in ("voxel", "brain"):
            columns[key].append(field(current, key + "Ms" if legacy else key))
        if legacy:
            columns["GCinSolve"].append(field(current, "gcSolvePauseMs"))
            columns["totalGC"].append(field(current, "totalGcPauseMs") - field(previous, "totalGcPauseMs"))
            columns["canvasTime"].append(field(current, "totalPaintMs") - field(previous, "totalPaintMs"))
        else:
            columns["totalGC"].append(field(current, "gc") - field(previous, "gc"))
            if "rd" in columns:
                columns["rd"].append(field(current, "rd"))

    def summarize(values):
        ordered = sorted(values)
        return {
            "median": (ordered[(measured - 1) // 2] + ordered[measured // 2]) / 2,
            "p90": ordered[math.ceil(measured * .90) - 1],
            "p95": ordered[math.ceil(measured * .95) - 1],
            "max": ordered[-1],
            "worst": values.index(max(values)) + warmup + 1,
        }

    output = {key: summarize(values) for key, values in columns.items()}
    output["slow"] = [
        {"tick": warmup + index + 1, **{key: values[index] for key, values in columns.items()}}
        for index, value in enumerate(columns["endToEnd"])
        if value > 100 or columns["gap"][index] > 100
    ]
    output.update(measured=measured, warmup=warmup, count=len(ticks))
    if legacy:
        for key in ("viewportDraws", "canvasPaints"):
            output[key] = field(ticks[warmup + measured - 1], key) - field(ticks[warmup - 1], key)
    else:
        if "draws" in ticks[warmup + measured - 1]:
            output["draws"] = field(ticks[warmup + measured - 1], "draws") - field(ticks[warmup - 1], "draws")
        if all("heap" in tick for tick in ticks[warmup:warmup + measured]):
            output["heap"] = [field(tick, "heap") for tick in ticks[warmup:warmup + measured]]
        if private is not None:
            output["private"] = private
    return output


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("report", type=Path, help="JSON report containing a ticks array")
    parser.add_argument("--warmup", type=int, default=20)
    parser.add_argument("--measured", type=int, default=100)
    parser.add_argument("--legacy", action="store_true", help="Use the older one-element timestamp and millisecond fields")
    parser.add_argument("--output", type=Path, help="Write a new JSON result file")
    args = parser.parse_args()
    data = json.loads(args.report.read_text(encoding="utf-8-sig"))
    private = ([data.get("initialPrivateBytes"), data.get("finalPrivateBytes")]
               if not args.legacy else None)
    result = summarize_ticks(data["ticks"], warmup=args.warmup, measured=args.measured,
                             legacy=args.legacy, private=private)
    encoded = json.dumps(result, indent=2, allow_nan=False) + "\n"
    if args.output:
        with args.output.open("x", encoding="utf-8") as stream:
            stream.write(encoded)
    else:
        print(encoded, end="")


if __name__ == "__main__":
    main()
