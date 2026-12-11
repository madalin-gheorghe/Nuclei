"""Compare captured 01/15 Nuclei persistent inputs with independent port maps.

Input JSON: {case, gh1, gh2_converted, gh2_reopened, topology_status}.
The host snapshots come from persistent_input_snapshot.py. topology_status
must be the result of the appropriate independent ordered topology comparator.
This does not certify third-party nodes, asset contents, or solver behavior.
"""
import json
import math
import struct
import sys
from collections import Counter
from pathlib import Path

from compare_function_voxels_topology import TYPES


def _float32(value):
    return struct.unpack("<f", struct.pack("<f", value))[0]


def _normalise_value(item):
    if not isinstance(item, dict):
        raise ValueError("unsupported persistent value")
    kind = item.get("kind")
    if kind == "colour_argb":
        argb = item.get("value")
        if not isinstance(argb, list) or len(argb) != 4 or any(type(v) is not int or v < 0 or v > 255 for v in argb):
            raise ValueError("invalid GH1 ARGB colour")
        # Grasshopper2 Colour.FromGdi: single precision of byte / 255,
        # including alpha. Compare the four exact resulting float values.
        a, r, g, b = argb
        return {"kind": "colour_rgb_float", "rgba": [_float32(v / 255.0) for v in (r, g, b, a)]}
    # Older captures recorded GH2 RGB colour as unsupported, but saved the
    # native float channels, alpha and space; they can be checked without a
    # new Rhino run. No other unsupported type or colour model is inferred.
    is_gh2_colour = item.get("type") == "Grasshopper2.Types.Colour.Colour"
    if kind == "colour_rgb_float" or (kind == "unsupported" and is_gh2_colour):
        if not is_gh2_colour or item.get("space") != "Rgb" or item.get("reason"):
            raise ValueError("unsupported GH2 colour model")
        channels = item.get("channels")
        if not isinstance(channels, list) or len(channels) != 3 or "alpha" not in item:
            raise ValueError("incomplete GH2 RGB colour")
        try:
            if any(type(x) is not str for x in channels + [item["alpha"]]):
                raise ValueError("channels were not captured as round-trip strings")
            rgba = [float(x) for x in channels] + [float(item["alpha"])]
            if any(not math.isfinite(x) or x < 0 or x > 1 or _float32(x) != x for x in rgba):
                raise ValueError("not a finite single-precision channel in [0,1]")
        except (ValueError, TypeError, OverflowError) as error:
            raise ValueError("invalid GH2 RGB colour: " + str(error))
        return {"kind": "colour_rgb_float", "rgba": rgba}
    if kind == "unsupported" or not kind:
        raise ValueError("unsupported persistent value")
    return item


def _normalise_tree(tree):
    if not isinstance(tree, dict) or tree.get("state") != "captured":
        raise ValueError("missing/unsupported persistent tree")
    branches = tree.get("branches")
    if not isinstance(branches, list): raise ValueError("missing persistent branches")
    output = []
    for branch in branches:
        if not isinstance(branch, dict) or not isinstance(branch.get("path"), list) or not isinstance(branch.get("items"), list):
            raise ValueError("invalid persistent branch")
        output.append({"path": branch["path"], "items": [_normalise_value(item) for item in branch["items"]]})
    return {"state": "captured", "branches": output}


def _object_by_id(snapshot):
    objects = snapshot.get("objects")
    if not isinstance(objects, list): raise ValueError("snapshot objects missing")
    ids = [o.get("id") for o in objects]
    if None in ids or len(ids) != len(set(ids)): raise ValueError("missing or duplicate snapshot object id")
    return {o["id"]: o for o in objects}


def compare(case, snapshots):
    result = {"status": "blocked", "scope": "mapped Nuclei persistent input trees for 01/15 only",
              "limits": "added GH2 defaults, access/modifier equivalence, other plug-ins, assets and runtime require separate checks",
              "mismatches": [], "unverified": [], "ports": []}
    try:
        if case["name"] not in ("01_Slime Intro", "15_Function Voxels"):
            raise ValueError("unsupported case")
        if snapshots.get("topology_status") != "pass":
            raise ValueError("independent ordered topology check must pass first")
        old = _object_by_id(snapshots["gh1"])
        converted = _object_by_id(snapshots["gh2_converted"])
        reopened = _object_by_id(snapshots["gh2_reopened"])
        if not old or not converted or not reopened: raise ValueError("empty snapshot")
        if set(converted) != set(reopened): raise ValueError("converted/reopened object identities differ")
        matched = set()
        for source in old.values():
            source_type = source.get("type")
            if source_type not in TYPES: raise ValueError("unmapped Nuclei type " + str(source_type))
            target_type, input_map, _ = TYPES[source_type]
            targets = [x for x in converted.values() if x.get("type") == target_type]
            source_peers = [x for x in old.values() if x.get("type") == source_type]
            if len(targets) != 1 or len(source_peers) != 1:
                raise ValueError("ambiguous Nuclei object mapping " + source_type)
            target = targets[0]
            if target["id"] in matched: raise ValueError("target object matched twice")
            matched.add(target["id"])
            again = reopened[target["id"]]
            if target.get("type") != again.get("type"): raise ValueError("reopened target type changed")
            if target.get("activity") != again.get("activity"):
                result["mismatches"].append({"object": source_type, "reason": "target activity changed after reopen"})
            a, b, c = source.get("inputs"), target.get("inputs"), again.get("inputs")
            if not isinstance(a, list) or not isinstance(b, list) or not isinstance(c, list): raise ValueError("missing inputs")
            if any("error" in x for x in a + b + c): raise ValueError("snapshot input error")
            if [x.get("id") for x in b] != [x.get("id") for x in c]:
                result["mismatches"].append({"object": source_type, "reason": "reopened dynamic input identity/order changed"})
            indices = list(range(len(a))) if input_map is None else input_map
            if len(indices) != len(a) or len(indices) != len(set(indices)) or any(i < 0 or i >= len(b) or i >= len(c) for i in indices):
                raise ValueError("unsupported port schema for " + source_type)
            for port, index in zip(a, indices):
                dest, reread = b[index], c[index]
                label = {"source_object": source_type, "source_index": port["index"], "source_name": port.get("name"),
                         "target_index": index, "target_name": dest.get("name"),
                         "connected": bool(port.get("sources")), "source_access": port.get("access"),
                         "target_access": dest.get("access"), "source_nickname": port.get("nickname"),
                         "target_nickname": dest.get("nickname"), "target_modifiers": dest.get("modifiers")}
                if bool(port.get("sources")) != bool(dest.get("sources")):
                    result["mismatches"].append(dict(label, reason="connected state differs"))
                # Legacy snapshots stored IronPython's object-repr pointer
                # for Modifiers; it cannot establish semantic equality.
                before_mod, after_mod = dest.get("modifiers"), reread.get("modifiers")
                modifier_captured = all(isinstance(x, dict) and x.get("state") in ("captured", "none")
                                        for x in (before_mod, after_mod))
                if not modifier_captured:
                    result["unverified"].append(dict(label, reason="modifier semantics unavailable; recapture required"))
                before_fields = {k: v for k, v in dest.items() if k != "modifiers"}
                after_fields = {k: v for k, v in reread.items() if k != "modifiers"}
                if before_fields != after_fields or (modifier_captured and before_mod != after_mod):
                    result["mismatches"].append(dict(label, reason="target input metadata/tree changed after reopen"))
                left, right = port.get("tree"), dest.get("tree")
                try:
                    normal_left, normal_right = _normalise_tree(left), _normalise_tree(right)
                except ValueError as error:
                    result["unverified"].append(dict(label, reason="missing/unsupported persistent tree or value: " + str(error)))
                else:
                    if not normal_left["branches"] and normal_right["branches"]:
                        result["unverified"].append(dict(label, reason="GH1 has no saved branches; GH2 default requires independent expectation"))
                    elif normal_left != normal_right:
                        result["mismatches"].append(dict(label, reason="persistent paths, null slots, typed values or item order differ", gh1=left, gh2=right))
                result["ports"].append(label)
            extras = [x for i, x in enumerate(b) if i not in indices]
            for extra in extras:
                result["unverified"].append({"object": source_type, "target_index": extra.get("index"),
                    "target_name": extra.get("name"), "tree": extra.get("tree"),
                    "reason": "GH2-only input/default has no independent GH1 equivalent"})
        if matched != set(converted):
            raise ValueError("unmapped converted Nuclei objects: " + str(sorted(set(converted)-matched)))
        result["status"] = "mismatch" if result["mismatches"] else "partial" if result["unverified"] else "pass_sample"
    except Exception as exc:
        result["reason"] = str(exc)
    return result


if __name__ == "__main__":
    try:
        data = json.loads(Path(sys.argv[1]).read_text(encoding="utf-8-sig"))
        print(json.dumps(compare(data["case"], data), sort_keys=True))
    except Exception as exc:
        print(json.dumps({"status": "blocked", "reason": str(exc)}))
