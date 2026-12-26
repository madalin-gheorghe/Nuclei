"""Bounded nonempty GH2 lifecycle checks in two disposable inert documents."""
import clr
import os
import System
import traceback
from System.Reflection import BindingFlags

lines = []
cases = []
flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public
try:
    clr.AddReference("Grasshopper2")
    from Grasshopper2.Doc import Document, DocumentIO, FileContents, SolutionMode
    from Grasshopper2.Parameters import Connections
    from System.Threading import CancellationTokenSource
    from Rhino.Geometry import Point3d
    from Eto.Drawing import PointF
    assembly = next(a for a in System.AppDomain.CurrentDomain.GetAssemblies() if a.GetName().Name == "Nuclei4.GH2")
    def values(param, value):
        param.Set(System.Array[System.Boolean]([value]))
        param.Expire()
    def field(case, name):
        solver = case["solver"]
        return solver.GetType().GetField(name, flags).GetValue(solver)
    def solve(case, label):
        case["solver"].Expire()
        solution = case["doc"].Solution.StartWait(CancellationTokenSource(), SolutionMode.Regular)
        fault = field(case, "gpuFaultMessage")
        if str(solution.Phase) != "Completed" or fault is not None:
            raise Exception("{} failed: {} {}".format(label, solution.Phase, fault))
        return int(field(case, "iteration"))
    def expect(actual, expected, label):
        lines.append("{} actual={} expected={}".format(label, actual, expected))
        if actual != expected:
            raise Exception(label + " assertion failed")
    def make_case(label):
        parts = [System.Activator.CreateInstance(assembly.GetType("Nuclei4.GH2." + name))
                 for name in ("ConstructVoxels", "SlimeParticleGroup", "SolverGpu")]
        voxel, group, solver = parts
        doc = Document.NewInertDocument()
        case = {"doc": doc, "parts": parts, "solver": solver, "label": label}
        cases.append(case)
        for i, part in enumerate(parts):
            if not doc.Objects.Add(part, PointF(i * 200, 200)):
                raise Exception("could not add fixture object")
        vi, gi, si = [list(part.Parameters.Inputs) for part in parts]
        vo, go, so = [list(part.Parameters.Outputs) for part in parts]
        vi[1].Set(System.Array[System.Int32]([16])); vi[2].Set(System.Array[System.Int32]([16]))
        gi[1].Set(System.Array[Point3d]([Point3d(4.5, 4.5, 0.5), Point3d(10.5, 10.5, 0.5)]))
        si[2].Set(System.Array[System.Boolean]([False])); si[3].Set(System.Array[System.Boolean]([False]))
        si[4].Set(System.Array[System.Boolean]([True])); si[5].Set(System.Array[System.Int32]([5]))
        si[6].Set(System.Array[System.Boolean]([False])); si[7].Set(System.Array[System.String](["WrapSettings True"]))
        for source, target in ((vo[0], gi[0]), (vo[0], si[0]), (go[0], si[1])):
            if not Connections.Connect(source, target, None):
                raise Exception("fixture connection failed")
        if label == "B":
            particle_preview = System.Activator.CreateInstance(assembly.GetType("Nuclei4.GH2.Gh2ParticlePreviewComponent"))
            voxel_preview = System.Activator.CreateInstance(assembly.GetType("Nuclei4.GH2.Gh2VoxelPreviewComponent"))
            for i, preview in enumerate((particle_preview, voxel_preview)):
                if not doc.Objects.Add(preview, PointF(650, 200 + i * 200)):
                    raise Exception("could not add preview")
                parts.append(preview)
            list(voxel_preview.Parameters.Inputs)[1].Set(System.Array[System.Int32]([7]))
            if not Connections.Connect(so[1], list(particle_preview.Parameters.Inputs)[0], None):
                raise Exception("particle preview connection failed")
            if not Connections.Connect(so[0], list(voxel_preview.Parameters.Inputs)[0], None):
                raise Exception("voxel preview connection failed")
        case["inputs"] = si
        expect(solve(case, label + " reset"), 0, label + " reset")
        if field(case, "engine") is None:
            raise Exception(label + " did not create an engine")
        values(si[4], False)
        return case
    a, b = make_case("A"), make_case("B")
    if System.Object.ReferenceEquals(field(a, "engine"), field(b, "engine")):
        raise Exception("documents share an engine")
    values(a["inputs"][3], True)
    expect(solve(a, "A step"), 1, "A step")
    expect(field(b, "iteration"), 0, "B remains at reset")
    values(a["inputs"][3], False)
    expect(solve(a, "A idle"), 1, "A idle")
    values(a["inputs"][2], True)
    values(a["inputs"][6], True)
    expect(solve(a, "A paused run"), 1, "A paused run")
    values(a["inputs"][2], False)
    values(a["inputs"][6], False)
    values(b["inputs"][3], True)
    expect(solve(b, "B step"), 1, "B step")
    expect(field(a, "iteration"), 1, "A remains idle")
    for i in range(2, 6):
        expect(solve(b, "B step"), i, "B step " + str(i))
    expect(solve(b, "B maximum"), 5, "B maximum")
    expect(field(b, "particleGpuPreviewEnabled"), True, "B visible particle preview enabled")
    expect(field(b, "lastParticleSyncIteration"), 0, "B preview-only particle readback avoided")
    expect(field(b, "lastVoxelSyncIteration"), 0, "B preview-only voxel readback avoided")
    before = int(field(b, "iteration"))
    b["solver"].GetType().GetMethod("SynchronizeVoxelOutputOnDemand", flags).Invoke(b["solver"], None)
    engine, settings, snapshot = field(b, "engine"), field(b, "settings"), field(b, "snapshot")
    engine.GetType().GetMethod("SynchronizeParticleOutput").Invoke(engine, System.Array[object]([settings, System.Int32(before - 1)]))
    member = snapshot.GetType().GetProperty("Particles", flags)
    particles = member.GetValue(snapshot) if member else snapshot.GetType().GetField("Particles", flags).GetValue(snapshot)
    expect(len(list(particles)), 2, "B paused particle extraction count")
    voxel_field = field(b, "outputField")
    getter = voxel_field.GetType().GetMethod("GetScalarValue", flags)
    density = [float(getter.Invoke(voxel_field, System.Array[object]([System.Int32(7), System.Int32(i)]))) for i in range(256)]
    if not all(not System.Double.IsNaN(v) and not System.Double.IsInfinity(v) for v in density) or not any(v != 0 for v in density):
        raise Exception("B paused density extraction is empty or nonfinite")
    expect(field(b, "iteration"), before, "B paused extraction iteration")
    values(b["inputs"][3], False)
    expect(solve(b, "B before save"), 5, "B before save")
    archive_path = os.path.join(System.Environment.GetEnvironmentVariable("NUCLEI_LIFECYCLE_RUN_ROOT"), "lifecycle-working-copy.ghz")
    if not DocumentIO(b["doc"], False, False, True, False).Save(archive_path, FileContents.Small):
        raise Exception("could not save task-owned lifecycle document")
    values(a["inputs"][2], True)
    values(a["inputs"][4], True)
    expect(solve(a, "A reset during run"), 0, "A reset during run")
    values(a["inputs"][2], False)
    values(a["inputs"][4], False)
    expect(solve(a, "A idle after reset"), 0, "A idle after reset")
    expect(field(b, "iteration"), 5, "B unaffected by A reset")
    before_cancel = int(field(a, "iteration"))
    cancel = CancellationTokenSource()
    cancel.Cancel()
    try:
        a["solver"].Expire()
        cancelled = a["doc"].Solution.StartWait(cancel, SolutionMode.Regular)
        lines.append("A cancelled phase=" + str(cancelled.Phase))
        if str(cancelled.Phase).lower() not in ("cancelled", "canceled"):
            raise Exception("cancelled request did not report cancellation")
    except System.OperationCanceledException:
        lines.append("A cancelled via OperationCanceledException")
    expect(field(a, "iteration"), before_cancel, "A cancellation iteration")
    expect(solve(a, "A after cancellation"), before_cancel, "A after cancellation")
    gate = a["solver"].GetType().GetField("GpuContextGate", BindingFlags.Static | BindingFlags.NonPublic).GetValue(None)
    values(a["inputs"][3], True)
    gate.Wait()
    queued_cancel = CancellationTokenSource()
    queued_cancel.CancelAfter(150)
    try:
        a["solver"].Expire()
        cancelled = a["doc"].Solution.StartWait(queued_cancel, SolutionMode.Regular)
        lines.append("A queued cancellation phase=" + str(cancelled.Phase))
        if str(cancelled.Phase).lower() not in ("cancelled", "canceled"):
            raise Exception("GPU-gate cancellation did not report cancellation")
    except System.OperationCanceledException:
        lines.append("A queued cancellation via OperationCanceledException")
    finally:
        gate.Release()
    expect(gate.CurrentCount, 1, "GPU gate released after cancellation")
    expect(field(a, "iteration"), before_cancel, "A queued cancellation iteration")
    values(a["inputs"][3], False)
    expect(solve(a, "A after queued cancellation"), before_cancel, "A after queued cancellation")
    values(a["inputs"][3], True)
    expect(solve(a, "A before input edit"), 1, "A before input edit")
    values(a["inputs"][3], False)
    engine_before_edit = field(a, "engine")
    group_inputs = list(a["parts"][1].Parameters.Inputs)
    group_inputs[3].Set(System.Array[System.Double]([0.75]))
    group_inputs[3].Expire()
    a["parts"][1].Expire()
    expect(solve(a, "A changed input"), 0, "A changed input resets session")
    if field(a, "engine") is None:
        raise Exception("A input edit lost its engine")
    expect(System.Object.ReferenceEquals(engine_before_edit, field(a, "engine")), False, "A input edit replaced engine")
    for part in reversed(a["parts"]):
        a["doc"].Objects.Remove(part)
    expect(field(a, "engine") is None, True, "A engine disposed on removal")
    a["doc"].Close()
    cases.remove(a)
    expect(field(b, "iteration"), 5, "B unaffected by A removal")
    b["doc"].Close()
    expect(field(b, "engine") is None, True, "B engine disposed on close")
    cases.remove(b)
    loader = Document.NewInertDocument()
    before_documents = list(Document.AllDocuments)
    if not DocumentIO(loader, False, False, True, False).Open(archive_path, System.Array[Document]([]), None):
        raise Exception("could not reopen task-owned lifecycle document")
    reopened = [d for d in Document.AllDocuments if d not in before_documents and d.File is not None and str(d.File.Path) == archive_path]
    if len(reopened) != 1:
        raise Exception("could not uniquely identify reopened lifecycle document")
    opened_doc = reopened[0]
    opened_objects = list(opened_doc.Objects.PrimaryAndSecondary)
    reopened_solvers = [o for o in opened_objects if o.GetType().Name == "SolverGpu"]
    if len(reopened_solvers) != 1:
        raise Exception("reopened lifecycle document lacks one solver")
    reopened_solver = reopened_solvers[0]
    c = {"doc": opened_doc, "parts": opened_objects, "solver": reopened_solver, "label": "reopened"}
    cases.append(c)
    expect(solve(c, "reopened reset"), 0, "reopened reset")
    ci = list(reopened_solver.Parameters.Inputs)
    values(ci[3], True)
    expect(solve(c, "reopened step"), 1, "reopened step")
    opened_doc.Close()
    expect(field(c, "engine") is None, True, "reopened engine disposed on close")
    cases.remove(c)
    loader.Close()
    lines.append("GH2_LIFECYCLE_BOUNDED=PASS")
except:
    lines.append("ERROR=" + traceback.format_exc())
finally:
    for case in cases:
        try:
            case["doc"].Close()
        except:
            lines.append("CLEANUP_ERROR=" + traceback.format_exc())
path = System.Environment.GetEnvironmentVariable("NUCLEI_GH2_LIFECYCLE_RESULT") or System.IO.Path.Combine(System.Environment.GetEnvironmentVariable("NUCLEI_REPO_ROOT") or r"C:\Nuclei", "development/gh2-validation/scratch/gh2-lifecycle.log")
System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path)))
System.IO.File.WriteAllLines(path, System.Array[System.String](lines))
