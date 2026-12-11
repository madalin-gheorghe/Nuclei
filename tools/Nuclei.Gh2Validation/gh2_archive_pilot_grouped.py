"""Convert isolated GH1 archive copies in Rhino and report initial structure."""
import clr
import json
import os
import traceback
import System
from System.Reflection import BindingFlags

root = System.Environment.GetEnvironmentVariable("NUCLEI_ARCHIVE_RUN_ROOT")
result = {"status": "blocked", "scope": "pilot conversion preflight", "cases": []}
def progress(name, stage):
    System.IO.File.WriteAllText(os.path.join(root, "progress.txt"), name + " | " + stage)
try:
    import Grasshopper
    clr.AddReference("Grasshopper2")
    from Grasshopper2.Doc import Document, DocumentIO, FileContents, BackupMethod, ObjectActivity
    from Grasshopper2.Interop import IGH_Document
    from Grasshopper2.Doc.Migration import MigrationLevel
    from Grasshopper2.Parameters import IParameter
    from Grasshopper2.Parameters import Connections
    from Grasshopper2.Doc import SolutionMode
    from Grasshopper2.Doc import CallStack
    from System.Threading import CancellationTokenSource
    from Grasshopper.Kernel import GH_DocumentIO, GH_Document
    flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic
    convert = clr.GetClrType(DocumentIO).GetMethod("Convert1", flags)
    def gh2_edges(document):
        edges = []
        parameter_type = clr.GetClrType(IParameter)
        for item in document.Objects.PrimaryAndSecondary:
            if not parameter_type.IsInstanceOfType(item): continue
            for source in item.Inputs:
                edges.append((str(source), str(item.InstanceId)))
        return sorted(edges)
    def gh2_ordered_inputs(document):
        parameter_type = clr.GetClrType(IParameter)
        return {str(item.InstanceId): [str(source) for source in item.Inputs]
                for item in document.Objects.PrimaryAndSecondary
                if parameter_type.IsInstanceOfType(item) and len(list(item.Inputs)) > 0}
    def image_mapper_state(items, type_name):
        flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic
        result = []
        for item in items:
            if item.GetType().FullName != type_name: continue
            byte_field = item.GetType().GetField("embeddedImage", flags)
            name_field = item.GetType().GetField("imageName", flags)
            data = byte_field.GetValue(item) if byte_field is not None else None
            digest = None
            if data is not None:
                sha = System.Security.Cryptography.SHA256.Create()
                try: digest = "".join(format(int(x), "02X") for x in sha.ComputeHash(data))
                finally: sha.Dispose()
            result.append({"pivot": [float(item.Attributes.Pivot.X), float(item.Attributes.Pivot.Y)],
                           "bytes": None if data is None else len(data), "sha256": digest,
                           "name": str(name_field.GetValue(item)) if name_field is not None else None})
        return result
    def gh1_ports(obj):
        if not hasattr(obj, "Params"): return None
        return {side: [{"id": str(p.InstanceGuid), "name": str(p.Name)} for p in getattr(obj.Params, side)]
                for side in ("Input", "Output")}
    def gh2_ports(obj):
        if not hasattr(obj, "Parameters"): return None
        return {side: [{"id": str(p.InstanceId), "name": str(p.Nomen.Name)} for p in getattr(obj.Parameters, side)]
                for side in ("Inputs", "Outputs")}
    def input_field_fingerprints(snapshot, host, case_name):
        names = ("ActiveVoxelFlags", "VoxelVectorData", "VoxelVectorFrequencies", "VoxelBehaviorData", "VoxelDensityLimits")
        fields = {}
        for name in names:
            member = snapshot.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public)
            value = member.GetValue(snapshot) if member is not None else None
            if value is None:
                fields[name] = None
                continue
            buffer = System.Array.CreateInstance(System.Byte, System.Buffer.ByteLength(value))
            System.Buffer.BlockCopy(value, 0, buffer, 0, len(buffer))
            path = os.path.join(root, "{}-{}-{}.bin".format(case_name, host, name))
            System.IO.File.WriteAllBytes(path, buffer)
            algorithm = System.Security.Cryptography.SHA256.Create()
            try: digest = "".join(format(int(byte), "02X") for byte in algorithm.ComputeHash(buffer))
            finally: algorithm.Dispose()
            fields[name] = {"length": len(value), "sha256": digest, "element_type": value.GetType().GetElementType().Name, "path": path}
        return fields
    def describe_geometry(value):
        result = {"type": value.GetType().FullName}
        geometry = value
        if not hasattr(geometry, "GetBoundingBox") and hasattr(value, "Value"): geometry = value.Value
        if geometry is not None and geometry.GetType().FullName == "Rhino.Geometry.Circle":
            center = geometry.Center
            result["center"] = [center.X, center.Y, center.Z]
            result["radius"] = geometry.Radius
            normal = geometry.Normal
            result["normal"] = [normal.X, normal.Y, normal.Z]
        if geometry is not None and hasattr(geometry, "GetBoundingBox"):
            box = geometry.GetBoundingBox(True)
            result["bounds"] = [box.Min.X, box.Min.Y, box.Min.Z, box.Max.X, box.Max.Y, box.Max.Z]
            if hasattr(geometry, "PointAtStart"):
                point = geometry.PointAtStart
                result["start"] = [point.X, point.Y, point.Z]
                result["length"] = geometry.GetLength()
        return result
    def scalar_capture(voxels, field_index, host, case_name):
        if voxels is None: raise Exception("authored voxel field missing")
        count = int(voxels.Count)
        if count <= 0 or count > 1000000: raise Exception("scalar capture exceeds bounded fixture")
        getter = voxels.GetType().GetMethod("GetScalarValue", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
        data_member = voxels.GetType().GetProperty("Data", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
        data = data_member.GetValue(voxels)
        active = data.GetType().GetMethod("IsActive", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
        values = System.Array[System.Double]([float(getter.Invoke(voxels, System.Array[object]([System.Int32(field_index), System.Int32(i)]))) for i in range(count)])
        flags = System.Array[System.Byte]([1 if active.Invoke(data, System.Array[object]([System.Int32(i)])) else 0 for i in range(count)])
        raw = System.Array.CreateInstance(System.Byte, count * 8)
        System.Buffer.BlockCopy(values, 0, raw, 0, len(raw))
        prefix = os.path.join(root, "{}-{}-scalar".format(case_name, host))
        System.IO.File.WriteAllBytes(prefix + ".bin", raw); System.IO.File.WriteAllBytes(prefix + "-active.bin", flags)
        return {"field_index": int(field_index), "count": count, "active_count": sum(flags), "values_path": prefix + ".bin", "active_path": prefix + "-active.bin"}
    def double_capture(values, host, case_name):
        values = System.Array[System.Double]([float(value) for value in values])
        raw = System.Array.CreateInstance(System.Byte, len(values) * 8)
        System.Buffer.BlockCopy(values, 0, raw, 0, len(raw))
        path = os.path.join(root, "{}-{}-multiplier.bin".format(case_name, host))
        System.IO.File.WriteAllBytes(path, raw)
        return {"count": len(values), "path": path}
    def mesh_capture(mesh, host, case_name, index):
        if not hasattr(mesh, "Vertices") and hasattr(mesh, "Value"): mesh = mesh.Value
        if mesh is None or not hasattr(mesh, "Vertices"): raise Exception("mesh input unavailable")
        vertices = System.Array[System.Double]([float(value) for point in mesh.Vertices for value in (point.X, point.Y, point.Z)])
        faces = System.Array[System.Int32]([int(value) for face in mesh.Faces for value in (face.A, face.B, face.C, face.D)])
        prefix = os.path.join(root, "{}-{}-mesh{}".format(case_name, host, index))
        for array, suffix in ((vertices, "-vertices.bin"), (faces, "-faces.bin")):
            raw = System.Array.CreateInstance(System.Byte, System.Buffer.ByteLength(array)); System.Buffer.BlockCopy(array, 0, raw, 0, len(raw))
            System.IO.File.WriteAllBytes(prefix + suffix, raw)
        box = mesh.GetBoundingBox(True)
        return {"vertices": len(mesh.Vertices), "faces": len(mesh.Faces), "bounds": [box.Min.X, box.Min.Y, box.Min.Z, box.Max.X, box.Max.Y, box.Max.Z],
                "vertices_path": prefix + "-vertices.bin", "faces_path": prefix + "-faces.bin"}
    for name in System.Environment.GetEnvironmentVariable("NUCLEI_ARCHIVE_ONLY").split(","):
        case_watch = System.Diagnostics.Stopwatch.StartNew()
        baseline_gh2 = list(Document.AllDocuments)
        baseline_gh1_count = int(Grasshopper.Instances.DocumentServer.DocumentCount)
        case = {"name": name, "status": "blocked"}
        result["cases"].append(case)
        old = None
        new = None
        loader = None
        persistent_probe = None
        try:
            path = os.path.join(root, name + ".gh")
            progress(name, "opening GH1 copy")
            if System.Environment.GetEnvironmentVariable("NUCLEI_ARCHIVE_DIRECT_READ") == "1":
                clr.AddReference("GH_IO")
                from GH_IO.Serialization import GH_Archive
                archive = GH_Archive()
                if not archive.ReadFromFile(path): raise Exception("GH1 archive bytes did not read")
                progress(name, "extracting GH1 document")
                old = GH_Document()
                if not archive.ExtractObject(old, "Definition"): raise Exception("GH1 document extraction failed")
            else:
                io = GH_DocumentIO()
                if not io.Open(path): raise Exception("GH1 archive did not open")
                old = io.Document
            progress(name, "inventorying GH1 objects and wires")
            old.Enabled = False
            legacy = list(old.Objects)
            if name:
                try:
                    helper_path = os.path.join(System.Environment.GetEnvironmentVariable("NUCLEI_VALIDATION_TOOLS"), "persistent_input_snapshot.py")
                    persistent_probe = {"__name__": "persistent_input_probe"}
                    exec(compile(System.IO.File.ReadAllText(helper_path), helper_path, "exec"), persistent_probe)
                    case["gh1_persistent_snapshot"] = persistent_probe["capture_gh1"](old)
                except: case["persistent_snapshot_error"] = traceback.format_exc()
            if name == "10_Attractor Curves 1":
                try:
                    case["gh1_value_object_identity"] = [{"id": str(o.InstanceGuid), "name": str(o.Name), "nickname": str(o.NickName), "description": str(o.Description),
                        "inputs": [{"name": str(p.Name), "nickname": str(p.NickName), "persistent": [str(x) for x in p.PersistentData.AllData(True)] if hasattr(p, "PersistentData") else []} for p in o.Params.Input]}
                        for o in legacy if o.GetType().FullName == "Nuclei4.Voxel_Values"]
                except: case["gh1_value_identity_error"] = traceback.format_exc()
            if name == "07_Gradient Map":
                try:
                    sampler = next(o for o in legacy if o.GetType().FullName == "Grasshopper.Kernel.Special.GH_ImageSampler")
                    bitmap = sampler.Image
                    case["gh1_embedded_image"] = {"embedded": bool(sampler.ImageSaveInFile), "width": bitmap.Width if bitmap is not None else None, "height": bitmap.Height if bitmap is not None else None}
                    if bitmap is not None:
                        image_path = os.path.join(root, "gradient-gh1-embedded.png")
                        bitmap.Save(image_path, System.Drawing.Imaging.ImageFormat.Png)
                        case["gh1_embedded_image"]["path"] = image_path
                except: case["gh1_image_inspection_error"] = traceback.format_exc()
            old_nuclei = [o for o in legacy if o.GetType().Assembly.GetName().Name == "Nuclei4"]
            if name in ("08_City Map", "09_City Map + Multiple Populations"):
                case["gh1_embedded_map_images"] = image_mapper_state(legacy, "Nuclei4.Voxel_ImageMapper")
            case["gh1_objects"] = len(legacy)
            case["gh1_sliders"] = [{"name": str(o.NickName), "value": float(o.CurrentValue),
                                     "pivot": [float(o.Attributes.Pivot.X), float(o.Attributes.Pivot.Y)]}
                                    for o in legacy if o.GetType().Name == "GH_NumberSlider"]
            case["gh1_inventory"] = [{"type": o.GetType().FullName, "id": str(o.InstanceGuid),
                                      "assembly": o.GetType().Assembly.GetName().Name,
                                      "pivot": [float(o.Attributes.Pivot.X), float(o.Attributes.Pivot.Y)] if o.Attributes is not None else None,
                                      "ports": gh1_ports(o)} for o in legacy]
            legacy_edges = []
            legacy_ordered_inputs = {}
            for obj in legacy:
                params = list(obj.Params.Input) if hasattr(obj, "Params") else ([obj] if hasattr(obj, "Sources") else [])
                for target in params:
                    sources = list(target.Sources)
                    if sources: legacy_ordered_inputs[str(target.InstanceGuid)] = [str(source.InstanceGuid) for source in sources]
                    for source in sources:
                        legacy_edges.append((str(source.InstanceGuid), str(target.InstanceGuid)))
            case["gh1_edges"] = sorted(legacy_edges)
            case["gh1_ordered_inputs"] = legacy_ordered_inputs
            case["gh1_nuclei"] = [{"type": o.GetType().FullName, "id": str(o.InstanceGuid)} for o in old_nuclei]
            if old_nuclei:
                case["gh1_position_api"] = [str(m) for m in old_nuclei[0].GetType().GetMembers(BindingFlags.Instance | BindingFlags.Public)
                                             if any(k in m.Name.lower() for k in ("attribute", "location", "position", "pivot"))]
                case["gh1_attribute_api"] = [str(m) for m in old_nuclei[0].Attributes.GetType().GetMembers(BindingFlags.Instance | BindingFlags.Public)
                                              if any(k in m.Name.lower() for k in ("location", "position", "pivot", "bounds"))]
            case["gh1_modules"] = sorted(set(str(o.GetType().Assembly.Location) for o in old_nuclei))
            if name == "10_Attractor Curves 1" and System.Environment.GetEnvironmentVariable("NUCLEI_ARCHIVE_MARK_IDENTITY") == "1":
                values = [o for o in legacy if o.GetType().FullName == "Nuclei4.Voxel_Values"]
                case["identity_markers"] = []
                for i, obj in enumerate(values):
                    marker = "NUCLEI_IDENTITY_MARKER_{}".format(i)
                    from Grasshopper.Kernel.Types import GH_Integer
                    obj.NickName = marker
                    source = obj.Params.Input[1]
                    source.PersistentData.Clear(); source.PersistentData.Append(GH_Integer(42 + i))
                    case["identity_markers"].append({"gh1_id": str(obj.InstanceGuid), "marker": marker, "type_value": 42 + i})
            progress(name, "converting to GH2")
            new = convert.Invoke(None, System.Array[object]([IGH_Document(old), MigrationLevel.Total]))
            if new is None: raise Exception("Convert1 returned no document")
            objs = list(new.Objects.PrimaryAndSecondary)
            if persistent_probe is not None:
                try: case["gh2_converted_persistent_snapshot"] = persistent_probe["capture_gh2"](new)
                except: case["persistent_converted_error"] = traceback.format_exc()
            if name in ("08_City Map", "09_City Map + Multiple Populations"):
                case["gh2_converted_map_images"] = image_mapper_state(objs, "Nuclei4.GH2.Gh2VoxelImageMapper")
                try:
                    diagnostic_path = os.path.join(os.path.dirname(root), "map-edge-diagnostic.py")
                    namespace = {"__name__": "map_edge_probe"}
                    exec(compile(System.IO.File.ReadAllText(diagnostic_path), diagnostic_path, "exec"), namespace)
                    mapper = next(o for o in objs if o.GetType().FullName == "Nuclei4.GH2.Gh2VoxelImageMapper")
                    case["map_edge_diagnostic"] = namespace["inspect"](mapper)
                except: case["map_edge_diagnostic_error"] = traceback.format_exc()
            case["gh2_objects"] = len(objs)
            case["gh2_types"] = [o.GetType().FullName for o in objs]
            if name == "10_Attractor Curves 1":
                try:
                    case["gh2_value_object_identity"] = [{"id": str(o.InstanceId), "nomen": str(o.Nomen), "label": str(o.Label),
                        "inputs": [{"name": str(p.Nomen.Name), "persistent": str(p.PersistentDataWeak), "values": [str(pear.Item) for pear in p.PersistentDataWeak.NonNullPears if pear is not None and pear.Item is not None]} for p in o.Parameters.Inputs]}
                        for o in objs if o.GetType().FullName == "Nuclei4.GH2.Gh2DefineVoxelValues"]
                except: case["gh2_value_identity_error"] = traceback.format_exc()
            if name == "07_Gradient Map":
                try:
                    script = next(o for o in objs if o.GetType().FullName == "ScriptComponents.Components.CSharpComponent")
                    diagnostic_path = os.path.join(System.Environment.GetEnvironmentVariable("NUCLEI_VALIDATION_TOOLS"), "script_component_diagnostic.py")
                    namespace = {"__name__": "script_probe"}
                    exec(compile(System.IO.File.ReadAllText(diagnostic_path), diagnostic_path, "exec"), namespace)
                    case["script_before"] = namespace["inspect"](script)
                    System.IO.File.WriteAllText(os.path.join(root, "gradient-script-before.json"), json.dumps(case["script_before"], sort_keys=True))
                    flags_script = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic
                    script_info = []
                    for member in list(script.GetType().GetFields(flags_script)) + list(script.GetType().GetProperties(flags_script)):
                        if not any(k in member.Name.lower() for k in ("code", "script", "source", "text")): continue
                        entry = {"name": member.Name, "signature": str(member)}
                        try:
                            value = member.GetValue(script)
                            entry["type"] = None if value is None else value.GetType().FullName
                            if isinstance(value, str) or entry["type"] == "System.String": entry["text"] = str(value)[:10000]
                        except Exception as error: entry["error"] = str(error)
                        script_info.append(entry)
                    case["gh2_script_metadata"] = script_info
                except: case["gh2_script_metadata_error"] = traceback.format_exc()
                try:
                    sampler = next(o for o in objs if o.GetType().FullName == "Grasshopper2.Parameters.Special.ImageSamplerObject")
                    case["gh2_converted_image_uri"] = str(sampler.ImageUri)
                except: case["gh2_image_inspection_error"] = traceback.format_exc()
            case["gh2_inventory"] = [{"type": o.GetType().FullName, "id": str(o.InstanceId),
                                      "pivot": [float(o.Attributes.Pivot.X), float(o.Attributes.Pivot.Y)] if o.Attributes is not None else None,
                                      "ports": gh2_ports(o)} for o in objs]
            native = [o for o in objs if o.GetType().FullName.startswith("Nuclei4.GH2.")]
            if native:
                case["gh2_position_api"] = [str(m) for m in native[0].GetType().GetMembers(BindingFlags.Instance | BindingFlags.Public)
                                             if any(k in m.Name.lower() for k in ("attribute", "location", "position", "pivot"))]
                case["gh2_attribute_api"] = [str(m) for m in native[0].Attributes.GetType().GetMembers(BindingFlags.Instance | BindingFlags.Public)
                                              if any(k in m.Name.lower() for k in ("location", "position", "pivot", "bounds"))]
            case["gh2_edges"] = gh2_edges(new)
            case["gh2_ordered_inputs"] = gh2_ordered_inputs(new)
            case["gh1_interop_objects"] = [{"type": o.GetType().FullName, "id": str(o.InstanceId)} for o in objs
                                             if "GH1Interop" in o.GetType().FullName or o.GetType().FullName.startswith("Grasshopper2.Interop.")]
            for item, obj in zip(case["gh1_interop_objects"], [o for o in objs if "GH1Interop" in o.GetType().FullName or o.GetType().FullName.startswith("Grasshopper2.Interop.")]):
                item["members"] = [str(m) for m in obj.GetType().GetMembers(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                                   if any(k in m.Name.lower() for k in ("component", "legacy", "source", "object"))]
            destination = os.path.join(root, name + "-converted.ghz")
            progress(name, "saving converted copy")
            gh2io = DocumentIO(new, False, False, True, False)
            if not gh2io.SaveCopy(destination, FileContents.Small, getattr(BackupMethod, "None"), None):
                raise Exception("converted working copy was not saved")
            case["converted_path"] = destination
            new.Close(); new = None
            prior = list(Document.AllDocuments)
            loader = Document.NewInertDocument()
            progress(name, "reopening converted copy")
            if not DocumentIO(loader, False, False, True, False).Open(destination, System.Array[Document]([]), None):
                raise Exception("converted working copy did not reopen")
            fresh = [d for d in Document.AllDocuments if not any(System.Object.ReferenceEquals(d, x) for x in prior)
                     and d.File is not None and str(d.File.Path) == destination]
            if len(fresh) != 1: raise Exception("could not identify reopened working copy")
            new = fresh[0]
            if name == "07_Gradient Map":
                try:
                    sampler = next(o for o in new.Objects.PrimaryAndSecondary if o.GetType().FullName == "Grasshopper2.Parameters.Special.ImageSamplerObject")
                    case["gh2_reopened_image_uri"] = str(sampler.ImageUri)
                    if System.Environment.GetEnvironmentVariable("NUCLEI_ARCHIVE_RESTORE_IMAGE") == "1":
                        image_path = case["gh1_embedded_image"]["path"]
                        sampler.ImageUri = System.Uri(image_path).AbsoluteUri
                        sampler.Expire()
                        case["runtime_image_override"] = str(sampler.ImageUri)
                except: case["gh2_image_reopen_error"] = traceback.format_exc()
            if name in ("08_City Map", "09_City Map + Multiple Populations"):
                case["gh2_reopened_map_images"] = image_mapper_state(new.Objects.PrimaryAndSecondary, "Nuclei4.GH2.Gh2VoxelImageMapper")
            if persistent_probe is not None:
                try: case["gh2_reopened_persistent_snapshot"] = persistent_probe["capture_gh2"](new)
                except: case["persistent_reopened_error"] = traceback.format_exc()
            reopened_types = [o.GetType().FullName for o in new.Objects.PrimaryAndSecondary]
            case["reopened_types_match"] = sorted(reopened_types) == sorted(case["gh2_types"])
            if not case["reopened_types_match"]: raise Exception("object types changed on reopen")
            case["reopened_ordered_inputs_match"] = gh2_ordered_inputs(new) == case["gh2_ordered_inputs"]
            case["reopened_edges_match"] = gh2_edges(new) == case["gh2_edges"]
            if not case["reopened_edges_match"]: raise Exception("wire endpoints changed on reopen")
            if name == "07_Gradient Map" and System.Environment.GetEnvironmentVariable("NUCLEI_ARCHIVE_SCRIPT_ONLY") == "1":
                try:
                    System.Environment.SetEnvironmentVariable("NUCLEI_SCRIPT_DIAGNOSTIC_DIR", System.Environment.GetEnvironmentVariable("NUCLEI_VALIDATION_TOOLS"))
                    helper_path = os.path.join(System.Environment.GetEnvironmentVariable("NUCLEI_VALIDATION_TOOLS"), "script_only_isolation.py")
                    namespace = {"__name__": "script_only_probe"}
                    exec(compile(System.IO.File.ReadAllText(helper_path), helper_path, "exec"), namespace)
                    case["script_only_diagnostic"] = namespace["run"](new, root, enabled=System.Environment.GetEnvironmentVariable("NUCLEI_ARCHIVE_SCRIPT_CONTROL") != "1", cancel_after_ms=30000)
                except: case["script_only_diagnostic_error"] = traceback.format_exc()
            disabled_types = [x for x in (System.Environment.GetEnvironmentVariable("NUCLEI_ARCHIVE_DISABLE_TYPES") or "").split(",") if x]
            if disabled_types:
                disabled = []
                for item in new.Objects.PrimaryAndSecondary:
                    if item.GetType().FullName in disabled_types:
                        item.Activity = ObjectActivity.Disabled; item.Expire()
                        disabled.append({"type": item.GetType().FullName, "id": str(item.InstanceId), "pivot": [float(item.Attributes.Pivot.X), float(item.Attributes.Pivot.Y)]})
                if set(x["type"] for x in disabled) != set(disabled_types): raise Exception("requested disabled type was not found")
                case["runtime_disabled_types"] = disabled
            if System.Environment.GetEnvironmentVariable("NUCLEI_ARCHIVE_DISABLE_INTEROP") == "1":
                disabled = []
                for item in new.Objects.PrimaryAndSecondary:
                    if "GH1Interop" in item.GetType().FullName:
                        item.Activity = ObjectActivity.Disabled; item.Expire(); disabled.append(str(item.InstanceId))
                case["runtime_disabled_interop"] = disabled
            if System.Environment.GetEnvironmentVariable("NUCLEI_ARCHIVE_SOLVER_ONLY") == "1":
                owners = {item["id"]: item["id"] for item in case["gh2_inventory"]}
                for item in case["gh2_inventory"]:
                    for ports in (item["ports"] or {}).values():
                        for port in ports: owners[port["id"]] = item["id"]
                reverse = {}
                for source, target in case["gh2_edges"]:
                    reverse.setdefault(owners.get(target, target), set()).add(owners.get(source, source))
                solver_node = next(item for item in case["gh2_inventory"] if item["type"] == "Nuclei4.GH2.SolverGpu")
                ancestors, pending = set(), [solver_node["id"]]
                while pending:
                    identifier = pending.pop()
                    if identifier in ancestors: continue
                    ancestors.add(identifier); pending.extend(reverse.get(identifier, ()))
                disabled = []
                for item in new.Objects.PrimaryAndSecondary:
                    if hasattr(item, "Parameters") and str(item.InstanceId) not in ancestors:
                        item.Activity = ObjectActivity.Disabled; item.Expire(); disabled.append(item.GetType().FullName)
                case["runtime_solver_only_disabled"] = disabled
            if name in ("01_Slime Intro", "02_Minimizing Transport Networks Simple", "03_Minimizing Transport Networks Complex", "04_Growth 1", "05_Growth 2", "06_Multiple Populations", "07_Gradient Map", "08_City Map", "09_City Map + Multiple Populations", "10_Attractor Curves 1", "11_Attractor Curves 2", "12_Vector Fields 1", "13_Vector Fields 2", "14_3D Intro", "15_Function Voxels", "16_Ants Intro", "17_Ants Complex", "18_Ants 3D Intro") and System.Environment.GetEnvironmentVariable("NUCLEI_ARCHIVE_SKIP_RUNTIME") != "1":
                progress(name, "running bounded GH2 and GH1 solves")
                sf = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic
                field_indices = [8, 9] if name in ("16_Ants Intro", "17_Ants Complex", "18_Ants 3D Intro") else [7]
                is_growth = name.startswith("04_") or name.startswith("05_")
                dynamic_population = any(o.GetType().FullName == "Nuclei4.GH2.Gh2ParticlePopulationSettings" for o in new.Objects.PrimaryAndSecondary)
                target_steps = 20 if is_growth else 3
                try:
                    progress(name, "configuring GH2 runtime")
                    solver = next(o for o in new.Objects.PrimaryAndSecondary if o.GetType().FullName == "Nuclei4.GH2.SolverGpu")
                    if name in ("14_3D Intro", "15_Function Voxels"):
                        if name == "15_Function Voxels":
                            enabled = []
                            for item in new.Objects.PrimaryAndSecondary:
                                type_name = item.GetType().FullName
                                if item.Activity == ObjectActivity.Disabled and (type_name == "Nuclei4.GH2.Gh2DefineVoxelValues" or type_name in ("Grasshopper2.Parameters.Special.ValueListObject", "Grasshopper2.Parameters.Special.NumberSliderObject")):
                                    item.Activity = ObjectActivity.Enabled; item.Expire(); enabled.append(type_name)
                            case["gh2_enabled_for_field_check"] = enabled
                        construct = next(o for o in new.Objects.PrimaryAndSecondary if o.GetType().FullName == "Nuclei4.GH2.ConstructVoxels")
                        group = next(o for o in new.Objects.PrimaryAndSecondary if o.GetType().FullName == "Nuclei4.GH2.SlimeParticleGroup")
                        for item in list(construct.Parameters.Inputs)[1:4]:
                            Connections.DisconnectAllInputs(item, None); item.Set(System.Array[System.Int32]([32])); item.Expire()
                        group_count_input = list(group.Parameters.Inputs)[2]
                        Connections.DisconnectAllInputs(group_count_input, None); group_count_input.Set(System.Array[System.Int32]([1000])); group_count_input.Expire()
                        case["runtime_fixture_override"] = "32x32x32 voxels and 1000 requested particles; saved defaults not exercised"
                        if name == "15_Function Voxels":
                            volume = next(o for o in new.Objects.PrimaryAndSecondary if o.GetType().FullName == "Nuclei4.GH2.Gh2VolumeToMesh")
                            update = list(volume.Parameters.Inputs)[5]
                            Connections.DisconnectAllInputs(update, None); update.Set(System.Array[System.Boolean]([False])); update.Expire()
                            next(o for o in new.Objects.PrimaryAndSecondary if o.GetType().FullName == "Nuclei4.GH2.Gh2DefineVoxelValues").Expire()
                            case["runtime_fixture_override"] += "; volume update disabled"
                    if name == "18_Ants 3D Intro":
                        construct = next(o for o in new.Objects.PrimaryAndSecondary if o.GetType().FullName == "Nuclei4.GH2.ConstructVoxels")
                        for item in list(construct.Parameters.Inputs)[1:4]:
                            Connections.DisconnectAllInputs(item, None); item.Set(System.Array[System.Int32]([32])); item.Expire()
                        case["runtime_fixture_override"] = "32x32x32 voxels; saved 250-cube defaults not exercised"
                    inputs = list(solver.Parameters.Inputs)
                    for index in (2, 3, 4, 5, 6): Connections.DisconnectAllInputs(inputs[index], None)
                    def set_bool(index, value):
                        inputs[index].Set(System.Array[System.Boolean]([value])); inputs[index].Expire()
                    def solve():
                        solver.Expire()
                        solution = new.Solution.StartWait(CancellationTokenSource(), SolutionMode.Regular)
                        if str(solution.Phase) != "Completed": raise Exception("solution phase " + str(solution.Phase))
                        return solution
                    def field(field_name): return solver.GetType().GetField(field_name, sf).GetValue(solver)
                    set_bool(2, False); set_bool(3, False); set_bool(4, True); set_bool(6, False)
                    inputs[5].Set(System.Array[System.Int32]([target_steps + 2])); inputs[5].Expire()
                    if name == "10_Attractor Curves 1":
                        attractor = next(o for o in new.Objects.PrimaryAndSecondary if o.GetType().FullName == "Nuclei4.GH2.Gh2VoxelAttractorCurve")
                        curve_input = list(attractor.Parameters.Inputs)[1]
                        attractor.Expire()
                    progress(name, "GH2 reset solution")
                    solved = solve()
                    if name == "13_Vector Fields 2":
                        try:
                            diagnostic_path = os.path.join(os.path.dirname(root), "field-interop-diagnostic.py")
                            namespace = {"__name__": "field_interop_probe"}
                            exec(compile(System.IO.File.ReadAllText(diagnostic_path), diagnostic_path, "exec"), namespace)
                            case["field_interop_diagnostic"] = namespace["inspect_point_charge"](new, solved)
                        except: case["field_interop_diagnostic_error"] = traceback.format_exc()
                    if int(field("iteration")) != 0 or field("gpuFaultMessage") is not None: raise Exception("reset failed")
                    if name == "15_Function Voxels":
                        try:
                            values_node = next(o for o in new.Objects.PrimaryAndSecondary if o.GetType().FullName == "Nuclei4.GH2.Gh2DefineVoxelValues")
                            case["gh2_scalar_node_state"] = {"phase": str(values_node.State.Phase), "fault": str(values_node.State.FaultException), "display": str(values_node.Display), "activity": str(values_node.Activity), "activity_values": list(System.Enum.GetNames(clr.GetClrType(ObjectActivity)))}
                            case["gh2_scalar_node_api"] = [str(p) for p in values_node.GetType().GetProperties(sf) if any(s in p.Name.lower() for s in ("enable", "lock", "state", "active"))]
                            case["gh2_scalar_state_api"] = [str(p) for p in values_node.State.GetType().GetProperties(sf)]
                            case["gh2_scalar_all_properties"] = [str(p) for p in values_node.GetType().GetProperties(sf)]
                            field_index = values_node.GetType().GetField("cachedField", sf).GetValue(values_node)
                            value_field = values_node.GetType().GetField("cachedOutput", sf).GetValue(values_node)
                            case["gh2_scalar"] = scalar_capture(value_field, field_index, "gh2", name)
                        except: case["gh2_scalar_error"] = traceback.format_exc()
                    if name == "07_Gradient Map":
                        try:
                            values_node = next(o for o in new.Objects.PrimaryAndSecondary if o.GetType().FullName == "Nuclei4.GH2.Gh2DefineVoxelValues")
                            field_index = values_node.GetType().GetField("cachedField", sf).GetValue(values_node)
                            value_field = values_node.GetType().GetField("cachedOutput", sf).GetValue(values_node)
                            case["gh2_scalar"] = scalar_capture(value_field, field_index, "gh2", name)
                            target = list(values_node.Parameters.Inputs)[2]
                            method = target.GetType().GetMethod("GetAllSourceTrees", sf)
                            stack = clr.GetClrType(CallStack).GetProperty("Empty", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(None)
                            trees = method.Invoke(target, System.Array[object]([solved, stack, System.Array[System.Guid](list(target.Inputs))]))
                            case["gh2_multiplier"] = double_capture([pear.Item for tree in trees if tree is not None for pear in tree.NonNullPears if pear is not None and pear.Item is not None], "gh2", name)
                            case["gh2_multiplier"]["branches"] = [[int(twig.ItemCount) for twig in tree.Twigs] for tree in trees if tree is not None]
                            remap = next(o for o in new.Objects.PrimaryAndSecondary if o.GetType().FullName == "MathsComponents.Intervals.RemapNumber")
                            remap_input = list(remap.Parameters.Inputs)[0]
                            method = remap_input.GetType().GetMethod("GetAllSourceTrees", sf)
                            source_trees = method.Invoke(remap_input, System.Array[object]([solved, stack, System.Array[System.Guid](list(remap_input.Inputs))]))
                            case["gh2_remap_input"] = double_capture([pear.Item for tree in source_trees if tree is not None for pear in tree.NonNullPears if pear is not None and pear.Item is not None], "gh2-remap", name)
                            sampler = next(o for o in new.Objects.PrimaryAndSecondary if o.GetType().FullName == "Grasshopper2.Parameters.Special.ImageSamplerObject")
                            case["gh2_image_sampler_api"] = [str(m) for m in sampler.GetType().GetMembers(sf) if any(k in m.Name.lower() for k in ("image", "bitmap", "file", "source", "path", "range"))]
                            case["gh2_image_uri"] = str(sampler.ImageUri)
                            source_property = sampler.GetType().GetProperty("CurrentSource", sf)
                            source = source_property.GetValue(sampler) if source_property is not None else None
                            if source is not None:
                                case["gh2_image_source_type"] = source.GetType().FullName
                                case["gh2_image_source_api"] = [str(m) for m in source.GetType().GetMembers(sf) if any(k in m.Name.lower() for k in ("image", "bitmap", "file", "pixel", "size", "width", "height"))]
                        except Exception as error: case["gh2_scalar_error"] = traceback.format_exc() + " INNER=" + str(getattr(error, "InnerException", None))
                    if name == "10_Attractor Curves 1":
                        attractor = next(o for o in new.Objects.PrimaryAndSecondary if o.GetType().FullName == "Nuclei4.GH2.Gh2VoxelAttractorCurve")
                        curve_input = list(attractor.Parameters.Inputs)[1]
                        case["gh2_curve_input_api"] = [str(m) for m in curve_input.GetType().GetMembers(sf) if any(k in m.Name.lower() for k in ("data", "tree", "value"))]
                        try:
                            method = curve_input.GetType().GetMethod("GetAllSourceTrees", sf)
                            case["call_stack_constructors"] = [str(x) for x in clr.GetClrType(CallStack).GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)]
                            case["call_stack_static"] = [str(x) for x in clr.GetClrType(CallStack).GetMembers(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)]
                            empty_property = clr.GetClrType(CallStack).GetProperty("Empty", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                            stack = empty_property.GetValue(None) if empty_property is not None else System.Activator.CreateInstance(clr.GetClrType(CallStack), True)
                            trees = method.Invoke(curve_input, System.Array[object]([solved, stack, System.Array[System.Guid](list(curve_input.Inputs))]))
                            case["gh2_curves"] = [describe_geometry(pear.Item) for tree in trees if tree is not None for pear in tree.NonNullPears if pear is not None and pear.Item is not None]
                        except Exception as error: case["gh2_curve_diagnostic_error"] = traceback.format_exc() + " INNER=" + str(getattr(error, "InnerException", None))
                    if name in ("02_Minimizing Transport Networks Simple", "03_Minimizing Transport Networks Complex"):
                        try:
                            inclusion = next(o for o in new.Objects.PrimaryAndSecondary if o.GetType().FullName == "Nuclei4.GH2.Gh2VoxelMeshInclusion")
                            mesh_input = list(inclusion.Parameters.Inputs)[1]
                            method = mesh_input.GetType().GetMethod("GetAllSourceTrees", sf)
                            stack = clr.GetClrType(CallStack).GetProperty("Empty", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(None)
                            trees = method.Invoke(mesh_input, System.Array[object]([solved, stack, System.Array[System.Guid](list(mesh_input.Inputs))]))
                            meshes = [pear.Item for tree in trees if tree is not None for pear in tree.NonNullPears if pear is not None and pear.Item is not None]
                            case["gh2_mesh_inputs"] = [mesh_capture(mesh, "gh2", name, i) for i, mesh in enumerate(meshes)]
                        except Exception as error: case["gh2_mesh_input_error"] = traceback.format_exc() + " INNER=" + str(getattr(error, "InnerException", None))
                    snapshot = field("snapshot")
                    if snapshot is None:
                        case["gh2_missing_snapshot_states"] = [{"type": o.GetType().FullName, "phase": str(o.State.Phase),
                            "fault": str(o.State.FaultException), "activity": str(o.Activity)} for o in new.Objects.PrimaryAndSecondary
                            if o.GetType().FullName.startswith("Nuclei4.GH2.")]
                        case["gh2_solver_input_states"] = [{"name": str(p.Nomen.Name), "phase": str(p.State.Phase), "sources": len(list(p.Inputs))} for p in inputs]
                        try:
                            stack = clr.GetClrType(CallStack).GetProperty("Empty", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(None)
                            diagnostics = []
                            for node in new.Objects.PrimaryAndSecondary:
                                if (node.GetType().FullName.startswith("Nuclei4.GH2.") or node.GetType().FullName in ("Grasshopper2.Components.Standard.GH1InteropComponent", "VectorComponents.Vectors.EvaluateField", "MathsComponents.Operators.MassAddition")) and hasattr(node, "Parameters"):
                                    for port in node.Parameters.Inputs:
                                        method = port.GetType().GetMethod("GetAllSourceTrees", sf)
                                        trees = method.Invoke(port, System.Array[object]([solved, stack, System.Array[System.Guid](list(port.Inputs))]))
                                        items = [pear.Item for tree in trees if tree is not None for pear in tree.NonNullPears if pear is not None and pear.Item is not None]
                                        diagnostics.append({"node": node.GetType().FullName, "port": str(port.Nomen.Name), "sources": len(list(port.Inputs)), "count": len(items), "types": sorted(set(item.GetType().FullName for item in items)), "phase": str(node.State.Phase), "fault": str(node.State.FaultException)})
                            case["gh2_input_tree_diagnostics"] = diagnostics
                        except: case["gh2_input_tree_diagnostic_error"] = traceback.format_exc()
                        raise Exception("solver reset did not create an input snapshot")
                    progress(name, "capturing GH2 reset inputs")
                    case["gh2_input_fields"] = input_field_fingerprints(snapshot, "gh2", name)
                    group_count = int(snapshot.GetType().GetField("GroupCount", sf).GetValue(snapshot))
                    indices = list(snapshot.GetType().GetField("ParticleGroupIndices", sf).GetValue(snapshot))
                    group_sizes = [sum(1 for value in indices if int(value) == group_index) for group_index in range(group_count)]
                    member = snapshot.GetType().GetProperty("Particles", sf)
                    if member is None: member = snapshot.GetType().GetField("Particles", sf)
                    count = len(member.GetValue(snapshot))
                    if count <= 0: raise Exception("starter contains no particles")
                    initial_positions = [[float(p.PPlane.Origin.X), float(p.PPlane.Origin.Y), float(p.PPlane.Origin.Z)] for p in member.GetValue(snapshot)]
                    set_bool(4, False); set_bool(3, True)
                    progress(name, "GH2 stepping")
                    population_counts = [count]
                    for i in range(1, target_steps + 1):
                        solve()
                        if int(field("iteration")) != i or field("gpuFaultMessage") is not None: raise Exception("step {} failed".format(i))
                        if is_growth:
                            backend = field("engine")
                            backend.GetType().GetMethod("SynchronizeParticleOutput").Invoke(backend, System.Array[object]([field("settings"), System.Int32(i - 1)]))
                            population_counts.append(len(member.GetValue(snapshot)))
                    set_bool(3, False); solve()
                    progress(name, "GH2 output readback")
                    if int(field("iteration")) != target_steps: raise Exception("pause advanced the solver")
                    solver.GetType().GetMethod("SynchronizeVoxelOutputOnDemand", sf).Invoke(solver, None)
                    voxel_field = field("outputField")
                    getter = voxel_field.GetType().GetMethod("GetScalarValue", sf)
                    support = {}
                    for index in field_indices:
                        values = [float(getter.Invoke(voxel_field, System.Array[object]([System.Int32(index), System.Int32(i)]))) for i in range(voxel_field.Count)]
                        support[str(index)] = sum(1 for value in values if value != 0)
                    if not any(support.values()) or int(field("iteration")) != target_steps: raise Exception("paused density output was empty or advanced")
                    backend = field("engine")
                    backend.GetType().GetMethod("SynchronizeParticleOutput").Invoke(backend, System.Array[object]([field("settings"), System.Int32(target_steps - 1)]))
                    final_positions = [[float(p.PPlane.Origin.X), float(p.PPlane.Origin.Y), float(p.PPlane.Origin.Z)] for p in member.GetValue(snapshot)]
                    moved = sum(1 for a, b in zip(initial_positions, final_positions) if sum((a[i] - b[i]) ** 2 for i in range(3)) > 1e-12)
                    case["gh2_movement_diagnostic"] = {"initial": count, "final": len(final_positions), "moved_indexed": moved, "iteration": int(field("iteration"))}
                    if (not dynamic_population and len(final_positions) != count) or moved <= 0 or int(field("iteration")) != target_steps: raise Exception("particle movement check failed")
                    case["runtime"] = {"status": "pass_sample", "particles": count, "final_particles": len(final_positions), "group_sizes": group_sizes, "moved_indexed": moved, "iteration": target_steps, "nonzero_fields": support, "population_counts": population_counts}
                    if name == "15_Function Voxels":
                        try:
                            volume.Activity = ObjectActivity.Enabled
                            vi = list(volume.Parameters.Inputs)
                            for index, value in ((1, 0), (3, 0), (4, 100000), (6, 0)):
                                Connections.DisconnectAllInputs(vi[index], None); vi[index].Set(System.Array[System.Int32]([value])); vi[index].Expire()
                            Connections.DisconnectAllInputs(vi[2], None); vi[2].Set(System.Array[System.Double]([0.5])); vi[2].Expire()
                            results = []
                            for mode in (0, 1):
                                vi[3].Set(System.Array[System.Int32]([mode])); vi[3].Expire()
                                vi[5].Set(System.Array[System.Boolean]([True])); vi[5].Expire(); volume.Expire(); solve()
                                get_output = volume.GetType().GetField("cachedOutput", sf)
                                first = get_output.GetValue(volume)
                                if first is None: raise Exception("volume mode {} returned no output".format(mode))
                                first_type = first.GetType().FullName
                                if hasattr(first, "IsValid") and not first.IsValid: raise Exception("volume mode {} returned invalid output".format(mode))
                                volume.Expire(); solve(); second = get_output.GetValue(volume)
                                if second is None or System.Object.ReferenceEquals(first, second): raise Exception("held Update did not rebuild")
                                vi[5].Set(System.Array[System.Boolean]([False])); vi[5].Expire(); volume.Expire(); solve()
                                held = get_output.GetValue(volume)
                                if not System.Object.ReferenceEquals(second, held): raise Exception("Update off did not preserve cache")
                                if int(field("iteration")) != target_steps: raise Exception("volume check advanced solver")
                                results.append({"mode": mode, "type": first_type, "held_update_rebuilt": True, "off_retained": True})
                            case["gh2_volume"] = {"status": "pass_sample", "modes": results}
                        except: case["gh2_volume"] = {"status": "blocked", "reason": traceback.format_exc()}
                except:
                    case["runtime"] = {"status": "blocked", "reason": traceback.format_exc()}
                reference = None
                try:
                    if System.Environment.GetEnvironmentVariable("NUCLEI_ARCHIVE_GH2_ONLY") == "1":
                        raise Exception("GH1 runtime intentionally skipped for GH2-only diagnostic")
                    progress(name, "opening GH1 runtime copy")
                    from Grasshopper.Kernel.Types import GH_Boolean, GH_Integer, GH_Number
                    if System.Environment.GetEnvironmentVariable("NUCLEI_ARCHIVE_DIRECT_READ") == "1":
                        source_archive = GH_Archive()
                        if not source_archive.ReadFromFile(path): raise Exception("GH1 runtime archive failed to read")
                        reference = GH_Document()
                        if not source_archive.ExtractObject(reference, "Definition"): raise Exception("GH1 runtime document extraction failed")
                    else:
                        original_io = GH_DocumentIO()
                        if not original_io.Open(path): raise Exception("GH1 runtime copy failed to reopen")
                        reference = original_io.Document
                    for obj in reference.Objects:
                        if "Timer" in obj.GetType().Name and hasattr(obj, "Locked"): obj.Locked = True
                    if System.Environment.GetEnvironmentVariable("NUCLEI_ARCHIVE_SOLVER_ONLY") == "1":
                        owners = {item["id"]: item["id"] for item in case["gh1_inventory"]}
                        for item in case["gh1_inventory"]:
                            for ports in (item["ports"] or {}).values():
                                for port in ports: owners[port["id"]] = item["id"]
                        reverse = {}
                        for source, target in case["gh1_edges"]:
                            reverse.setdefault(owners.get(target, target), set()).add(owners.get(source, source))
                        solver_node = next(item for item in case["gh1_inventory"] if item["type"] == "Nuclei4.SolverGPU")
                        ancestors, pending = set(), [solver_node["id"]]
                        while pending:
                            identifier = pending.pop()
                            if identifier in ancestors: continue
                            ancestors.add(identifier); pending.extend(reverse.get(identifier, ()))
                        disabled = []
                        for item in reference.Objects:
                            if hasattr(item, "Params") and str(item.InstanceGuid) not in ancestors:
                                item.Locked = True; disabled.append(item.GetType().FullName)
                        case["gh1_runtime_solver_only_disabled"] = disabled
                    if name in ("14_3D Intro", "15_Function Voxels"):
                        if name == "15_Function Voxels":
                            enabled = []
                            for item in reference.Objects:
                                type_name = item.GetType().FullName
                                if hasattr(item, "Locked") and item.Locked and type_name in ("Nuclei4.Voxel_Values", "Grasshopper.Kernel.Special.GH_ValueList", "Grasshopper.Kernel.Special.GH_NumberSlider"):
                                    item.Locked = False; enabled.append(type_name)
                            case["gh1_enabled_for_field_check"] = enabled
                        construct = next(o for o in reference.Objects if o.GetType().FullName == "Nuclei4.VoxelConstructor")
                        group = next(o for o in reference.Objects if o.GetType().FullName == "Nuclei4.ParticleGroup_Constructor_Slime")
                        for item in list(construct.Params.Input)[1:4]:
                            item.RemoveAllSources(); item.PersistentData.Clear(); item.PersistentData.Append(GH_Integer(32)); item.ExpireSolution(False)
                        group_count_input = group.Params.Input[2]
                        group_count_input.RemoveAllSources(); group_count_input.PersistentData.Clear(); group_count_input.PersistentData.Append(GH_Integer(1000)); group_count_input.ExpireSolution(False)
                        if name == "15_Function Voxels":
                            volume = next(o for o in reference.Objects if o.GetType().FullName == "Nuclei4.GpuVolumeToMesh")
                            update = volume.Params.Input[5]
                            update.RemoveAllSources(); update.PersistentData.Clear(); update.PersistentData.Append(GH_Boolean(False)); update.ExpireSolution(False)
                    if name == "18_Ants 3D Intro":
                        construct = next(o for o in reference.Objects if o.GetType().FullName == "Nuclei4.VoxelConstructor")
                        for item in list(construct.Params.Input)[1:4]:
                            item.RemoveAllSources(); item.PersistentData.Clear(); item.PersistentData.Append(GH_Integer(32)); item.ExpireSolution(False)
                    gh1_solver = next(o for o in reference.Objects if o.GetType().FullName == "Nuclei4.SolverGPU")
                    reset = gh1_solver.Params.Input[0]
                    reset.RemoveAllSources()
                    def reset_value(value):
                        reset.PersistentData.Clear(); reset.PersistentData.Append(GH_Boolean(value)); reset.ExpireSolution(False)
                    def gh1_field(field_name): return gh1_solver.GetType().GetField(field_name, sf).GetValue(gh1_solver)
                    Grasshopper.Instances.DocumentServer.AddDocument(reference)
                    progress(name, "GH1 reset solution")
                    reference.Enabled = True; reset_value(True); reference.NewSolution(True)
                    if int(gh1_field("iteration")) != 0 or gh1_field("gpuFaultMessage") is not None: raise Exception("GH1 reset failed")
                    if name == "15_Function Voxels":
                        try:
                            values_node = next(o for o in reference.Objects if o.GetType().FullName == "Nuclei4.Voxel_Values")
                            case["gh1_scalar_node_state"] = {"locked": bool(values_node.Locked), "error": [str(x) for x in values_node.RuntimeMessages(Grasshopper.Kernel.GH_RuntimeMessageLevel.Error)], "warning": [str(x) for x in values_node.RuntimeMessages(Grasshopper.Kernel.GH_RuntimeMessageLevel.Warning)]}
                            case["gh1_locked_objects"] = [o.GetType().FullName for o in reference.Objects if hasattr(o, "Locked") and o.Locked]
                            field_index = values_node.GetType().GetField("cachedValueIndex", sf).GetValue(values_node)
                            value_field = values_node.GetType().GetField("cachedOutputVoxels", sf).GetValue(values_node)
                            case["gh1_scalar"] = scalar_capture(value_field, field_index, "gh1", name)
                        except: case["gh1_scalar_error"] = traceback.format_exc()
                    if name == "07_Gradient Map":
                        try:
                            values_node = next(o for o in reference.Objects if o.GetType().FullName == "Nuclei4.Voxel_Values")
                            field_index = values_node.GetType().GetField("cachedValueIndex", sf).GetValue(values_node)
                            value_field = values_node.GetType().GetField("cachedOutputVoxels", sf).GetValue(values_node)
                            case["gh1_scalar"] = scalar_capture(value_field, field_index, "gh1", name)
                            tree = values_node.GetType().GetField("valueMultiplierTree", sf).GetValue(values_node)
                            case["gh1_multiplier"] = double_capture([item.Value for item in tree.AllData(True)], "gh1", name)
                            case["gh1_multiplier"]["branches"] = [[int(branch.Count) for branch in tree.Branches]]
                            remap = next(o for o in reference.Objects if o.GetType().FullName == "MathComponents.DomainComponents.Component_RemapNumbers")
                            case["gh1_remap_input"] = double_capture([item.Value for item in remap.Params.Input[0].VolatileData.AllData(True)], "gh1-remap", name)
                            sampler = next(o for o in reference.Objects if o.GetType().FullName == "Grasshopper.Kernel.Special.GH_ImageSampler")
                            case["gh1_image_sampler_api"] = [str(m) for m in sampler.GetType().GetMembers(sf) if any(k in m.Name.lower() for k in ("image", "bitmap", "file", "source", "path", "range"))]
                            case["gh1_image_info"] = {"embedded": bool(sampler.ImageSaveInFile), "file": str(sampler.ImageFilePath), "width": sampler.Image.Width if sampler.Image is not None else None, "height": sampler.Image.Height if sampler.Image is not None else None}
                        except: case["gh1_scalar_error"] = traceback.format_exc()
                    if name == "10_Attractor Curves 1":
                        attractor = next(o for o in reference.Objects if o.GetType().FullName == "Nuclei4.Voxel_Attractor_Curve")
                        curves = attractor.GetType().GetField("attractorCurves", sf).GetValue(attractor)
                        case["gh1_curves"] = [describe_geometry(curve) for curve in curves]
                    if name in ("02_Minimizing Transport Networks Simple", "03_Minimizing Transport Networks Complex"):
                        try:
                            inclusion = next(o for o in reference.Objects if o.GetType().FullName == "Nuclei4.Voxel_MeshInclusion")
                            meshes = list(inclusion.Params.Input[1].VolatileData.AllData(True))
                            case["gh1_mesh_inputs"] = [mesh_capture(mesh, "gh1", name, i) for i, mesh in enumerate(meshes)]
                        except: case["gh1_mesh_input_error"] = traceback.format_exc()
                    snapshot_type = gh1_solver.GetType().Assembly.GetType("Nuclei4.SolverGpuInputSnapshot")
                    capture_method = next(m for m in snapshot_type.GetMethods(BindingFlags.Public | BindingFlags.Static)
                                          if m.Name == "Capture" and len(m.GetParameters()) == 3 and m.GetParameters()[0].ParameterType.FullName == "Nuclei4.VoxelField")
                    settings = gh1_field("latestSolverSettings")
                    wrap = settings.GetType().GetField("WrapBoundaries").GetValue(settings)
                    gh1_snapshot = capture_method.Invoke(None, System.Array[object]([gh1_field("inputVoxelReference"), gh1_field("particleGroupReferences"), wrap]))
                    case["gh1_input_fields"] = input_field_fingerprints(gh1_snapshot, "gh1", name)
                    case["input_fields_match"] = all((case.get("gh2_input_fields", {}).get(k) or {}).get("sha256") == (v or {}).get("sha256")
                                                     for k, v in case["gh1_input_fields"].items())
                    reference_particles = gh1_field("particles")
                    ordered = reference_particles.GetType().GetField("OrderedParticleGroups", sf).GetValue(reference_particles)
                    actual_group_sizes = [sum(1 for particle in reference_particles if System.Object.ReferenceEquals(particle.parentParticleGroup, group)) for group in ordered]
                    initial_positions = [[float(p.PPlane.Origin.X), float(p.PPlane.Origin.Y), float(p.PPlane.Origin.Z)] for p in reference_particles]
                    reset_value(False)
                    progress(name, "GH1 stepping")
                    population_counts = [len(reference_particles)]
                    for i in range(1, target_steps + 1):
                        gh1_solver.ExpireSolution(False); reference.NewSolution(False)
                        if int(gh1_field("iteration")) != i or gh1_field("gpuFaultMessage") is not None: raise Exception("GH1 step {} failed".format(i))
                        if is_growth:
                            gh1_solver.GetType().GetMethod("SynchronizeParticleOutputOnDemand", sf).Invoke(gh1_solver, None)
                            population_counts.append(len(gh1_field("particles")))
                    progress(name, "GH1 output readback")
                    gh1_solver.GetType().GetMethod("SynchronizeVoxelOutputOnDemand", sf).Invoke(gh1_solver, None)
                    vf = gh1_field("voxels")
                    get_value = vf.GetType().GetMethod("GetScalarValue", sf)
                    support = {}
                    for index in field_indices:
                        values = [float(get_value.Invoke(vf, System.Array[object]([System.Int32(index), System.Int32(i)]))) for i in range(vf.Count)]
                        support[str(index)] = sum(1 for value in values if value != 0)
                    count = len(gh1_field("particles"))
                    if count <= 0 or not any(support.values()) or int(gh1_field("iteration")) != target_steps: raise Exception("GH1 output empty or advanced")
                    gh1_solver.GetType().GetMethod("SynchronizeParticleOutputOnDemand", sf).Invoke(gh1_solver, None)
                    final_positions = [[float(p.PPlane.Origin.X), float(p.PPlane.Origin.Y), float(p.PPlane.Origin.Z)] for p in gh1_field("particles")]
                    moved = sum(1 for a, b in zip(initial_positions, final_positions) if sum((a[i] - b[i]) ** 2 for i in range(3)) > 1e-12)
                    case["gh1_movement_diagnostic"] = {"initial": len(initial_positions), "final": len(final_positions), "moved_indexed": moved, "iteration": int(gh1_field("iteration"))}
                    if (not dynamic_population and len(final_positions) != count) or moved <= 0 or int(gh1_field("iteration")) != target_steps: raise Exception("GH1 particle movement check failed")
                    case["gh1_runtime"] = {"status": "pass_sample", "particles": len(initial_positions), "final_particles": len(final_positions), "group_sizes": actual_group_sizes, "requested_group_sizes": list(gh1_field("particleGroupParticleCounts")), "moved_indexed": moved, "iteration": target_steps, "nonzero_fields": support, "population_counts": population_counts}
                    if name == "13_Vector Fields 2":
                        try:
                            from Rhino.Geometry import Vector3d
                            legacy_vectors = next(o for o in reference.Objects if o.GetType().FullName == "Nuclei4.Voxel_Vectors")
                            vectors = [item.Value if hasattr(item, "Value") else item for item in legacy_vectors.Params.Input[1].VolatileData.AllData(True)]
                            frequencies = [int(item.Value if hasattr(item, "Value") else item) for item in legacy_vectors.Params.Input[2].VolatileData.AllData(True)]
                            gh2_vectors = next(o for o in new.Objects.PrimaryAndSecondary if o.GetType().FullName == "Nuclei4.GH2.Gh2DefineVoxelVectors")
                            vinput, finput = list(gh2_vectors.Parameters.Inputs)[1:3]
                            Connections.DisconnectAllInputs(vinput, None); vinput.Set(System.Array[Vector3d](vectors)); vinput.Expire()
                            Connections.DisconnectAllInputs(finput, None); finput.Set(System.Array[System.Int32](frequencies)); finput.Expire()
                            gh2_vectors.Expire(); set_bool(3, False); set_bool(4, True); solve()
                            snapshot = field("snapshot")
                            if snapshot is None or int(field("iteration")) != 0: raise Exception("identical vector inputs did not create GH2 snapshot")
                            captured = input_field_fingerprints(snapshot, "gh2-identical-vectors", name)
                            same = all((captured.get(k) or {}).get("sha256") == (v or {}).get("sha256") for k, v in case["gh1_input_fields"].items())
                            case["vector_override_diagnostic"] = {"status": "captured", "vectors": len(vectors), "frequencies": len(frequencies), "identical_input_fields": same, "fields": captured}
                        except: case["vector_override_diagnostic"] = {"status": "blocked", "reason": traceback.format_exc()}
                    if name in ("02_Minimizing Transport Networks Simple", "03_Minimizing Transport Networks Complex") and case.get("runtime", {}).get("status") == "pass_sample":
                        try:
                            from Rhino.Geometry import Mesh
                            Connections.DisconnectAllInputs(mesh_input, None)
                            source_meshes = [item.Value if hasattr(item, "Value") else item for item in meshes]
                            mesh_input.Set(System.Array[Mesh](source_meshes)); mesh_input.Expire()
                            gh2_inclusion = next(o for o in new.Objects.PrimaryAndSecondary if o.GetType().FullName == "Nuclei4.GH2.Gh2VoxelMeshInclusion")
                            gh2_inclusion.Expire()
                            set_bool(3, False); set_bool(4, True); solve()
                            if int(field("iteration")) != 0: raise Exception("mesh override reset failed")
                            same_mesh_fields = input_field_fingerprints(field("snapshot"), "gh2-identical-mesh", name)
                            same = all((same_mesh_fields.get(k) or {}).get("sha256") == (v or {}).get("sha256") for k, v in case["gh1_input_fields"].items())
                            case["mesh_override_diagnostic"] = {"status": "captured", "identical_input_fields": same, "fields": same_mesh_fields}
                        except: case["mesh_override_diagnostic"] = {"status": "blocked", "reason": traceback.format_exc()}
                    if name == "07_Gradient Map" and case.get("runtime", {}).get("status") == "pass_sample" and "gh1_multiplier" in case:
                        try:
                            values_node_gh2 = next(o for o in new.Objects.PrimaryAndSecondary if o.GetType().FullName == "Nuclei4.GH2.Gh2DefineVoxelValues")
                            target = list(values_node_gh2.Parameters.Inputs)[2]
                            Connections.DisconnectAllInputs(target, None)
                            target.Set(System.Array[System.Double]([item.Value for item in tree.AllData(True)])); target.Expire(); values_node_gh2.Expire()
                            set_bool(3, False); set_bool(4, True); solve()
                            if int(field("iteration")) != 0: raise Exception("multiplier override reset failed")
                            same_values_fields = input_field_fingerprints(field("snapshot"), "gh2-identical-multiplier", name)
                            same = all((same_values_fields.get(k) or {}).get("sha256") == (v or {}).get("sha256") for k, v in case["gh1_input_fields"].items())
                            case["multiplier_override_diagnostic"] = {"status": "captured", "identical_input_fields": same, "fields": same_values_fields}
                        except: case["multiplier_override_diagnostic"] = {"status": "blocked", "reason": traceback.format_exc()}
                    if name == "15_Function Voxels":
                        try:
                            volume = next(o for o in reference.Objects if o.GetType().FullName == "Nuclei4.GpuVolumeToMesh")
                            volume.Locked = False
                            vi = list(volume.Params.Input)
                            def set_gh1(index, value):
                                vi[index].RemoveAllSources(); vi[index].PersistentData.Clear(); vi[index].PersistentData.Append(value); vi[index].ExpireSolution(False)
                            for index, value in ((1, 0), (3, 0), (4, 100000), (6, 0)): set_gh1(index, GH_Integer(value))
                            set_gh1(2, GH_Number(0.5))
                            results = []
                            for mode in (0, 1):
                                set_gh1(3, GH_Integer(mode)); set_gh1(5, GH_Boolean(True)); volume.ExpireSolution(False); reference.NewSolution(False)
                                get_output = volume.GetType().GetField("cachedOutput", sf)
                                first = get_output.GetValue(volume)
                                if first is None: raise Exception("GH1 volume mode {} returned no output".format(mode))
                                first_type = first.GetType().FullName
                                if hasattr(first, "IsValid") and not first.IsValid: raise Exception("GH1 volume mode {} returned invalid output".format(mode))
                                volume.ExpireSolution(False); reference.NewSolution(False); second = get_output.GetValue(volume)
                                if second is None or System.Object.ReferenceEquals(first, second): raise Exception("GH1 held Update did not rebuild")
                                set_gh1(5, GH_Boolean(False)); volume.ExpireSolution(False); reference.NewSolution(False)
                                held = get_output.GetValue(volume)
                                if not System.Object.ReferenceEquals(second, held): raise Exception("GH1 Update off did not preserve cache")
                                if int(gh1_field("iteration")) != target_steps: raise Exception("GH1 volume check advanced solver")
                                results.append({"mode": mode, "type": first_type, "held_update_rebuilt": True, "off_retained": True})
                            case["gh1_volume"] = {"status": "pass_sample", "modes": results}
                        except: case["gh1_volume"] = {"status": "blocked", "reason": traceback.format_exc()}
                    if name == "10_Attractor Curves 1" and case.get("runtime", {}).get("status") == "pass_sample":
                        try:
                            from Rhino.Geometry import Curve
                            Connections.DisconnectAllInputs(curve_input, None)
                            curve_input.Set(System.Array[Curve](list(curves))); curve_input.Expire()
                            gh2_attractor = next(o for o in new.Objects.PrimaryAndSecondary if o.GetType().FullName == "Nuclei4.GH2.Gh2VoxelAttractorCurve")
                            gh2_attractor.Expire()
                            set_bool(3, False); set_bool(4, True); solve()
                            if int(field("iteration")) != 0: raise Exception("override reset failed")
                            same_curves_fields = input_field_fingerprints(field("snapshot"), "gh2-identical-curves", name)
                            same = all((same_curves_fields.get(k) or {}).get("sha256") == (v or {}).get("sha256") for k, v in case["gh1_input_fields"].items())
                            case["curve_override_diagnostic"] = {"status": "captured", "identical_input_fields": same, "fields": same_curves_fields}
                        except:
                            case["curve_override_diagnostic"] = {"status": "blocked", "reason": traceback.format_exc()}
                except:
                    case["gh1_runtime"] = {"status": "blocked", "reason": traceback.format_exc()}
                finally:
                    if reference is not None:
                        try: Grasshopper.Instances.DocumentServer.RemoveDocument(reference); reference.Dispose()
                        except: case["gh1_runtime_cleanup"] = traceback.format_exc()
            case["status"] = "converted_unverified"
            progress(name, "completed preflight")
        except:
            case["reason"] = traceback.format_exc()
        finally:
            if new is not None:
                try: new.Close()
                except: case["cleanup"] = traceback.format_exc()
            if loader is not None:
                try: loader.Close()
                except: case["cleanup_loader"] = traceback.format_exc()
            if old is not None:
                try: old.Dispose()
                except: case["cleanup_gh1"] = traceback.format_exc()
            try:
                after_gh2 = list(Document.AllDocuments)
                after_gh1_count = int(Grasshopper.Instances.DocumentServer.DocumentCount)
                case['cleanup_baseline'] = {'gh1_count_before':baseline_gh1_count, 'gh1_count_after':after_gh1_count,
                    'gh2_count_before':len(baseline_gh2), 'gh2_count_after':len(after_gh2)}
                if (len(after_gh2) != len(baseline_gh2) or
                    any(not any(System.Object.ReferenceEquals(d, x) for x in after_gh2) for d in baseline_gh2) or
                    after_gh1_count != baseline_gh1_count):
                    raise Exception('document ownership did not return to baseline')
                if any(k in case for k in ('cleanup','cleanup_loader','cleanup_gh1','gh1_runtime_cleanup')):
                    raise Exception('document cleanup raised an exception')
            except:
                case['group_abort'] = traceback.format_exc(); case['status'] = 'blocked'
            case_watch.Stop(); case['elapsed_seconds'] = case_watch.Elapsed.TotalSeconds
            case_path = os.path.join(root, "case-" + name + ".json")
            with open(case_path + ".tmp", "w") as stream: json.dump(case, stream, sort_keys=True)
            System.IO.File.Move(case_path + ".tmp", case_path)
        if 'group_abort' in case: break
    result["status"] = "converted_unverified" if all(c["status"] == "converted_unverified" for c in result["cases"]) else "blocked"
except:
    result["reason"] = traceback.format_exc()
with open(os.path.join(root, "archive-pilot.json"), "w") as stream:
    json.dump(result, stream, sort_keys=True)
