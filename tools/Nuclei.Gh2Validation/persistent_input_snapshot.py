"""Read-only Rhino-host snapshots for the 01/15 Nuclei persistent-input audit.

Call capture_gh1(old) before conversion/solutions, capture_gh2(new) after
conversion and again after reopening. This module never solves or edits a doc.
Unknown values and unavailable APIs are recorded, not silently discarded.
"""
import math


def _full_type(value):
    try:
        return value.GetType().FullName
    except Exception:
        return type(value).__name__


def _value(value):
    if value is None:
        return {"kind": "null"}
    raw_type = _full_type(value)
    try:
        if raw_type.startswith("Grasshopper.Kernel.Types.GH_") and hasattr(value, "Value"):
            value = value.Value
            if value is None:
                return {"kind": "null"}
            raw_type = _full_type(value)
        if isinstance(value, bool) or raw_type == "System.Boolean":
            return {"kind": "boolean", "value": bool(value)}
        if isinstance(value, int) or raw_type in ("System.Byte", "System.SByte", "System.Int16", "System.UInt16", "System.Int32", "System.UInt32", "System.Int64", "System.UInt64"):
            return {"kind": "integer", "value": str(int(value))}
        if isinstance(value, float) or raw_type in ("System.Single", "System.Double", "System.Decimal"):
            number = float(value)
            # Rhino's IronPython math module does not necessarily expose
            # isfinite; NaN is the only float unequal to itself.
            if number != number or abs(number) == float("inf"):
                return {"kind": "unsupported", "type": raw_type, "reason": "nonfinite number"}
            return {"kind": "number", "value": repr(number)}
        if isinstance(value, str) or raw_type == "System.String":
            return {"kind": "text", "value": str(value)}
        if raw_type == "System.Drawing.Color":
            return {"kind": "colour_argb", "value": [int(value.A), int(value.R), int(value.G), int(value.B)]}
        if raw_type == "Grasshopper2.Types.Colour.Colour":
            # Only Rgb has a verified GDI-byte comparison. Keep native
            # float channels; the offline comparator validates their range and
            # FromGdi conversion, rather than rounding them back to bytes.
            space = str(value.Space)
            return {"kind": "colour_rgb_float" if space == "Rgb" else "unsupported", "type": raw_type, "space": space,
                    "alpha": repr(float(value.Alpha)),
                    "channels": [repr(float(value[i])) for i in range(int(value.ChannelCount))]}
        # Do not stringify geometry, arbitrary goo or GH2 colours as evidence.
        return {"kind": "unsupported", "type": raw_type}
    except Exception as exc:
        return {"kind": "unsupported", "type": raw_type, "reason": str(exc)}


def _indices(path):
    # GH1 GH_Path.Indices and GH2 Path.Length/indexer respectively.
    if hasattr(path, "Indices"):
        return [int(i) for i in path.Indices]
    if hasattr(path, "Length"):
        return [int(path[i]) for i in range(int(path.Length))]
    raise ValueError("unsupported path type " + _full_type(path))


def _tree(tree, host):
    if tree is None:
        return {"state": "missing", "branches": []}
    try:
        paths = list(tree.Paths)
        branches = list(tree.Branches if host == "gh1" else tree.Twigs)
        if len(paths) != len(branches):
            raise ValueError("path/branch counts differ")
        output = []
        for path, branch in zip(paths, branches):
            # Pears, unlike NonNullPears, preserves null slots and order.
            entries = list(branch) if host == "gh1" else list(branch.Pears)
            values = [_value(v if host == "gh1" or v is None else v.Item) for v in entries]
            output.append({"path": _indices(path), "items": values})
        return {"state": "captured", "branches": output}
    except Exception as exc:
        return {"state": "unsupported", "reason": str(exc), "branches": []}


def _attr(obj, name):
    try:
        value = getattr(obj, name)
        return None if value is None else str(value)
    except Exception:
        return None


def _modifiers(port):
    # Modifiers.ToString() in IronPython is an object identity, not state.
    names = ("IsEmpty", "Graft", "Flatten", "Reverse", "Simplify", "Trim", "Renumber",
             "Increment", "Randomise", "Sort", "RemoveEmptyTwigs", "RemoveNullItems",
             "RemoveInvalidItems", "RemoveMetaData")
    try:
        value = port.Modifiers
        if value is None: return {"state": "none"}
        fields = {}
        for name in names:
            item = getattr(value, name)
            fields[name] = int(item) if name == "Trim" else bool(item)
        return {"state": "captured", "fields": fields}
    except Exception as exc:
        return {"state": "unsupported", "reason": str(exc)}


def capture_gh1(document):
    result = {"host": "gh1", "objects": []}
    for obj in document.Objects:
        if not hasattr(obj, "Params") or not obj.GetType().FullName.startswith("Nuclei4."):
            continue
        record = {"id": str(obj.InstanceGuid), "type": obj.GetType().FullName,
                  "activity": _attr(obj, "Locked"), "inputs": []}
        for index, port in enumerate(obj.Params.Input):
            try:
                persistent = getattr(port, "PersistentData", None)
                record["inputs"].append({"id": str(port.InstanceGuid), "index": index,
                    "name": str(port.Name), "nickname": _attr(port, "NickName"),
                    "access": _attr(port, "Access"), "optional": _attr(port, "Optional"),
                    "sources": [str(s.InstanceGuid) for s in port.Sources], "tree": _tree(persistent, "gh1")})
            except Exception as exc:
                record["inputs"].append({"index": index, "error": str(exc)})
        result["objects"].append(record)
    return result


def capture_gh2(document):
    result = {"host": "gh2", "objects": []}
    for obj in document.Objects.PrimaryAndSecondary:
        if not hasattr(obj, "Parameters") or not obj.GetType().FullName.startswith("Nuclei4.GH2."):
            continue
        record = {"id": str(obj.InstanceId), "type": obj.GetType().FullName,
                  "activity": _attr(obj, "Activity"), "inputs": []}
        for index, port in enumerate(obj.Parameters.Inputs):
            try:
                record["inputs"].append({"id": str(port.InstanceId), "index": index,
                    "name": str(port.Nomen.Name), "nickname": _attr(port, "UserName"),
                    "access": _attr(port, "Access"), "modifiers": _modifiers(port),
                    "sources": [str(s) for s in port.Inputs], "tree": _tree(port.PersistentDataWeak, "gh2")})
            except Exception as exc:
                record["inputs"].append({"index": index, "error": str(exc)})
        result["objects"].append(record)
    return result
