"""Serialize the primitive fields of a reset input snapshot for comparison."""
import json
import System
from System.Reflection import BindingFlags


def write(snapshot, path, provenance):
    flags = BindingFlags.Instance | BindingFlags.Public
    packed = {}
    for field in snapshot.GetType().GetFields(flags):
        value = field.GetValue(snapshot)
        if value is None:
            if field.FieldType.IsArray and field.FieldType.GetElementType().IsPrimitive:
                packed[field.Name] = None
            continue
        typ = field.FieldType
        if typ.IsPrimitive:
            code = System.Type.GetTypeCode(typ)
            packed[field.Name] = bool(value) if code == System.TypeCode.Boolean else float(value) if code in (System.TypeCode.Single, System.TypeCode.Double) else int(value)
        elif typ.IsArray and typ.GetArrayRank() == 1 and typ.GetElementType().IsPrimitive:
            code = System.Type.GetTypeCode(typ.GetElementType())
            convert = bool if code == System.TypeCode.Boolean else float if code in (System.TypeCode.Single, System.TypeCode.Double) else int
            packed[field.Name] = [convert(item) for item in value]
    with open(path, "w") as stream:
        json.dump({"provenance": provenance, "fields": packed}, stream, sort_keys=True, allow_nan=False)
