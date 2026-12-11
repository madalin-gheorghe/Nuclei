"""Capture task-owned GH1 preview-only offscreen diagnostic frames."""
import clr
import os
import System
import traceback
import json
from System.Reflection import BindingFlags

lines = []
doc = None
old_doc = None
try:
    import Rhino
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Types import GH_Integer, GH_Boolean, GH_Point, GH_String, GH_Number
    from Rhino.Geometry import BoundingBox, Point3d
    root = System.Environment.GetEnvironmentVariable("NUCLEI_PARITY_RUN_ROOT")
    depth = 16 if System.Environment.GetEnvironmentVariable("NUCLEI_PREVIEW_3D") == "1" else 1
    server = Grasshopper.Instances.ComponentServer
    ids = ("a3940a4d-9015-411c-9ffa-e38ecc90d394", "24ede5e7-2957-4f98-8f83-80c6f5dfd31f",
           "e794ab27-6d27-4107-929f-b88e16209976", "60649521-0784-4a2e-8dfa-27e4a04600ac",
           "fb2ea9fc-5963-4587-b09b-0422f61174db")
    parts = [server.EmitObject(System.Guid(i)) for i in ids]
    if any(p is None for p in parts): raise Exception("missing GH1 fixture or preview component")
    voxel, group, solver, particles, density = parts
    doc = GH_Document()
    for part in parts: doc.AddObject(part, False)
    for index in (1, 2):
        voxel.Params.Input[index].PersistentData.Clear(); voxel.Params.Input[index].PersistentData.Append(GH_Integer(16))
    voxel.Params.Input[3].PersistentData.Clear(); voxel.Params.Input[3].PersistentData.Append(GH_Integer(depth))
    group.Params.Input[0].AddSource(voxel.Params.Output[0])
    if depth > 1:
        group.Params.Input[3].PersistentData.Clear(); group.Params.Input[3].PersistentData.Append(GH_Number(0.3))
    for point in (Point3d(4.5, 4.5, 4.5 if depth > 1 else 0.5), Point3d(10.5, 10.5, 10.5 if depth > 1 else 0.5)):
        group.Params.Input[1].PersistentData.Append(GH_Point(point))
    solver.Params.Input[0].SetPersistentData(GH_Boolean(True))
    solver.Params.Input[1].AddSource(voxel.Params.Output[0]); solver.Params.Input[2].AddSource(group.Params.Output[0])
    solver.Params.Input[3].SetPersistentData(GH_String("WrapSettings True"))
    particles.Params.Input[0].AddSource(solver.Params.Output[0])
    density.Params.Input[0].AddSource(solver.Params.Output[1])
    density.Params.Input[1].PersistentData.Clear(); density.Params.Input[1].PersistentData.Append(GH_Integer(7))
    voxel.Hidden = True
    group.Hidden = True
    if hasattr(group.Params.Input[1], "Hidden"):
        group.Params.Input[1].Hidden = True
    Grasshopper.Instances.DocumentServer.AddDocument(doc)
    canvas = Grasshopper.Instances.ActiveCanvas
    if canvas is None: raise Exception("GH1 active canvas unavailable")
    old_doc = canvas.Document
    canvas.Document = doc
    doc.Enabled = True; doc.NewSolution(True)
    flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public
    def field(name): return solver.GetType().GetField(name, flags).GetValue(solver)
    solver.Params.Input[0].PersistentData.Clear(); solver.Params.Input[0].PersistentData.Append(GH_Boolean(False))
    solver.Params.Input[0].ExpireSolution(False)
    for _ in range(10):
        solver.ExpireSolution(False); doc.NewSolution(False)
    frame = int(field("iteration"))
    if frame != 10 or field("gpuFaultMessage") is not None: raise Exception("unexpected frame or GPU fault")
    solver.GetType().GetMethod("SynchronizeParticleOutputOnDemand", flags).Invoke(solver, None)
    solver.GetType().GetMethod("SynchronizeVoxelOutputOnDemand", flags).Invoke(solver, None)
    vf = field("voxels")
    getter = vf.GetType().GetMethod("GetScalarValue", flags)
    walkable = vf.GetType().GetMethod("IsSolverWalkableFlatIndex", flags)
    values = [{"position": [p.PPlane.Origin.X, p.PPlane.Origin.Y, p.PPlane.Origin.Z],
               "direction": [p.PPlane.XAxis.X, p.PPlane.XAxis.Y, p.PPlane.XAxis.Z],
               "plane_y": [p.PPlane.YAxis.X, p.PPlane.YAxis.Y, p.PPlane.YAxis.Z]} for p in field("particles")]
    data = {"dimensions": [16,16,depth], "active_mask": [bool(walkable.Invoke(vf, System.Array[object]([System.Int32(i)]))) for i in range(256 * depth)],
            "density": [float(getter.Invoke(vf, System.Array[object]([System.Int32(7), System.Int32(i)]))) for i in range(256 * depth)],
            "particle_count": len(values), "iteration": frame, "particles": values}
    with open(os.path.join(root, "gh1-preview-frame.json"), "w") as stream: json.dump(data, stream, allow_nan=False, sort_keys=True)
    if int(field("iteration")) != frame: raise Exception("preview readback changed iteration")
    view = Rhino.RhinoDoc.ActiveDoc.Views.Find("Top", False)
    if view is None: raise Exception("Top viewport unavailable")
    view.Size = System.Drawing.Size(800, 800)
    vp = view.ActiveViewport
    vp.ChangeToParallelProjection(True)
    vp.ZoomBoundingBox(BoundingBox(Point3d(0, 0, -0.5), Point3d(16, 16, depth - 0.5)))
    mode = Rhino.Display.DisplayModeDescription.FindByName("Shaded")
    if mode is None: raise Exception("Shaded display mode unavailable")
    vp.DisplayMode = mode
    def capture(name, show_particles, show_density):
        particles.Hidden = not show_particles; density.Hidden = not show_density
        particles.ExpireSolution(False); density.ExpireSolution(False)
        # Do not expire the solver: GH1 advances on every non-reset solver solve.
        doc.NewSolution(False)
        if int(field("iteration")) != frame: raise Exception("capture changed iteration")
        bitmap = view.CaptureToBitmap(System.Drawing.Size(800, 800), False, False, False)
        if bitmap is None: raise Exception("viewport capture returned null")
        path = os.path.join(root, name + ".png")
        bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png); bitmap.Dispose()
        lines.append("CAPTURE=" + path)
    capture("gh1-preview-baseline", False, False)
    capture("gh1-preview-particles", True, False)
    capture("gh1-preview-density", False, True)
    trail = server.EmitObject(System.Guid("b17ecf97-0425-4ae2-a6b0-b3f869a5bc72"))
    if trail is None: raise Exception("GH1 trail preview component missing")
    doc.AddObject(trail, False); trail.Params.Input[0].AddSource(solver.Params.Output[0])
    if depth > 1:
        trail.Params.Input[1].PersistentData.Clear(); trail.Params.Input[1].PersistentData.Append(GH_Number(1.0))
        trail.Params.Input[2].PersistentData.Clear(); trail.Params.Input[2].PersistentData.Append(GH_Number(0.0))
    particles.Hidden = True; density.Hidden = True
    solver.Params.Input[3].PersistentData.Append(GH_String("TrailSettings 5 1"))
    solver.Params.Input[3].ExpireSolution(False)
    solver.Params.Input[0].PersistentData.Clear(); solver.Params.Input[0].PersistentData.Append(GH_Boolean(True))
    solver.Params.Input[0].ExpireSolution(False); solver.ExpireSolution(False); doc.NewSolution(False)
    if int(field("iteration")) != 0: raise Exception("trail reset failed")
    solver.Params.Input[0].PersistentData.Clear(); solver.Params.Input[0].PersistentData.Append(GH_Boolean(False))
    solver.Params.Input[0].ExpireSolution(False)
    for _ in range(10): solver.ExpireSolution(False); doc.NewSolution(False)
    trail_frame = trail.GetType().GetMethod("tryGetGpuTrailPreviewFrame", flags).Invoke(trail, None)
    lines.append("TRAIL_FRAME={} MESSAGE={} ITERATION={} SETTINGS={}".format(trail_frame, trail.Message, field("iteration"), [str(x) for x in solver.Params.Input[3].VolatileData.AllData(True)]))
    count_field = trail_frame.GetType().GetField("ValidTrailCount", flags) if trail_frame is not None else None
    count = int(count_field.GetValue(trail_frame)) if count_field is not None else 0
    if count < 2: raise Exception("GH1 GPU trail has fewer than two samples")
    bitmap = view.CaptureToBitmap(System.Drawing.Size(800, 800), False, False, False)
    if bitmap is None: raise Exception("GH1 trail capture returned null")
    bitmap.Save(os.path.join(root, "gh1-preview-trail.png"), System.Drawing.Imaging.ImageFormat.Png); bitmap.Dispose()
    lines.append("TRAIL_SAMPLES=" + str(count))
    density.Hidden = False; density.ExpireSolution(False); doc.NewSolution(False)
    if int(field("iteration")) != 10: raise Exception("trail and density capture changed iteration")
    bitmap = view.CaptureToBitmap(System.Drawing.Size(800, 800), False, False, False)
    if bitmap is None: raise Exception("GH1 combined capture returned null")
    bitmap.Save(os.path.join(root, "gh1-preview-trail-density.png"), System.Drawing.Imaging.ImageFormat.Png); bitmap.Dispose()
    lines.append("FRAME={} CAMERA_LOCATION={} DIRECTION={} SIZE=800x800 MODE=Shaded".format(frame, vp.CameraLocation, vp.CameraDirection))
    lines.append("GH1_PREVIEW_CAPTURE=PASS")
except:
    lines.append("ERROR=" + traceback.format_exc())
finally:
    try:
        if doc is not None:
            if old_doc is not None: Grasshopper.Instances.ActiveCanvas.Document = old_doc
            Grasshopper.Instances.DocumentServer.RemoveDocument(doc); doc.Dispose()
    except:
        lines.append("DOCUMENT_CLEANUP_ERROR=" + traceback.format_exc())
path = os.path.join(System.Environment.GetEnvironmentVariable("NUCLEI_PARITY_RUN_ROOT"), "gh1-preview.log")
System.IO.File.WriteAllLines(path, System.Array[System.String](lines))
