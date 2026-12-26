"""Run a disposable GH2 tiny fixture in the selected Rhino process."""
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
    clr.AddReference("Grasshopper2")
    from Grasshopper2.Doc import Document, SolutionMode
    from Grasshopper2.Parameters import Connections
    from System.Threading import CancellationTokenSource
    from Rhino.Geometry import Point3d
    from Eto.Drawing import PointF
    assembly = next(a for a in System.AppDomain.CurrentDomain.GetAssemblies() if a.GetName().Name == "Nuclei4.GH2")
    components = [System.Activator.CreateInstance(assembly.GetType("Nuclei4.GH2." + name))
                  for name in ("ConstructVoxels", "SlimeParticleGroup", "SolverGpu")]
    voxel, group, solver = components
    doc = Document.NewInertDocument()
    for i, component in enumerate(components):
        if not doc.Objects.Add(component, PointF(i * 200, 200)):
            raise Exception("failed to add fixture component")
    vi, gi, si = [list(c.Parameters.Inputs) for c in components]
    vo, go, so = [list(c.Parameters.Outputs) for c in components]
    vi[1].Set(System.Array[System.Int32]([size]))
    vi[2].Set(System.Array[System.Int32]([size]))
    gi[1].Set(System.Array[Point3d]([Point3d(2.5 + 5 * (i % 32), 2.5 + 5 * (i // 32), 0.5) for i in range(1000)]))
    for index, value in ((3, 0.1), (4, 1.0), (8, 0.0)):
        gi[index].Set(System.Array[System.Double]([value]))
    si[2].Set(System.Array[System.Boolean]([False]))
    si[3].Set(System.Array[System.Boolean]([False]))
    si[4].Set(System.Array[System.Boolean]([True]))
    si[7].Set(System.Array[System.String](["WrapSettings True", "VoxelSettingsSlime 0 0 0 1"]))
    for source, target in ((vo[0], gi[0]), (vo[0], si[0]), (go[0], si[1])):
        if not Connections.Connect(source, target, None):
            raise Exception("fixture connection failed")
    sol = doc.Solution.StartWait(CancellationTokenSource(), SolutionMode.Regular)
    flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public
    typ = solver.GetType()
    for name in ("iteration", "gpuFaultMessage", "engine", "snapshot", "outputField", "settings"):
        field = typ.GetField(name, flags)
        value = field.GetValue(solver) if field else None
        lines.append("{}={} TYPE={}".format(name, value, value.GetType().FullName if value is not None else "null"))
    lines.append("PHASE=" + str(sol.Phase))
    for obj in components:
        lines.append("{} PHASE={} FAULT={}".format(obj.GetType().Name, obj.State.Phase, obj.State.FaultException))
    def field(name):
        return typ.GetField(name, flags).GetValue(solver)
    if str(sol.Phase) != "Completed" or field("gpuFaultMessage") is not None:
        raise Exception("GH2 reset did not complete successfully")
    output_root = System.Environment.GetEnvironmentVariable("NUCLEI_PARITY_RUN_ROOT") or System.IO.Path.Combine(System.Environment.GetEnvironmentVariable("NUCLEI_REPO_ROOT") or r"C:\Nuclei", "development/gh2-validation/scratch")
    out = os.path.join(output_root, "gh2-tiny-" + str(System.Guid.NewGuid()))
    os.makedirs(out)
    def capture(repeat, expected):
        before = int(field("iteration"))
        if before != expected:
            raise Exception("expected iteration {}, got {}".format(expected, before))
        typ.GetMethod("SynchronizeVoxelOutputOnDemand", flags).Invoke(solver, None)
        engine, settings, snap = field("engine"), field("settings"), field("snapshot")
        # GH1 treats reset's CPU particle state as already current. Match that
        # readback contract; a forced GPU round trip quantizes reset directions.
        if before > 0:
            engine.GetType().GetMethod("SynchronizeParticleOutput").Invoke(
                engine, System.Array[object]([settings, System.Int32(before - 1)]))
        member = snap.GetType().GetProperty("Particles", flags)
        particles = member.GetValue(snap) if member else snap.GetType().GetField("Particles", flags).GetValue(snap)
        vf = field("outputField")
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
        wrap = bool(settings.GetType().GetField("WrapBoundaries").GetValue(settings))
        if not wrap:
            raise Exception("wrap setting not resolved")
        settings_dump = {f.Name: str(f.GetValue(settings)) for f in settings.GetType().GetFields()}
        data = {"dimensions": [size,size,1], "active_mask": mask, "density": density,
                "particle_count": len(points), "iteration": before, "particles": points,
                "wrap": wrap, "settings": settings_dump, "origin": [0,0,0], "voxel_size": 1, "repeat": repeat}
        path = os.path.join(out, "repeat{}-iteration{}.json".format(repeat, expected))
        with open(path, "w") as stream:
            json.dump(data, stream, allow_nan=False, sort_keys=True)
        lines.append("CAPTURE=" + path)
    def solve(label):
        si[3].Expire()
        si[4].Expire()
        solver.Expire()
        result = doc.Solution.StartWait(CancellationTokenSource(), SolutionMode.Regular)
        if str(result.Phase) != "Completed" or field("gpuFaultMessage") is not None:
            raise Exception("{} failed: {} {}".format(label, result.Phase, field("gpuFaultMessage")))
    capture_packing.write(field("snapshot"), os.path.join(out, "repeat1-packing.json"), "GH2 retained reset snapshot")
    capture(1, 0)
    for repeat in range(1, repeats + 1):
        if repeat > 1:
            si[3].Set(System.Array[System.Boolean]([False]))
            si[4].Set(System.Array[System.Boolean]([True]))
            solve("reset")
            capture_packing.write(field("snapshot"), os.path.join(out, "repeat{}-packing.json".format(repeat)), "GH2 retained reset snapshot")
            capture(repeat, 0)
        si[4].Set(System.Array[System.Boolean]([False]))
        si[3].Set(System.Array[System.Boolean]([True]))
        for iteration in range(1, 11):
            solve("step " + str(iteration))
            if iteration in (1, 2, 3, 10):
                capture(repeat, iteration)
    if System.Environment.GetEnvironmentVariable("NUCLEI_PARITY_BENCHMARK") == "1":
        benchmark = {"status": "blocked", "configuration": "solver only; no preview or extraction", "runs": []}
        try:
            for repeat in range(3):
                si[3].Set(System.Array[System.Boolean]([False])); si[4].Set(System.Array[System.Boolean]([True])); solve("benchmark reset")
                si[4].Set(System.Array[System.Boolean]([False])); si[3].Set(System.Array[System.Boolean]([True]))
                for _ in range(20): solve("benchmark warmup")
                backend = field("engine")
                engine = backend.GetType().GetField("engine", flags).GetValue(backend)
                begin = engine.GetType().GetMethod("BeginGpuTimestampBatch", flags)
                end = engine.GetType().GetMethod("EndGpuTimestampBatch", flags)
                resolve = engine.GetType().GetMethod("ResolveGpuTimestampBatchMilliseconds", flags)
                context = engine.GetType().GetField("context", flags).GetValue(engine)
                cpu, gpu = [], []
                for _ in range(20):
                    begin.Invoke(engine, None)
                    clock = System.Diagnostics.Stopwatch.StartNew()
                    si[3].Expire(); si[4].Expire(); solver.Expire()
                    timed_result = doc.Solution.StartWait(CancellationTokenSource(), SolutionMode.Regular)
                    clock.Stop(); end.Invoke(engine, None)
                    if str(timed_result.Phase) != "Completed" or field("gpuFaultMessage") is not None:
                        raise Exception("benchmark step failed")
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
        with open(os.path.join(output_root, "gh2-benchmark.json"), "w") as stream: json.dump(benchmark, stream)
    lines.append("GH2_TINY_CAPTURES=PASS")
except:
    lines.append("ERROR=" + traceback.format_exc())
finally:
    if doc is not None:
        try:
            for component in reversed(components):
                doc.Objects.Remove(component)
        except:
            lines.append("DISPOSE_ERROR=" + traceback.format_exc())
result_path = System.Environment.GetEnvironmentVariable("NUCLEI_GH2_RESULT") or System.IO.Path.Combine(System.Environment.GetEnvironmentVariable("NUCLEI_REPO_ROOT") or r"C:\Nuclei", "development/gh2-validation/scratch/tiny-gh2-reset.log")
System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(result_path)))
System.IO.File.WriteAllLines(result_path, System.Array[System.String](lines))
