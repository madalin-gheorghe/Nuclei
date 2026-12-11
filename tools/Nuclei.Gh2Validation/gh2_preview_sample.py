"""Capture task-owned GH2 preview-only offscreen diagnostic frames."""
import clr
import os
import System
import traceback
import json
from System.Reflection import BindingFlags

lines = []
opened = None
loader = None
saved_display = []
try:
    import Rhino
    clr.AddReference("Grasshopper2")
    from Grasshopper2.Doc import Document, DocumentIO, DocumentState, ObjectDisplay, SolutionMode
    from Grasshopper2.Parameters import Connections
    from Rhino.Geometry import BoundingBox, Point3d
    from System.Threading import CancellationTokenSource
    root = System.Environment.GetEnvironmentVariable("NUCLEI_LIFECYCLE_RUN_ROOT")
    depth = 16 if System.Environment.GetEnvironmentVariable("NUCLEI_PREVIEW_3D") == "1" else 1
    archive = os.path.join(root, "lifecycle-working-copy.ghz")
    prior = list(Document.AllDocuments)
    loader = Document.NewInertDocument()
    if not DocumentIO(loader, False, False, True, False).Open(archive, System.Array[Document]([]), None):
        raise Exception("failed to open task-owned fixture")
    fresh = [d for d in Document.AllDocuments if not any(System.Object.ReferenceEquals(d, x) for x in prior)
             and d.File is not None and str(d.File.Path) == archive]
    if len(fresh) != 1: raise Exception("could not identify task-owned preview fixture")
    opened = fresh[0]
    for doc in Document.AllDocuments:
        saved_display.append((doc, doc.Display.Enabled))
        doc.Display.Enabled = System.Object.ReferenceEquals(doc, opened)
    objects = list(opened.Objects.PrimaryAndSecondary)
    find = lambda name: next(o for o in objects if o.GetType().Name == name)
    solver, voxel, particles, density = [find(x) for x in ("SolverGpu", "ConstructVoxels", "Gh2ParticlePreviewComponent", "Gh2VoxelPreviewComponent")]
    # Hide input geometry only; hiding the preview's own secondary parameters can
    # suppress GH2's display dispatch, invalidating an otherwise useful capture.
    voxel.Display = ObjectDisplay.Hidden
    group = find("SlimeParticleGroup")
    group.Display = ObjectDisplay.Hidden
    point_input = list(group.Parameters.Inputs)[1]
    if getattr(point_input, "DisplayCapable", False): point_input.Display = ObjectDisplay.Hidden
    if depth > 1:
        z_input = list(voxel.Parameters.Inputs)[3]
        z_input.Set(System.Array[System.Int32]([depth])); z_input.Expire()
        point_input.Set(System.Array[Point3d]([Point3d(4.5, 4.5, 4.5), Point3d(10.5, 10.5, 10.5)])); point_input.Expire()
        speed_input = list(group.Parameters.Inputs)[3]
        speed_input.Set(System.Array[System.Double]([0.3])); speed_input.Expire()
    si = list(solver.Parameters.Inputs)
    def boolean(i, value):
        si[i].Set(System.Array[System.Boolean]([value])); si[i].Expire()
    def solve():
        solver.Expire()
        solution = opened.Solution.StartWait(CancellationTokenSource(), SolutionMode.Regular)
        if str(solution.Phase) != "Completed": raise Exception("preview fixture solution failed: " + str(solution.Phase))
    boolean(2, False); boolean(3, False); boolean(4, True)
    si[5].Set(System.Array[System.Int32]([10])); si[5].Expire()
    opened.State = DocumentState.Active
    solve()
    boolean(4, False); boolean(3, True)
    for _ in range(10): solve()
    boolean(3, False); solve()
    flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public
    frame = int(solver.GetType().GetField("iteration", flags).GetValue(solver))
    fault = solver.GetType().GetField("gpuFaultMessage", flags).GetValue(solver)
    if frame != 10 or fault is not None: raise Exception("unexpected frame or GPU fault")
    field = lambda name: solver.GetType().GetField(name, flags).GetValue(solver)
    solver.GetType().GetMethod("SynchronizeVoxelOutputOnDemand", flags).Invoke(solver, None)
    engine, settings, snapshot = field("engine"), field("settings"), field("snapshot")
    for member_name in ("GroupColorData",):
        member = snapshot.GetType().GetProperty(member_name, flags)
        if member is None: member = snapshot.GetType().GetField(member_name, flags)
        if member is not None: lines.append("SNAPSHOT_{}={}".format(member_name, list(member.GetValue(snapshot))))
    engine.GetType().GetMethod("SynchronizeParticleOutput").Invoke(engine, System.Array[object]([settings, System.Int32(frame - 1)]))
    member = snapshot.GetType().GetProperty("Particles", flags)
    particle_data = member.GetValue(snapshot) if member else snapshot.GetType().GetField("Particles", flags).GetValue(snapshot)
    vf = field("outputField")
    getter = vf.GetType().GetMethod("GetScalarValue", flags)
    walkable = vf.GetType().GetMethod("IsSolverWalkableFlatIndex", flags)
    values = [{"position": [p.PPlane.Origin.X, p.PPlane.Origin.Y, p.PPlane.Origin.Z],
               "direction": [p.PPlane.XAxis.X, p.PPlane.XAxis.Y, p.PPlane.XAxis.Z],
               "plane_y": [p.PPlane.YAxis.X, p.PPlane.YAxis.Y, p.PPlane.YAxis.Z]} for p in particle_data]
    data = {"dimensions": [16,16,depth], "active_mask": [bool(walkable.Invoke(vf, System.Array[object]([System.Int32(i)]))) for i in range(256 * depth)],
            "density": [float(getter.Invoke(vf, System.Array[object]([System.Int32(7), System.Int32(i)]))) for i in range(256 * depth)],
            "particle_count": len(values), "iteration": frame, "particles": values}
    with open(os.path.join(root, "gh2-preview-frame.json"), "w") as stream: json.dump(data, stream, allow_nan=False, sort_keys=True)
    if int(field("iteration")) != frame: raise Exception("preview readback changed iteration")
    view = Rhino.RhinoDoc.ActiveDoc.Views.Find("Top", False)
    if view is None: raise Exception("Top viewport unavailable")
    view.Size = System.Drawing.Size(800, 800)
    vp = view.ActiveViewport
    for obj in (view, vp):
        for prop_name in ("Size", "ClientSize"):
            prop = obj.GetType().GetProperty(prop_name, flags)
            if prop is not None: lines.append("VIEW_PROPERTY {}.{}={} WRITABLE={}".format(obj.GetType().Name, prop_name, prop.GetValue(obj), prop.CanWrite))
    vp.ChangeToParallelProjection(True)
    vp.ZoomBoundingBox(BoundingBox(Point3d(0, 0, -0.5), Point3d(16, 16, depth - 0.5)))
    mode = Rhino.Display.DisplayModeDescription.FindByName("Shaded")
    if mode is None: raise Exception("Shaded display mode unavailable")
    vp.DisplayMode = mode
    def capture(name, particle, density_visible):
        particles.Display = ObjectDisplay.Visible if particle else ObjectDisplay.Hidden
        density.Display = ObjectDisplay.Visible if density_visible else ObjectDisplay.Hidden
        particles.Expire(); density.Expire(); solve()
        particle_frame = particles.GetType().GetField("displayFrame", flags).GetValue(particles)
        density_frame = density.GetType().GetField("gpuFrame", flags).GetValue(density)
        if particle_frame is not None:
            for member_name in ("GpuFrame", "SlimePointCloud", "PointSize", "HasPoint", "ClippingBox"):
                f = particle_frame.GetType().GetField(member_name, flags)
                prop = particle_frame.GetType().GetProperty(member_name, flags)
                value = f.GetValue(particle_frame) if f is not None else (prop.GetValue(particle_frame) if prop is not None else None)
                lines.append("PARTICLE_FRAME_{}={}".format(member_name, value))
            try:
                # Read only this diagnostic copy of the shared preview texture.
                # The simulation's own buffers and texture stay untouched.
                clr.AddReference("Vortice.Direct3D11")
                clr.AddReference("Vortice.DXGI")
                clr.AddReference("Vortice.DirectX")
                from Vortice.Direct3D11 import Texture2DDescription, BindFlags, ResourceUsage, CpuAccessFlags, ResourceOptionFlags, MapMode, MapFlags
                from Vortice.DXGI import Format
                from System.Runtime.InteropServices import Marshal
                core = engine.GetType().GetField("engine", flags).GetValue(engine)
                core_field = lambda n: core.GetType().GetField(n, flags).GetValue(core)
                device, context, source = core_field("device"), core_field("context"), core_field("particlePreviewTexture")
                width, height = int(core_field("particlePreviewWidth")), int(core_field("particlePreviewHeight"))
                desc = Texture2DDescription(Format.R32G32B32A32_Float, width, height, 1, 1, getattr(BindFlags, "None"), ResourceUsage.Staging, CpuAccessFlags.Read, 1, 0, getattr(ResourceOptionFlags, "None"))
                staging = device.CreateTexture2D(desc, None)
                try:
                    context.CopyResource(staging, source)
                    mapped = context.Map(staging, 0, MapMode.Read, getattr(MapFlags, "None"))
                    try:
                        for row in range(min(height, 2)):
                            values = System.Array.CreateInstance(System.Single, min(width, 2) * 4)
                            Marshal.Copy(System.IntPtr(mapped.DataPointer.ToInt64() + row * mapped.RowPitch), values, 0, len(values))
                            lines.append("PREVIEW_TEXTURE_ROW{}={}".format(row, list(values)))
                    finally: context.Unmap(staging, 0)
                finally: staging.Dispose()
            except:
                lines.append("PREVIEW_TEXTURE_DIAGNOSTIC_ERROR=" + traceback.format_exc())
        lines.append("STATE={} DOC={} ENABLED={} PARTICLE_PHASE={} PARTICLE_FRAME={} DENSITY_PHASE={} DENSITY_FRAME={} PREVIEW_ENABLED={}".format(
            name, opened.State, opened.Display.Enabled, particles.State.Phase, particle_frame is not None,
            density.State.Phase, density_frame is not None,
            solver.GetType().GetField("particleGpuPreviewEnabled", flags).GetValue(solver)))
        if int(solver.GetType().GetField("iteration", flags).GetValue(solver)) != frame:
            raise Exception("capture changed iteration")
        bitmap = view.CaptureToBitmap(System.Drawing.Size(800, 800), False, False, False)
        if bitmap is None: raise Exception("viewport capture returned null")
        path = os.path.join(root, name + ".png")
        bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png); bitmap.Dispose()
        lines.append("CAPTURE=" + path)
        renderer_type = next((a.GetType("Nuclei4.ParticlePreviewD3DRenderer") for a in System.AppDomain.CurrentDomain.GetAssemblies() if a.GetType("Nuclei4.ParticlePreviewD3DRenderer") is not None), None)
        if renderer_type is not None:
            renderer = renderer_type.GetField("instance", BindingFlags.Static | flags).GetValue(None)
            for renderer_field in ("devicePtr", "disabled", "loggedSuccess", "sharedParticleViews"):
                f = renderer_type.GetField(renderer_field, flags)
                if f is not None:
                    value = f.GetValue(renderer)
                    lines.append("RENDERER_{}={}".format(renderer_field, len(value) if renderer_field == "sharedParticleViews" else value))
    capture("gh2-preview-baseline", False, False)
    capture("gh2-preview-particles", True, False)
    capture("gh2-preview-density", False, True)
    # Diagnostic only: replay the same frame through the foreground pipeline
    # event to distinguish a display-stage problem from missing GPU content.
    particles.Display = ObjectDisplay.Visible; density.Display = ObjectDisplay.Hidden
    particles.Expire(); density.Expire(); solve()
    diag_frame = particles.GetType().GetField("displayFrame", flags).GetValue(particles)
    renderer_type = next(a.GetType("Nuclei4.ParticlePreviewD3DRenderer") for a in System.AppDomain.CurrentDomain.GetAssemblies() if a.GetType("Nuclei4.ParticlePreviewD3DRenderer") is not None)
    draw_method = next(m for m in renderer_type.GetMethods(BindingFlags.Static | flags) if m.Name == "TryDraw" and len(m.GetParameters()) == 3)
    def foreground(sender, event):
        result = draw_method.Invoke(None, System.Array[object]([particles.InstanceId, event, diag_frame]))
        lines.append("FOREGROUND_DRAW={} CAPTURE={} FRAME_SIZE={} VIEWPORT_SIZE={}".format(result, event.Display.IsInViewCapture, event.Display.FrameSize, event.Viewport.Size))
    Rhino.Display.DisplayPipeline.DrawForeground += foreground
    try:
        bitmap = view.CaptureToBitmap(System.Drawing.Size(800, 800), False, False, False)
        if bitmap is None: raise Exception("foreground viewport capture returned null")
        bitmap.Save(os.path.join(root, "gh2-preview-foreground.png"), System.Drawing.Imaging.ImageFormat.Png); bitmap.Dispose()
    finally:
        Rhino.Display.DisplayPipeline.DrawForeground -= foreground
    source, target = list(solver.Parameters.Outputs)[1], list(particles.Parameters.Inputs)[0]
    if not Connections.Disconnect(source, target, None): raise Exception("particle preview disconnect failed")
    if particles.GetType().GetField("displayFrame", flags).GetValue(particles) is not None:
        raise Exception("particle preview retained a frame immediately after disconnect")
    particles.Expire(); solve()
    if particles.GetType().GetField("displayFrame", flags).GetValue(particles) is not None:
        raise Exception("particle preview retained a frame after disconnected solve")
    bitmap = view.CaptureToBitmap(System.Drawing.Size(800, 800), False, False, False)
    if bitmap is None: raise Exception("disconnect capture returned null")
    bitmap.Save(os.path.join(root, "gh2-preview-disconnected.png"), System.Drawing.Imaging.ImageFormat.Png); bitmap.Dispose()
    if not Connections.Connect(source, target, None): raise Exception("particle preview reconnect failed")
    particles.Expire(); solve()
    if particles.GetType().GetField("displayFrame", flags).GetValue(particles) is None:
        raise Exception("particle preview did not recover after reconnect")
    lines.append("PREVIEW_DISCONNECT_RECONNECT=PASS")
    # Independent trail-on exercise, after the fixed-frame particle sample.
    from Eto.Drawing import PointF
    assembly = solver.GetType().Assembly
    trail = System.Activator.CreateInstance(assembly.GetType("Nuclei4.GH2.ParticleTrailPreview"))
    if not opened.Objects.Add(trail, PointF(850, 600)): raise Exception("could not add trail preview")
    if depth > 1:
        list(trail.Parameters.Inputs)[1].Set(System.Array[System.Double]([1.0]))
        list(trail.Parameters.Inputs)[2].Set(System.Array[System.Double]([0.0]))
    if not Connections.Connect(source, list(trail.Parameters.Inputs)[0], None): raise Exception("trail connection failed")
    particles.Display = ObjectDisplay.Hidden; density.Display = ObjectDisplay.Hidden
    si[7].Set(System.Array[System.String](["WrapSettings True", "TrailSettings 5 1"])); si[7].Expire()
    boolean(4, True); solve(); boolean(4, False); boolean(3, True)
    for _ in range(10): solve()
    boolean(3, False); solve()
    trail_frame = trail.GetType().GetField("frame", flags).GetValue(trail)
    if trail_frame is None: raise Exception("trail frame missing after stepping")
    gpu_member = trail_frame.GetType().GetField("GpuFrame", flags)
    gpu_trail = gpu_member.GetValue(trail_frame) if gpu_member is not None else None
    count_field = gpu_trail.GetType().GetField("ValidTrailCount", flags) if gpu_trail is not None else None
    count = int(count_field.GetValue(gpu_trail)) if count_field is not None else 0
    if count < 2: raise Exception("GPU trail has fewer than two samples")
    lines.append("TRAIL_SAMPLES=" + str(count))
    try:
        from Vortice.Direct3D11 import Texture2DDescription, BindFlags, ResourceUsage, CpuAccessFlags, ResourceOptionFlags, MapMode, MapFlags
        from Vortice.DXGI import Format
        from System.Runtime.InteropServices import Marshal
        trail_engine = field("engine")
        core = trail_engine.GetType().GetField("engine", flags).GetValue(trail_engine)
        core_field = lambda n: core.GetType().GetField(n, flags).GetValue(core)
        device, context, source_texture = core_field("device"), core_field("context"), core_field("particleTrailPreviewTexture")
        width, height = int(core_field("particleTrailPreviewWidth")), int(core_field("particleTrailPreviewHeight"))
        lines.append("TRAIL_TEXTURE_LAYOUT={}x{} HEAD={}".format(width, height, core_field("particleTrailPreviewHeadIndex")))
        desc = Texture2DDescription(Format.R32G32B32A32_Float, width, height, 1, 1, getattr(BindFlags, "None"), ResourceUsage.Staging, CpuAccessFlags.Read, 1, 0, getattr(ResourceOptionFlags, "None"))
        staging = device.CreateTexture2D(desc, None)
        try:
            acquire = core.GetType().GetMethod("TryAcquireParticleTrailPreviewMutex", flags)
            release = core.GetType().GetMethod("ReleaseParticleTrailPreviewMutex", flags)
            if not acquire.Invoke(core, System.Array[object]([System.Int32(100)])): raise Exception("trail texture mutex unavailable")
            try:
                context.CopyResource(staging, source_texture)
                mapped = context.Map(staging, 0, MapMode.Read, getattr(MapFlags, "None"))
                try:
                    for row in range(min(height, 5)):
                        values = System.Array.CreateInstance(System.Single, min(width, 2) * 4)
                        Marshal.Copy(System.IntPtr(mapped.DataPointer.ToInt64() + row * mapped.RowPitch), values, 0, len(values))
                        lines.append("TRAIL_TEXTURE_ROW{}={}".format(row, list(values)))
                finally: context.Unmap(staging, 0)
            finally: release.Invoke(core, None)
        finally: staging.Dispose()
    except:
        lines.append("TRAIL_TEXTURE_DIAGNOSTIC_ERROR=" + traceback.format_exc())
    bitmap = view.CaptureToBitmap(System.Drawing.Size(800, 800), False, False, False)
    if bitmap is None: raise Exception("trail capture returned null")
    bitmap.Save(os.path.join(root, "gh2-preview-trail.png"), System.Drawing.Imaging.ImageFormat.Png); bitmap.Dispose()
    density.Display = ObjectDisplay.Visible; density.Expire(); solve()
    if int(field("iteration")) != 10: raise Exception("trail and density capture changed iteration")
    bitmap = view.CaptureToBitmap(System.Drawing.Size(800, 800), False, False, False)
    if bitmap is None: raise Exception("GH2 combined capture returned null")
    bitmap.Save(os.path.join(root, "gh2-preview-trail-density.png"), System.Drawing.Imaging.ImageFormat.Png); bitmap.Dispose()
    density.Display = ObjectDisplay.Hidden; density.Expire()
    second_trail = System.Activator.CreateInstance(assembly.GetType("Nuclei4.GH2.ParticleTrailPreview"))
    if not opened.Objects.Add(second_trail, PointF(850, 800)): raise Exception("could not add second trail preview")
    if not Connections.Connect(source, list(second_trail.Parameters.Inputs)[0], None): raise Exception("second trail connection failed")
    second_trail.Expire(); solve()
    bitmap = view.CaptureToBitmap(System.Drawing.Size(800, 800), False, False, False)
    if bitmap is None: raise Exception("two-trail capture returned null")
    bitmap.Save(os.path.join(root, "gh2-preview-two-trails.png"), System.Drawing.Imaging.ImageFormat.Png); bitmap.Dispose()
    second_trail.Display = ObjectDisplay.Hidden; second_trail.Expire(); solve()
    trail.Display = ObjectDisplay.Hidden; trail.Expire(); solve()
    if trail.GetType().GetField("frame", flags).GetValue(trail) is not None: raise Exception("hidden trail retained frame")
    lines.append("TRAIL_HIDE=PASS")
    if System.Environment.GetEnvironmentVariable("NUCLEI_VOLUME_FALLBACK") == "1":
        try:
            if any(a.GetType("DendroGH.VolumeGOO", False) is not None for a in System.AppDomain.CurrentDomain.GetAssemblies()):
                raise Exception("Dendro is already loaded; isolated fallback cannot be tested")
            volume = System.Activator.CreateInstance(assembly.GetType("Nuclei4.GH2.Gh2VolumeToMesh"))
            if not opened.Objects.Add(volume, PointF(1050, 600)): raise Exception("could not add volume component")
            vi = list(volume.Parameters.Inputs)
            if not Connections.Connect(list(solver.Parameters.Outputs)[0], vi[0], None): raise Exception("volume field connection failed")
            for index, value in ((1, 7), (4, 100000), (6, 0)):
                vi[index].Set(System.Array[System.Int32]([value])); vi[index].Expire()
            vi[2].Set(System.Array[System.Double]([0.05])); vi[2].Expire()
            for mode in (0, 1):
                vi[3].Set(System.Array[System.Int32]([mode])); vi[3].Expire()
                vi[5].Set(System.Array[System.Boolean]([True])); vi[5].Expire(); volume.Expire(); solve()
                get_output = volume.GetType().GetField("cachedOutput", flags)
                mesh = get_output.GetValue(volume)
                if mesh is None or mesh.GetType().FullName != "Rhino.Geometry.Mesh" or not mesh.IsValid or mesh.Faces.Count <= 0:
                    raise Exception("mode {} did not return a valid nonempty fallback mesh".format(mode))
                lines.append("FALLBACK_MODE={} TYPE={} FACES={}".format(mode, mesh.GetType().FullName, mesh.Faces.Count))
                volume.Expire(); solve(); rebuilt = get_output.GetValue(volume)
                if rebuilt is None or System.Object.ReferenceEquals(mesh, rebuilt): raise Exception("fallback held Update did not rebuild")
                vi[5].Set(System.Array[System.Boolean]([False])); vi[5].Expire(); volume.Expire(); solve()
                if not System.Object.ReferenceEquals(rebuilt, get_output.GetValue(volume)): raise Exception("fallback cache not retained")
            lines.append("GH2_VOLUME_FALLBACK=PASS")
        except:
            lines.append("GH2_VOLUME_FALLBACK=BLOCKED " + traceback.format_exc())
    lines.append("FRAME={} CAMERA_LOCATION={} DIRECTION={} SIZE=800x800 MODE=Shaded".format(frame, vp.CameraLocation, vp.CameraDirection))
    lines.append("GH2_PREVIEW_CAPTURE=PASS")
except:
    lines.append("ERROR=" + traceback.format_exc())
finally:
    for doc, enabled in saved_display:
        try: doc.Display.Enabled = enabled
        except: lines.append("DISPLAY_RESTORE_ERROR=" + traceback.format_exc())
    if opened is not None:
        try: opened.Close()
        except: lines.append("DOCUMENT_CLEANUP_ERROR=" + traceback.format_exc())
    if loader is not None:
        try: loader.Close()
        except: lines.append("LOADER_CLEANUP_ERROR=" + traceback.format_exc())
path = os.path.join(System.Environment.GetEnvironmentVariable("NUCLEI_LIFECYCLE_RUN_ROOT"), "preview-sample.log")
System.IO.File.WriteAllLines(path, System.Array[System.String](lines))
