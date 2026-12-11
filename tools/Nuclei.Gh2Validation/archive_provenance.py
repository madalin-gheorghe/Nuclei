"""Freeze or check explicit archive-stage inputs; this is not a resume engine.

All inputs and current environment metadata must be supplied by an audited caller.
A matching result means only that declared inputs match; it cannot establish that
the inventory is complete or that a prior stage produced valid evidence.

Spec schema: {"schema": 1, "stage": "...", "fixture": {...},
 "environment": {"os_build": "...", "rhino_build": "...", "gh1_build": "...",
                 "gh2_build": "...", "gpu": "...", "driver": "..."},
 "inventory_declarations": {"assets_audited": true, "plugins_audited": true},
 "inputs": {"source": [absolute paths], "assets": [absolute paths],
            "scripts": [absolute paths], "binaries": [absolute paths],
            "plugins": [absolute paths]}}. Empty asset/plugin lists mean that
the caller audited and found none; missing files always block.
"""
import argparse
import hashlib
import json
import os
import tempfile
from pathlib import Path


GROUPS = ("source", "assets", "scripts", "binaries", "plugins")
ENVIRONMENT_FIELDS = ("os_build", "rhino_build", "gh1_build", "gh2_build", "gpu", "driver")


def sha256(path):
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def load_spec(path):
    spec = json.loads(path.read_text(encoding="utf-8-sig"))
    if spec.get("schema") != 1 or not isinstance(spec.get("stage"), str) or not spec["stage"]:
        raise ValueError("schema 1 and a nonempty stage name are required")
    if not isinstance(spec.get("fixture"), dict) or not spec["fixture"]:
        raise ValueError("explicit fixture settings are required")
    environment = spec.get("environment")
    if not isinstance(environment, dict) or any(not isinstance(environment.get(k), str) or not environment[k].strip() for k in ENVIRONMENT_FIELDS):
        raise ValueError("explicit OS, host build, GPU and driver metadata are required")
    declarations = spec.get("inventory_declarations")
    if not isinstance(declarations, dict) or declarations.get("assets_audited") is not True or declarations.get("plugins_audited") is not True:
        raise ValueError("explicit asset and plug-in inventory audit declarations are required")
    inputs = spec.get("inputs")
    if not isinstance(inputs, dict) or set(inputs) != set(GROUPS):
        raise ValueError("source, assets, scripts, binaries and plugins inventories are required")
    for group in GROUPS:
        if not isinstance(inputs[group], list) or any(not isinstance(p, str) or not p for p in inputs[group]):
            raise ValueError("each input group must be a list of paths")
    if any(not inputs[group] for group in ("source", "scripts", "binaries")):
        raise ValueError("source, scripts and binaries cannot be empty")
    return spec


def snapshot(spec):
    records = []
    for group in GROUPS:
        seen = set()
        for item in spec["inputs"][group]:
            path = Path(item)
            if not path.is_absolute(): raise ValueError("input paths must be absolute: " + item)
            path = path.resolve(strict=True)
            if not path.is_file(): raise ValueError("input is not a regular file: " + str(path))
            key = os.path.normcase(str(path))
            if key in seen: raise ValueError("duplicate path in " + group)
            seen.add(key)
            before = path.stat()
            digest = sha256(path)
            after = path.stat()
            if (before.st_size, before.st_mtime_ns) != (after.st_size, after.st_mtime_ns):
                raise ValueError("input changed while hashing: " + str(path))
            records.append({"group": group, "path": str(path), "size": after.st_size, "sha256": digest})
    records.sort(key=lambda r: (r["group"], os.path.normcase(r["path"])))
    return {"schema": 1, "stage": spec["stage"], "fixture": spec["fixture"],
            "environment": spec["environment"], "inventory_declarations": spec["inventory_declarations"],
            "inputs": records,
            "limitations": ["Environment metadata and audit completeness are caller-supplied, not independently verified.",
                            "Inputs must enumerate external assets, loaded plug-ins and all relevant binaries and scripts.",
                            "A match is not proof of stage success, loaded identities, or safe automatic reuse."]}


def write_new_atomic(path, data):
    if path.exists(): raise ValueError("refusing to overwrite an existing manifest")
    path.parent.mkdir(parents=True, exist_ok=True)
    fd, temp = tempfile.mkstemp(prefix=path.name + ".", suffix=".tmp", dir=path.parent)
    try:
        with os.fdopen(fd, "w", encoding="utf-8") as stream:
            json.dump(data, stream, indent=2, sort_keys=True, allow_nan=False)
            stream.flush(); os.fsync(stream.fileno())
        # Windows rename fails if the destination already exists. Never replace
        # an earlier frozen manifest, even if a concurrent writer won the race.
        if os.name != "nt":
            os.link(temp, path); os.unlink(temp)
        else:
            os.rename(temp, path)
    finally:
        if os.path.exists(temp): os.unlink(temp)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=("freeze", "verify"))
    parser.add_argument("--spec", type=Path, required=True)
    parser.add_argument("--manifest", type=Path, required=True)
    args = parser.parse_args()
    try:
        spec = load_spec(args.spec)
        current = snapshot(spec)
        if args.action == "freeze":
            write_new_atomic(args.manifest, current)
            result = {"status": "frozen_inputs_only", "manifest": str(args.manifest), "stage": current["stage"]}
        else:
            frozen = json.loads(args.manifest.read_text(encoding="utf-8-sig"))
            different = [key for key in ("schema", "stage", "fixture", "environment", "inventory_declarations", "inputs")
                         if frozen.get(key) != current.get(key)]
            result = {"status": "matching_declared_inputs_only" if not different else "mismatch",
                      "different_sections": different, "manifest": str(args.manifest), "stage": current["stage"]}
    except Exception as exc:
        result = {"status": "blocked", "reason": str(exc)}
    result["qualification"] = "No resume, cache reuse, stage validity or automatic gate acceptance is authorized by this result."
    print(json.dumps(result, sort_keys=True, allow_nan=False))
    return 0 if result["status"] in ("frozen_inputs_only", "matching_declared_inputs_only") else 2


if __name__ == "__main__":
    raise SystemExit(main())
