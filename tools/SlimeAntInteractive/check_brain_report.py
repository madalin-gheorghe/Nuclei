"""Independently verify GH1 Brain launch results before private staging is removed."""
import argparse
import hashlib
import json
from pathlib import Path

CASES = {"01_Slime_Ants_Feedback.gh": 40, "03_Slime_RD_Feedback.gh": 100,
         "04_Slime_Ants_RD.gh": 100}


def verify(data, expected):
    if data.get("status") != "ready" or data.get("error") or data.get("registeredN5") != 19:
        raise ValueError("Incomplete GH1 component registration or host error")
    seen = set()
    for item in data["definitions"]:
        name = Path(item["path"]).name
        if name in seen or name not in CASES or item.get("tick") != CASES[name]:
            raise ValueError("Unexpected graph or step count " + name)
        if item.get("error") or item.get("unknown") != [] or item.get("paused") is not True:
            raise ValueError("Graph failed or was running on open " + name)
        if item.get("objects", 0) <= 0 or Path(item["assembly"]).resolve() != expected.resolve():
            raise ValueError("Empty graph or incorrect assembly " + name)
        seen.add(name)
    if seen != set(CASES):
        raise ValueError("Missing definition")


def checks():
    assembly = Path("test/Nuclei5.gha")
    rows = [dict(path=n, tick=t, unknown=[], paused=True, objects=10, assembly=str(assembly))
            for n, t in CASES.items()]
    data = dict(status="ready", registeredN5=19, definitions=rows)
    verify(data, assembly)
    failures = [dict(data, registeredN5=18), dict(data, status="blocked"),
                dict(data, definitions=rows[1:]), dict(data, definitions=rows + rows[:1])]
    for k, v in [("tick", 39), ("unknown", ["missing"]), ("objects", 0), ("paused", False),
                 ("assembly", "other/Nuclei5.gha"), ("error", "replay failure")]:
        failures.append(dict(data, definitions=[dict(rows[0], **{k: v})] + rows[1:]))
    for case in failures:
        try:
            verify(case, assembly)
        except ValueError:
            continue
        raise AssertionError("Invalid host result accepted")
    print("Brain report checker passed one positive and ten negative controls")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--self-test", action="store_true")
    parser.add_argument("--report", type=Path)
    parser.add_argument("--assembly", type=Path)
    parser.add_argument("--sha256")
    args = parser.parse_args()
    if args.self_test:
        checks()
    else:
        if not (args.report and args.assembly and args.sha256):
            parser.error("Provide report, staged assembly and independent build SHA-256")
        if hashlib.sha256(args.assembly.read_bytes()).hexdigest() != args.sha256.lower():
            raise SystemExit("Staged assembly differs from build")
        verify(json.loads(args.report.read_text(encoding="utf-8-sig")), args.assembly)
        print("Verified 19 component registrations and 240 paired steps across three graphs")
