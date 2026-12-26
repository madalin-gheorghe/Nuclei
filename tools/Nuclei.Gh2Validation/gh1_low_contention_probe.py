"""Create a disposable GH1 tiny fixture and report reset diagnostics in Rhino."""
import clr
import System
import traceback
import json
import os
import sys
sys.path.insert(0, os.path.dirname(__file__))
import capture_packing
from System.Reflection import BindingFlags

lines = []
doc = None
fixture = System.Environment.GetEnvironmentVariable("NUCLEI_PARITY_FIXTURE") or "tiny"
size, expected_particles = 160, 1000
repeats = int(System.Environment.GetEnvironmentVariable("NUCLEI_PARITY_REPEATS") or "3")
try:
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Types import GH_Integer, GH_Boolean, GH_Point, GH_String, GH_Number
    from Rhino.Geometry import Point3d
    server = Grasshopper.Instances.ComponentServer
    ids = ["a3940a4d-9015-411c-9ffa-e38ecc90d394",
           "24ede5e7-2957-4f98-8f83-80c6f5dfd31f",
           "e794ab27-6d27-4107-929f-b88e16209976"]
    objects = [server.EmitObject(System.Guid(x)) for x in ids]
    if any(x is None for x in objects):
        raise Exception("Required GH1 components absent")
    voxel, group, solver = objects
    for obj in objects:
        a = obj.GetType().Assembly
        lines.append("ASSEMBLY={} LOCATION={} MVID={}".format(a.FullName, a.Location, a.ManifestModule.ModuleVersionId))
    doc = GH_Document()
    for obj in objects:
        doc.AddObject(obj, False)
    for index in (1, 2):
        voxel.Params.Input[index].PersistentData.Clear()
        voxel.Params.Input[index].PersistentData.Append(GH_Integer(size))
    group.Params.Input[0].AddSource(voxel.Params.Output[0])
    # 32 columns of centers 5 voxels apart; the last row contains 8 points.
    for i in range(1000):
        group.Params.Input[1].PersistentData.Append(GH_Point(Point3d(2.5 + 5 * (i % 32), 2.5 + 5 * (i // 32), 0.5)))
    for index, value in ((3, 0.1), (4, 1.0), (8, 0.0)):
        group.Params.Input[index].PersistentData.Clear()
        group.Params.Input[index].PersistentData.Append(GH_Number(value))
    solver.Params.Input[0].SetPersistentData(GH_Boolean(True))
    solver.Params.Input[1].AddSource(voxel.Params.Output[0])
    solver.Params.Input[2].AddSource(group.Params.Output[0])
    solver.Params.Input[3].PersistentData.Clear()
    solver.Params.Input[3].PersistentData.Append(GH_String("WrapSettings True"))
    solver.Params.Input[3].PersistentData.Append(GH_String("VoxelSettingsSlime 0 0 0 1"))
    Grasshopper.Instances.DocumentServer.AddDocument(doc)
    doc.Enabled = True
    doc.NewSolution(True)
    flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public
    typ = solver.GetType()
    for name in ("iteration", "gpuFaultMessage", "gpuStatus", "particles", "voxels"):
        field = typ.GetField(name, flags)
        value = field.GetValue(solver) if field else None
        lines.append("{}={} TYPE={}".format(name, value, value.GetType().FullName if value is not None else "null"))
    for obj in objects:
        lines.append("{} MESSAGE={} ERRORS={}".format(obj.GetType().Name, obj.Message,
                     " | ".join(str(x) for x in obj.RuntimeMessages(Grasshopper.Kernel.GH_RuntimeMessageLevel.Error))))
    lines.append("GROUP_OUTPUT=" + repr([str(x) for x in group.Params.Output[0].VolatileData.AllData(True)]))
    lines.append("SOLVER_GROUP_INPUT=" + repr([str(x) for x in solver.Params.Input[2].VolatileData.AllData(True)]))
    lines.append("RESET_INPUT=" + repr([str(x) for x in solver.Params.Input[0].VolatileData.AllData(True)]))
    if len(list(solver.Params.Input[2].VolatileData.AllData(True))) != 1:
        raise Exception("fixture requires exactly one particle group")
    if typ.GetField("gpuFaultMessage", flags).GetValue(solver) is not None:
        raise Exception("GPU reset failed")
    output_root = System.Environment.GetEnvironmentVariable("NUCLEI_PARITY_RUN_ROOT") or System.IO.Path.Combine(System.Environment.GetEnvironmentVariable("NUCLEI_REPO_ROOT") or r"C:\Nuclei", "development/gh2-validation/scratch")
    out = os.path.join(output_root, "gh1-tiny-" + str(System.Guid.NewGuid()))
    os.makedirs(out)
    def field(name):
        return typ.GetField(name, flags).GetValue(solver)
    def capture_packed(repeat):
        # GH1 does not retain its input snapshot. Reconstruct it immediately
        # after reset using the same snapshot method and original input objects.
        snapshot_type = typ.Assembly.GetType("Nuclei4.SolverGpuInputSnapshot")
        methods = [m for m in snapshot_type.GetMethods(BindingFlags.Public | BindingFlags.Static)
                   if m.Name == "Capture" and len(m.GetParameters()) == 3
                   and m.GetParameters()[0].ParameterType.FullName == "Nuclei4.VoxelField"]
        if len(methods) != 1:
            raise Exception("GH1 snapshot Capture overload unavailable")
        snapshot = methods[0].Invoke(None, System.Array[object]([
            field("inputVoxelReference"), field("particleGroupReferences"), True]))
        capture_packing.write(snapshot, os.path.join(out, "repeat{}-packing.json".format(repeat)), "GH1 reconstructed after reset")
    def capture(repeat, expected):
        before = int(field("iteration"))
        if before != expected:
            raise Exception("expected iteration {}, got {}".format(expected, before))
        typ.GetMethod("SynchronizeParticleOutputOnDemand", flags).Invoke(solver, None)
        typ.GetMethod("SynchronizeVoxelOutputOnDemand", flags).Invoke(solver, None)
        particles, vf = field("particles"), field("voxels")
        getter = vf.GetType().GetMethod("GetScalarValue", flags)
        walkable = vf.GetType().GetMethod("IsSolverWalkableFlatIndex", flags)
        points = []
        for particle in particles:
            plane = particle.PPlane
            points.append({"position": [plane.Origin.X, plane.Origin.Y, plane.Origin.Z],
                           "direction": [plane.XAxis.X, plane.XAxis.Y, plane.XAxis.Z],
                           "plane_y": [plane.YAxis.X, plane.YAxis.Y, plane.YAxis.Z]})
        density = [float(getter.Invoke(vf, System.Array[object]([System.Int32(7), System.Int32(i)]))) for i in range(size * size)]
        mask = [bool(walkable.Invoke(vf, System.Array[object]([System.Int32(i)]))) for i in range(size * size)]
        if int(field("iteration")) != before or len(points) != expected_particles or not all(mask):
            raise Exception("capture changed iteration or fixture shape/mask")
        settings = field("latestSolverSettings")
        settings_dump = {f.Name: str(f.GetValue(settings)) for f in settings.GetType().GetFields()}
        data = {"dimensions": [size,size,1], "active_mask": mask, "density": density,
                "particle_count": len(points), "iteration": before, "particles": points,
                "wrap": bool(settings.GetType().GetField("WrapBoundaries").GetValue(settings)), "settings": settings_dump,
                "origin": [0,0,0], "voxel_size": 1, "repeat": repeat}
        if not data["wrap"]:
            raise Exception("wrap setting not resolved")
        path = os.path.join(out, "repeat{}-iteration{}.json".format(repeat, expected))
        with open(path, "w") as stream:
            json.dump(data, stream, allow_nan=False, sort_keys=True)
        lines.append("CAPTURE=" + path)
    capture_packed(1)
    capture(1, 0)
    def set_reset(value):
        solver.Params.Input[0].PersistentData.Clear()
        solver.Params.Input[0].PersistentData.Append(GH_Boolean(value))
        solver.Params.Input[0].ExpireSolution(False)
    for repeat in range(1, repeats + 1):
        if repeat > 1:
            set_reset(True)
            solver.ExpireSolution(False)
            doc.NewSolution(False)
            capture_packed(repeat)
            capture(repeat, 0)
        set_reset(False)
        for iteration in range(1, 11):
            solver.ExpireSolution(False)
            doc.NewSolution(False)
            engine = field("fullSolverEngine")
            lines.append("STEP_REQUEST={} ACTUAL={} MESSAGE={} ENGINE={} RESET_DATA={}".format(
                iteration, field("iteration"), solver.Message,
                engine.GetHashCode() if engine is not None else "null", solver.Params.Input[0].VolatileData))
            lines.append("INPUTS=" + " | ".join(str(p.VolatileData.AllData(True)) for p in solver.Params.Input))
            lines.append("GROUP_COUNT={} COUNTS={} KINDS={}".format(field("particleGroupCount"),
                         list(field("particleGroupParticleCounts")), list(field("particleGroupAntKinds"))))
            if field("gpuFaultMessage") is not None:
                raise Exception("GPU fault at iteration {}: {}".format(iteration, field("gpuFaultMessage")))
            if iteration in (1, 2, 3, 10):
                capture(repeat, iteration)
    if System.Environment.GetEnvironmentVariable("NUCLEI_PARITY_BENCHMARK") == "1":
        benchmark = {"status": "blocked", "configuration": "solver only; no preview or extraction", "runs": []}
        try:
            for repeat in range(3):
                set_reset(True); solver.ExpireSolution(False); doc.NewSolution(False); set_reset(False)
                for _ in range(20): solver.ExpireSolution(False); doc.NewSolution(False)
                engine = field("fullSolverEngine")
                begin = engine.GetType().GetMethod("BeginGpuTimestampBatch", flags)
                end = engine.GetType().GetMethod("EndGpuTimestampBatch", flags)
                resolve = engine.GetType().GetMethod("ResolveGpuTimestampBatchMilliseconds", flags)
                context = engine.GetType().GetField("context", flags).GetValue(engine)
                cpu, gpu = [], []
                for _ in range(20):
                    begin.Invoke(engine, None)
                    clock = System.Diagnostics.Stopwatch.StartNew()
                    solver.ExpireSolution(False); doc.NewSolution(False)
                    clock.Stop(); end.Invoke(engine, None)
                    context.Flush()
                    deadline = System.DateTime.UtcNow.AddSeconds(5)
                    while True:
                        try:
                            elapsed_gpu = float(resolve.Invoke(engine, None)); break
                        except System.Reflection.TargetInvocationException as error:
                            if "not ready" not in str(error.InnerException) or System.DateTime.UtcNow >= deadline: raise
                            System.Threading.Thread.Sleep(1)
                    cpu.append(clock.Elapsed.TotalMilliseconds); gpu.append(elapsed_gpu)
                benchmark["runs"].append({"cpu_ms": cpu, "gpu_ms": gpu, "iteration": int(field("iteration"))})
            benchmark["status"] = "captured"
        except Exception as error:
            benchmark["reason"] = traceback.format_exc() + " INNER=" + str(getattr(error, "InnerException", None))
        with open(os.path.join(output_root, "gh1-benchmark.json"), "w") as stream: json.dump(benchmark, stream)
    lines.append("GH1_TINY_CAPTURES=PASS")
    for assembly in System.AppDomain.CurrentDomain.GetAssemblies():
        if assembly.GetName().Name in ("Nuclei4", "Nuclei4.Gpu.D3D11", "Grasshopper"):
            lines.append("LOADED={} LOCATION={} MVID={}".format(
                assembly.GetName().Name, assembly.Location, assembly.ManifestModule.ModuleVersionId))
except:
    lines.append("ERROR=" + traceback.format_exc())
finally:
    if doc is not None:
        Grasshopper.Instances.DocumentServer.RemoveDocument(doc)
        doc.Dispose()
result_path = System.Environment.GetEnvironmentVariable("NUCLEI_GH1_RESULT") or System.IO.Path.Combine(System.Environment.GetEnvironmentVariable("NUCLEI_REPO_ROOT") or r"C:\Nuclei", "development/gh2-validation/scratch/tiny-gh1-probe-20261201/fixture-reset.log")
System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(result_path)))
System.IO.File.WriteAllLines(result_path, System.Array[System.String](lines))
