"""Bounded GH1 vs converted GH2 iteration-limit probe inside isolated Rhino.

Creates only disposable in-memory documents and run-directory GHZ copies.
It checks step counts/limits, not GPU particle equality. A current candidate
that overrides the migrated Iterations token with Max=100000 should mismatch.
"""
import clr
import json
import os
import traceback
import System
from System.Reflection import BindingFlags

root = System.Environment.GetEnvironmentVariable("NUCLEI_LIMIT_RUN_ROOT")
result = {"status": "blocked", "scope": "paired bounded iteration-limit precedence", "cases": []}
flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public

try:
    import Grasshopper
    clr.AddReference("Grasshopper2")
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Types import GH_Integer, GH_Boolean, GH_Point
    from Grasshopper2.Doc import Document, DocumentIO, FileContents, BackupMethod, SolutionMode
    from Grasshopper2.Doc.Migration import MigrationLevel
    from Grasshopper2.Interop import IGH_Document
    from Grasshopper2.Parameters import Connections
    from Rhino.Geometry import Point3d
    from Eto.Drawing import PointF
    from System.Threading import CancellationTokenSource

    convert = clr.GetClrType(DocumentIO).GetMethod("Convert1", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
    server = Grasshopper.Instances.ComponentServer
    def max_state(port):
        tree = port.PersistentDataWeak
        return {"sources": [str(s) for s in port.Inputs], "tree_missing": tree is None,
                "persistent": [] if tree is None else [str(p.Item) for p in tree.NonNullPears if p is not None and p.Item is not None]}
    gh1_ids = ("a3940a4d-9015-411c-9ffa-e38ecc90d394", "24ede5e7-2957-4f98-8f83-80c6f5dfd31f",
               "e794ab27-6d27-4107-929f-b88e16209976", "117cfcd7-ca25-4b01-8d76-688e2661ebb6")
    cases = [
        # name, migrated token, GH1 comparison token, GH2 explicit Max mode/value
        ("legacy_token_2", 2, 2, "migrated", None),
        ("explicit_literal_3", 2, 3, "literal", 3),
        ("explicit_connected_4", 2, 4, "connected", 4),
        ("explicit_literal_0", 2, 0, "literal", 0),
        ("explicit_literal_negative", 2, 0, "literal", -3),
        ("explicit_literal_100000", 2, 100000, "literal", 100000),
        ("default_no_token", None, None, "migrated", None),
        ("legacy_token_0", 0, 0, "migrated", None),
        ("legacy_token_negative", -3, -3, "migrated", None),
    ]
    for name, token, reference_token, mode, explicit in cases:
        item = {"name": name, "status": "blocked", "token": token, "gh1_reference_token": reference_token,
                "max_mode": mode, "explicit_max": explicit}
        result["cases"].append(item)
        old = new = loader = None
        added = False
        try:
            System.IO.File.WriteAllText(os.path.join(root, "progress.txt"), name + " | constructing fixture")
            objs = [server.EmitObject(System.Guid(i)) for i in gh1_ids]
            if any(o is None for o in objs): raise Exception("GH1 fixture component unavailable")
            voxel, group, solver, iterations = objs
            old = GH_Document()
            for o in objs: old.AddObject(o, False)
            for index in (1, 2):
                voxel.Params.Input[index].PersistentData.Clear()
                voxel.Params.Input[index].PersistentData.Append(GH_Integer(16))
            group.Params.Input[0].AddSource(voxel.Params.Output[0])
            group.Params.Input[1].PersistentData.Append(GH_Point(Point3d(4.5, 4.5, 0.5)))
            group.Params.Input[1].PersistentData.Append(GH_Point(Point3d(10.5, 10.5, 0.5)))
            reset_input = solver.Params.Input[0]
            reset_input.PersistentData.Clear()
            reset_input.PersistentData.Append(GH_Boolean(True))
            solver.Params.Input[1].AddSource(voxel.Params.Output[0]); solver.Params.Input[2].AddSource(group.Params.Output[0])
            if token is not None:
                iterations.Params.Input[0].PersistentData.Clear()
                iterations.Params.Input[0].PersistentData.Append(GH_Integer(token))
                solver.Params.Input[3].AddSource(iterations.Params.Output[0])
            System.IO.File.WriteAllText(os.path.join(root, "progress.txt"), name + " | converting and reopening")
            new = convert.Invoke(None, System.Array[object]([IGH_Document(old), MigrationLevel.Total]))
            if new is None: raise Exception("GH1 to GH2 conversion returned null")
            gh2solver = next(o for o in new.Objects.PrimaryAndSecondary if o.GetType().FullName == "Nuclei4.GH2.SolverGpu")
            inputs = list(gh2solver.Parameters.Inputs)
            max_input = inputs[5]
            item["converted_max_before_override"] = max_state(max_input)
            # Disable continuous Run on the disposable copy and drive explicit steps.
            for index in (2, 3, 4): Connections.DisconnectAllInputs(inputs[index], None)
            inputs[2].Set(System.Array[System.Boolean]([False])); inputs[3].Set(System.Array[System.Boolean]([False])); inputs[4].Set(System.Array[System.Boolean]([True]))
            if mode == "literal":
                Connections.DisconnectAllInputs(max_input, None)
                max_input.Set(System.Array[System.Int32]([explicit]))
            elif mode == "connected":
                from Grasshopper2.Parameters.Standard import IntegerParameter
                source = IntegerParameter()
                if not new.Objects.Add(source, PointF(800, 700)): raise Exception("integer source could not be added")
                source.Set(System.Array[System.Int32]([explicit]))
                Connections.DisconnectAllInputs(max_input, None)
                if not Connections.Connect(source, max_input, None): raise Exception("Max connection failed")
            destination = os.path.join(root, name + ".ghz")
            if not DocumentIO(new, False, False, True, False).SaveCopy(destination, FileContents.Small, getattr(BackupMethod, "None"), None):
                raise Exception("could not save disposable GH2 definition")
            new.Close(); new = None
            prior = list(Document.AllDocuments); loader = Document.NewInertDocument()
            if not DocumentIO(loader, False, False, True, False).Open(destination, System.Array[Document]([]), None):
                raise Exception("could not reopen disposable GH2 definition")
            found = [d for d in Document.AllDocuments if not any(System.Object.ReferenceEquals(d, x) for x in prior)
                     and d.File is not None and str(d.File.Path) == destination]
            if len(found) != 1: raise Exception("reopened GH2 copy is ambiguous")
            new = found[0]
            gh2solver = next(o for o in new.Objects.PrimaryAndSecondary if o.GetType().FullName == "Nuclei4.GH2.SolverGpu")
            inputs = list(gh2solver.Parameters.Inputs)
            item["reopened_max"] = max_state(inputs[5])

            # Reference limit can differ only in explicit GH2 Max override cases.
            if reference_token is not None:
                iterations.Params.Input[0].PersistentData.Clear()
                iterations.Params.Input[0].PersistentData.Append(GH_Integer(reference_token))
                iterations.Params.Input[0].ExpireSolution(False)
                iterations.ExpireSolution(False)
            System.IO.File.WriteAllText(os.path.join(root, "progress.txt"), name + " | GH1 reference")
            Grasshopper.Instances.DocumentServer.AddDocument(old); added = True
            old.Enabled = True; old.NewSolution(True)
            get1 = lambda field: solver.GetType().GetField(field, flags).GetValue(solver)
            if int(get1("iteration")) != 0 or get1("gpuFaultMessage") is not None: raise Exception("GH1 reset failed")
            setting1 = get1("latestSolverSettings")
            if setting1 is None: raise Exception("GH1 resolved settings unavailable")
            item["gh1_resolved_max"] = int(setting1.GetType().GetField("MaxIterations", flags).GetValue(setting1))
            # SetPersistentData can leave existing values in a parameter. Match
            # the validated tiny/archive runners: replace, don't append, so a
            # [True, False] item-access tree cannot reset and step per solution.
            reset_input.PersistentData.Clear()
            reset_input.PersistentData.Append(GH_Boolean(False))
            reset_input.ExpireSolution(False)
            gh1_steps = []
            item["gh1_reset_values"] = []
            item["gh1_engine_ids"] = []
            for _ in range(4):
                solver.ExpireSolution(False); old.NewSolution(False)
                if get1("gpuFaultMessage") is not None: raise Exception("GH1 GPU fault")
                reset_values = [bool(value.Value) for value in reset_input.VolatileData.AllData(True)]
                item["gh1_reset_values"].append(reset_values)
                engine = get1("fullSolverEngine")
                item["gh1_engine_ids"].append(None if engine is None else int(engine.GetHashCode()))
                if reset_values != [False]: raise Exception("GH1 reset input is not exactly one False value")
                gh1_steps.append(int(get1("iteration")))
            item["gh1_steps"] = gh1_steps

            get2 = lambda field: gh2solver.GetType().GetField(field, flags).GetValue(gh2solver)
            System.IO.File.WriteAllText(os.path.join(root, "progress.txt"), name + " | GH2 converted fixture")
            def solve():
                for index in (2, 3, 4, 5, 6): inputs[index].Expire()
                gh2solver.Expire()
                sol = new.Solution.StartWait(CancellationTokenSource(), SolutionMode.Regular)
                if str(sol.Phase) != "Completed" or get2("gpuFaultMessage") is not None:
                    raise Exception("GH2 solution blocked: {} {}".format(sol.Phase, get2("gpuFaultMessage")))
            inputs[2].Set(System.Array[System.Boolean]([False])); inputs[3].Set(System.Array[System.Boolean]([False])); inputs[4].Set(System.Array[System.Boolean]([True])); solve()
            if int(get2("iteration")) != 0 or get2("snapshot") is None: raise Exception("GH2 reset failed")
            item["gh2_resolved_max"] = int(get2("maxIterations"))
            inputs[4].Set(System.Array[System.Boolean]([False])); inputs[3].Set(System.Array[System.Boolean]([True]))
            gh2_steps = []
            for _ in range(4): solve(); gh2_steps.append(int(get2("iteration")))
            item["gh2_steps"] = gh2_steps
            if name == "legacy_token_2" and gh2_steps == [1, 2, 2, 2]:
                # Exercise a token edit while paused at Max, followed by an
                # explicit Max edit while paused after lowering the token.
                gh2iterations = next(o for o in new.Objects.PrimaryAndSecondary if o.GetType().FullName == "Nuclei4.GH2.Gh2Iterations")
                token_input = list(gh2iterations.Parameters.Inputs)[0]
                def set_token(value):
                    token_input.Set(System.Array[System.Int32]([value])); token_input.Expire(); gh2iterations.Expire()
                inputs[3].Set(System.Array[System.Boolean]([False])); inputs[6].Set(System.Array[System.Boolean]([True]))
                set_token(4); solve()
                raised = [int(get2("iteration")), int(get2("maxIterations"))]
                inputs[6].Set(System.Array[System.Boolean]([False])); inputs[3].Set(System.Array[System.Boolean]([True])); solve()
                resumed_token = [int(get2("iteration")), int(get2("maxIterations"))]
                inputs[3].Set(System.Array[System.Boolean]([False])); inputs[6].Set(System.Array[System.Boolean]([True]))
                set_token(1); solve()
                lowered = [int(get2("iteration")), int(get2("maxIterations"))]
                inputs[5].Set(System.Array[System.Int32]([5])); solve()
                explicit_paused = [int(get2("iteration")), int(get2("maxIterations"))]
                inputs[6].Set(System.Array[System.Boolean]([False])); inputs[3].Set(System.Array[System.Boolean]([True])); solve()
                resumed_explicit = [int(get2("iteration")), int(get2("maxIterations"))]
                item["dynamic_edit"] = {"raised_token_paused": raised, "resumed_token": resumed_token,
                    "lowered_token_paused": lowered, "explicit_max_paused": explicit_paused,
                    "resumed_explicit": resumed_explicit}
                if (raised, resumed_token, lowered, explicit_paused, resumed_explicit) != ([2,4], [3,4], [3,1], [3,5], [4,5]):
                    item["dynamic_edit_mismatch"] = True
            expected = 100000 if reference_token is None else max(0, reference_token)
            item["expected_max"] = expected
            item["expected_steps"] = [min(i, expected) for i in range(1, 5)]
            if item["gh1_resolved_max"] != expected or gh1_steps != item["expected_steps"]:
                item["status"] = "blocked"
                item["reason"] = "GH1 reference did not realize the requested limit/step sequence; inspect reset and engine diagnostics"
            else:
                item["status"] = "pass" if (item["gh2_resolved_max"] == expected and gh2_steps == item["expected_steps"]) else "mismatch"
                if item.get("dynamic_edit_mismatch"): item["status"] = "mismatch"
        except:
            item["reason"] = traceback.format_exc()
        finally:
            if new is not None:
                try: new.Close()
                except: item["gh2_cleanup_error"] = traceback.format_exc()
            if loader is not None:
                try: loader.Close()
                except: item["loader_cleanup_error"] = traceback.format_exc()
            if old is not None:
                try:
                    if added: Grasshopper.Instances.DocumentServer.RemoveDocument(old)
                    old.Dispose()
                except: item["gh1_cleanup_error"] = traceback.format_exc()
    # A native GH2 component has no migration rule involved. Check an empty
    # Max/input-token default resolves to 100000 on a nonempty tiny fixture.
    native = {"name": "native_gh2_no_max_or_token", "status": "blocked"}
    result["cases"].append(native)
    native_doc = None
    try:
        System.IO.File.WriteAllText(os.path.join(root, "progress.txt"), "native GH2 default fixture")
        assembly = next(a for a in System.AppDomain.CurrentDomain.GetAssemblies() if a.GetName().Name == "Nuclei4.GH2")
        parts = [System.Activator.CreateInstance(assembly.GetType("Nuclei4.GH2." + name))
                 for name in ("ConstructVoxels", "SlimeParticleGroup", "SolverGpu")]
        native_doc = Document.NewInertDocument()
        for i, part in enumerate(parts):
            if not native_doc.Objects.Add(part, PointF(i * 200, 200)): raise Exception("native object add failed")
        voxel, group, solver = parts
        vi, gi, si = [list(part.Parameters.Inputs) for part in parts]
        vo, go, so = [list(part.Parameters.Outputs) for part in parts]
        vi[1].Set(System.Array[System.Int32]([16])); vi[2].Set(System.Array[System.Int32]([16]))
        gi[1].Set(System.Array[Point3d]([Point3d(4.5,4.5,0.5), Point3d(10.5,10.5,0.5)]))
        for source, target in ((vo[0],gi[0]), (vo[0],si[0]), (go[0],si[1])):
            if not Connections.Connect(source, target, None): raise Exception("native connection failed")
        native["max_before"] = max_state(si[5]); native["settings_before"] = max_state(si[7])
        def native_field(name): return solver.GetType().GetField(name, flags).GetValue(solver)
        def native_solve():
            for index in (2,3,4,5,6): si[index].Expire()
            solver.Expire(); sol = native_doc.Solution.StartWait(CancellationTokenSource(), SolutionMode.Regular)
            if str(sol.Phase) != "Completed" or native_field("gpuFaultMessage") is not None: raise Exception("native solve failed")
        si[2].Set(System.Array[System.Boolean]([False])); si[3].Set(System.Array[System.Boolean]([False])); si[4].Set(System.Array[System.Boolean]([True])); native_solve()
        if int(native_field("iteration")) != 0 or native_field("snapshot") is None: raise Exception("native reset failed")
        native["resolved_max"] = int(native_field("maxIterations")); native["steps"] = []
        si[4].Set(System.Array[System.Boolean]([False])); si[3].Set(System.Array[System.Boolean]([True]))
        for _ in range(4): native_solve(); native["steps"].append(int(native_field("iteration")))
        native["status"] = "pass" if (not native["max_before"]["sources"] and not native["max_before"]["persistent"]
                          and not native["settings_before"]["sources"] and not native["settings_before"]["persistent"]
                          and native["resolved_max"] == 100000 and native["steps"] == [1,2,3,4]) else "mismatch"
    except:
        native["reason"] = traceback.format_exc()
    finally:
        if native_doc is not None:
            try: native_doc.Close()
            except: native["cleanup_error"] = traceback.format_exc()

    # Observe a pre-fix disposable GHZ without modifying/resaving it. Explicit
    # Max 100000 might be user intent, so this is not scored as a regression.
    old_path = System.Environment.GetEnvironmentVariable("NUCLEI_LIMIT_OLD_GHZ") or os.path.join(
        os.path.dirname(root), "iteration-limit-b9f46a9467a14ae6aa772fbd36cd1e02", "legacy_token_2.ghz")
    compatibility = {"name": "pre_fix_ghz_observation", "status": "unrun", "path": old_path}
    result["compatibility_observation"] = compatibility
    old_doc = old_loader = None
    if System.IO.File.Exists(old_path):
        try:
            System.IO.File.WriteAllText(os.path.join(root, "progress.txt"), "observing pre-fix GHZ")
            sha = System.Security.Cryptography.SHA256.Create()
            try: compatibility["before_sha256"] = "".join(format(int(x), "02X") for x in sha.ComputeHash(System.IO.File.ReadAllBytes(old_path)))
            finally: sha.Dispose()
            old_copy = os.path.join(root, "pre-fix-observation-copy.ghz")
            System.IO.File.Copy(old_path, old_copy, False)
            compatibility["working_copy"] = old_copy
            prior = list(Document.AllDocuments); old_loader = Document.NewInertDocument()
            if not DocumentIO(old_loader, False, False, True, False).Open(old_copy, System.Array[Document]([]), None): raise Exception("old disposable GHZ did not open")
            found = [d for d in Document.AllDocuments if not any(System.Object.ReferenceEquals(d,x) for x in prior)
                     and d.File is not None and str(d.File.Path) == old_copy]
            if len(found) != 1: raise Exception("old GHZ document is ambiguous")
            old_doc = found[0]
            old_solver = next(o for o in old_doc.Objects.PrimaryAndSecondary if o.GetType().FullName == "Nuclei4.GH2.SolverGpu")
            old_inputs = list(old_solver.Parameters.Inputs)
            compatibility["saved_max"] = max_state(old_inputs[5])
            compatibility["saved_settings_sources"] = [str(x) for x in old_inputs[7].Inputs]
            old_iterations = next(o for o in old_doc.Objects.PrimaryAndSecondary if o.GetType().FullName == "Nuclei4.GH2.Gh2Iterations")
            compatibility["saved_iterations"] = max_state(list(old_iterations.Parameters.Inputs)[0])
            def old_field(name): return old_solver.GetType().GetField(name, flags).GetValue(old_solver)
            def old_solve():
                for index in (2,3,4,5,6): old_inputs[index].Expire()
                old_solver.Expire(); sol = old_doc.Solution.StartWait(CancellationTokenSource(), SolutionMode.Regular)
                if str(sol.Phase) != "Completed" or old_field("gpuFaultMessage") is not None: raise Exception("old GHZ solve failed")
            old_inputs[2].Set(System.Array[System.Boolean]([False])); old_inputs[3].Set(System.Array[System.Boolean]([False])); old_inputs[4].Set(System.Array[System.Boolean]([True])); old_solve()
            compatibility["resolved_max"] = int(old_field("maxIterations")); compatibility["steps"] = []
            old_inputs[4].Set(System.Array[System.Boolean]([False])); old_inputs[3].Set(System.Array[System.Boolean]([True]))
            for _ in range(3): old_solve(); compatibility["steps"].append(int(old_field("iteration")))
            compatibility["status"] = "observed"
        except:
            compatibility["status"] = "blocked"; compatibility["reason"] = traceback.format_exc()
        finally:
            if old_doc is not None:
                try: old_doc.Close()
                except: compatibility["cleanup_error"] = traceback.format_exc()
            if old_loader is not None:
                try: old_loader.Close()
                except: compatibility["loader_cleanup_error"] = traceback.format_exc()
            sha = System.Security.Cryptography.SHA256.Create()
            try: compatibility["after_sha256"] = "".join(format(int(x), "02X") for x in sha.ComputeHash(System.IO.File.ReadAllBytes(old_path)))
            finally: sha.Dispose()
            if compatibility.get("before_sha256") != compatibility.get("after_sha256"):
                compatibility["status"] = "blocked"; compatibility["reason"] = "pre-fix file bytes changed"
    result["status"] = "blocked" if any(x["status"] == "blocked" for x in result["cases"]) else "mismatch" if any(x["status"] == "mismatch" for x in result["cases"]) else "pass"
except:
    result["reason"] = traceback.format_exc()
System.IO.File.WriteAllText(os.path.join(root, "limit-result.json"), json.dumps(result, sort_keys=True))
