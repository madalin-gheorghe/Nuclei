"""One-host GH1/GH2 particle-preview benchmark; launched by RunPreviewPerf.ps1.

No images or readbacks are taken while timing. GPU timestamp scopes include
host-submission gaps and GPU scheduling, and are not kernel-only timings.
"""
import json
import os
import traceback
import clr
import System
from System.Reflection import BindingFlags

host = System.Environment.GetEnvironmentVariable('NUCLEI_PERF_HOST')
root = System.Environment.GetEnvironmentVariable('NUCLEI_PERF_RUN_ROOT')
size = int(System.Environment.GetEnvironmentVariable('NUCLEI_PERF_SIZE') or '512')
particles = int(System.Environment.GetEnvironmentVariable('NUCLEI_PERF_PARTICLES') or '262144')
warmups = int(System.Environment.GetEnvironmentVariable('NUCLEI_PERF_WARMUPS') or '20')
batches = int(System.Environment.GetEnvironmentVariable('NUCLEI_PERF_BATCHES') or '7')
steps = int(System.Environment.GetEnvironmentVariable('NUCLEI_PERF_STEPS') or '32')
flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public
result = {'status': 'blocked', 'host': host, 'size': [size, size, 1], 'requested_particles': particles,
          'warmups': warmups, 'batches': batches, 'steps_per_batch': steps,
          'scope': 'particle-preview-on solver plus viewport redraw CPU submission; GPU timeline measures solver device only, not viewport/presentation',
          'samples': []}
doc = None
components = []
old_doc = None
opened = None
loader = None
draw_handler = None


def fingerprint(snapshot):
    # Hash primitive arrays without creating huge JSON numeric lists. These are
    # input buffers captured before warm-up, not a readback of solver output.
    packed = {}
    for member in snapshot.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public):
        value = member.GetValue(snapshot)
        typ = member.FieldType
        if typ.IsPrimitive:
            code = System.Type.GetTypeCode(typ)
            packed[member.Name] = bool(value) if code == System.TypeCode.Boolean else float(value) if code in (System.TypeCode.Single, System.TypeCode.Double) else int(value)
        elif typ.IsArray and typ.GetArrayRank() == 1 and typ.GetElementType().IsPrimitive:
            if value is None:
                packed[member.Name] = None
            else:
                raw = System.Array.CreateInstance(System.Byte, System.Buffer.ByteLength(value))
                System.Buffer.BlockCopy(value, 0, raw, 0, len(raw))
                alg = System.Security.Cryptography.SHA256.Create()
                try: digest = ''.join(format(int(x), '02X') for x in alg.ComputeHash(raw))
                finally: alg.Dispose()
                packed[member.Name] = {'type': str(typ.GetElementType().FullName), 'length': len(value), 'sha256': digest}
    return packed


try:
    if host not in ('gh1', 'gh2') or not root:
        raise Exception('invalid host or output path')
    if host == 'gh1':
        import Grasshopper
        import Rhino
        from Grasshopper.Kernel import GH_Document
        from Grasshopper.Kernel.Types import GH_Integer, GH_Boolean, GH_String
        ids = ['a3940a4d-9015-411c-9ffa-e38ecc90d394', '24ede5e7-2957-4f98-8f83-80c6f5dfd31f', 'e794ab27-6d27-4107-929f-b88e16209976', '60649521-0784-4a2e-8dfa-27e4a04600ac']
        components = [Grasshopper.Instances.ComponentServer.EmitObject(System.Guid(x)) for x in ids]
        if any(x is None for x in components): raise Exception('required GH1 component not registered')
        voxel, group, solver, preview = components
        doc = GH_Document()
        for component in components: doc.AddObject(component, False)
        for i in (1, 2):
            voxel.Params.Input[i].PersistentData.Clear(); voxel.Params.Input[i].PersistentData.Append(GH_Integer(size))
        group.Params.Input[2].PersistentData.Clear(); group.Params.Input[2].PersistentData.Append(GH_Integer(particles))
        group.Params.Input[0].AddSource(voxel.Params.Output[0])
        solver.Params.Input[0].SetPersistentData(GH_Boolean(True))
        solver.Params.Input[1].AddSource(voxel.Params.Output[0]); solver.Params.Input[2].AddSource(group.Params.Output[0])
        solver.Params.Input[3].SetPersistentData(GH_String('WrapSettings True'))
        preview.Params.Input[0].AddSource(solver.Params.Output[0])
        voxel.Hidden = True; group.Hidden = True
        Grasshopper.Instances.DocumentServer.AddDocument(doc)
        canvas = Grasshopper.Instances.ActiveCanvas
        if canvas is None: raise Exception('GH1 active canvas unavailable')
        old_doc = canvas.Document; canvas.Document = doc
        doc.Enabled = True; doc.NewSolution(True)
        typ = solver.GetType()
        def field(name): return typ.GetField(name, flags).GetValue(solver)
        def step(): solver.ExpireSolution(False); doc.NewSolution(False)
        snapshot_type = typ.Assembly.GetType('Nuclei4.SolverGpuInputSnapshot')
        capture = next(m for m in snapshot_type.GetMethods(BindingFlags.Public | BindingFlags.Static)
                       if m.Name == 'Capture' and len(m.GetParameters()) == 3 and m.GetParameters()[0].ParameterType.FullName == 'Nuclei4.VoxelField')
        snapshot = capture.Invoke(None, System.Array[object]([field('inputVoxelReference'), field('particleGroupReferences'), True]))
        solver.Params.Input[0].PersistentData.Clear(); solver.Params.Input[0].PersistentData.Append(GH_Boolean(False)); solver.Params.Input[0].ExpireSolution(False)
        engine = field('fullSolverEngine')
        needs = typ.GetMethod('NeedsOutputData', flags)
        result['output_demand'] = {'particles': bool(needs.Invoke(solver, System.Array[object]([System.Int32(0)]))),
                                   'voxels': bool(needs.Invoke(solver, System.Array[object]([System.Int32(1)])))}
    else:
        clr.AddReference('Grasshopper2')
        import Rhino
        from Grasshopper2.Doc import Document, DocumentIO, FileContents, DocumentState, ObjectDisplay, SolutionMode
        from Grasshopper2.Parameters import Connections
        from System.Threading import CancellationTokenSource
        from Eto.Drawing import PointF
        assembly = next(a for a in System.AppDomain.CurrentDomain.GetAssemblies() if a.GetName().Name == 'Nuclei4.GH2')
        components = [System.Activator.CreateInstance(assembly.GetType('Nuclei4.GH2.' + x)) for x in ('ConstructVoxels', 'SlimeParticleGroup', 'SolverGpu', 'Gh2ParticlePreviewComponent')]
        voxel, group, solver, preview = components; doc = Document.NewInertDocument()
        for i, component in enumerate(components):
            if not doc.Objects.Add(component, PointF(i * 200, 200)): raise Exception('component could not be added')
        vi, gi, si = [list(c.Parameters.Inputs) for c in components[:3]]
        vo, go, so = [list(c.Parameters.Outputs) for c in components[:3]]
        vi[1].Set(System.Array[System.Int32]([size])); vi[2].Set(System.Array[System.Int32]([size])); gi[2].Set(System.Array[System.Int32]([particles]))
        si[2].Set(System.Array[System.Boolean]([False])); si[3].Set(System.Array[System.Boolean]([False])); si[4].Set(System.Array[System.Boolean]([True]))
        si[7].Set(System.Array[System.String](['WrapSettings True']))
        for source, target in ((vo[0], gi[0]), (vo[0], si[0]), (go[0], si[1]), (so[1], list(preview.Parameters.Inputs)[0])):
            if not Connections.Connect(source, target, None): raise Exception('connection failed')
        initial = doc.Solution.StartWait(CancellationTokenSource(), SolutionMode.Regular)
        if str(initial.Phase) != 'Completed': raise Exception('initial solution did not complete')
        archive = os.path.join(root, 'preview-perf-working-copy.ghz')
        if not DocumentIO(doc, False, False, True, False).Save(archive, FileContents.Small): raise Exception('fixture save failed')
        for component in reversed(components): doc.Objects.Remove(component)
        prior = list(Document.AllDocuments); loader = Document.NewInertDocument()
        if not DocumentIO(loader, False, False, True, False).Open(archive, System.Array[Document]([]), None): raise Exception('fixture reopen failed')
        matches = [d for d in Document.AllDocuments if d not in prior and d.File is not None and str(d.File.Path) == archive]
        if len(matches) != 1: raise Exception('fixture reopen identity ambiguous')
        opened = matches[0]; doc = opened; doc.State = DocumentState.Active; doc.Display.Enabled = True
        objects = list(doc.Objects.PrimaryAndSecondary)
        components = [next(o for o in objects if o.GetType().Name == name) for name in ('ConstructVoxels', 'SlimeParticleGroup', 'SolverGpu', 'Gh2ParticlePreviewComponent')]
        voxel, group, solver, preview = components
        voxel.Display = ObjectDisplay.Hidden; group.Display = ObjectDisplay.Hidden
        vi, gi, si = [list(c.Parameters.Inputs) for c in components[:3]]
        vo, go, so = [list(c.Parameters.Outputs) for c in components[:3]]
        si[4].Set(System.Array[System.Boolean]([True])); si[4].Expire(); solver.Expire()
        initial = doc.Solution.StartWait(CancellationTokenSource(), SolutionMode.Regular)
        if str(initial.Phase) != 'Completed': raise Exception('reopened fixture reset failed')
        typ = solver.GetType()
        def field(name): return typ.GetField(name, flags).GetValue(solver)
        snapshot = field('snapshot')
        si[4].Set(System.Array[System.Boolean]([False])); si[3].Set(System.Array[System.Boolean]([True]))
        def step():
            si[3].Expire(); si[4].Expire(); solver.Expire()
            solution = doc.Solution.StartWait(CancellationTokenSource(), SolutionMode.Regular)
            if str(solution.Phase) != 'Completed': raise Exception('solution did not complete')
        backend = field('engine'); engine = backend.GetType().GetField('engine', flags).GetValue(backend)
        needs = typ.GetMethod('NeedsOutputData', flags)
        result['output_demand'] = {'particles': bool(needs.Invoke(solver, System.Array[object]([so[1]]))),
                                   'voxels': bool(needs.Invoke(solver, System.Array[object]([so[0]])))}
    if snapshot is None or engine is None or field('gpuFaultMessage') is not None: raise Exception('reset failed')
    if any(result['output_demand'].values()): raise Exception('benchmark outputs unexpectedly demand readback')
    result['input_fingerprint'] = fingerprint(snapshot)
    if int(result['input_fingerprint']['ParticleCount']) <= 0: raise Exception('reset has no particles')
    if int(field('iteration')) != 0: raise Exception('reset iteration is not zero')
    result['assemblies'] = [{'name': str(a.GetName().Name), 'location': str(a.Location), 'mvid': str(a.ManifestModule.ModuleVersionId)}
                            for a in System.AppDomain.CurrentDomain.GetAssemblies() if a.GetName().Name in ('Nuclei4', 'Nuclei4.Gpu.D3D11', 'Nuclei4.GH2', 'Grasshopper2', 'Grasshopper')]
    from Rhino.Geometry import BoundingBox, Point3d
    view = Rhino.RhinoDoc.ActiveDoc.Views.Find('Top', False)
    if view is None: raise Exception('Top viewport unavailable')
    view.Size = System.Drawing.Size(800, 800)
    vp = view.ActiveViewport; vp.ChangeToParallelProjection(True)
    vp.ZoomBoundingBox(BoundingBox(Point3d(0, 0, -0.5), Point3d(size, size, 0.5)))
    mode = Rhino.Display.DisplayModeDescription.FindByName('Shaded')
    if mode is None: raise Exception('Shaded display mode unavailable')
    vp.DisplayMode = mode
    result['viewport'] = {'id': str(vp.Id), 'size': [800, 800], 'mode': 'Shaded', 'camera': str(vp.CameraLocation), 'direction': str(vp.CameraDirection)}
    draws = [0]
    def draw_handler(sender, event):
        if str(event.Viewport.Id) == str(vp.Id): draws[0] += 1
    Rhino.Display.DisplayPipeline.DrawForeground += draw_handler
    def one_frame():
        before_draw = draws[0]; step(); view.Redraw(); Rhino.RhinoApp.Wait()
        if draws[0] <= before_draw: raise Exception('viewport produced no verified draw callback; hidden host may not draw')
    for _ in range(warmups): one_frame()
    if int(field('iteration')) != warmups or field('gpuFaultMessage') is not None: raise Exception('warmup failed or did not advance')
    if not bool(field('gpuParticlePreviewEnabled' if host == 'gh1' else 'particleGpuPreviewEnabled')): raise Exception('GPU particle preview not enabled')
    if host == 'gh1':
        preview_frame = preview.GetType().GetMethod('GetDisplayFrame', flags).Invoke(preview, System.Array[object]([False]))
    else:
        preview_frame = preview.GetType().GetField('displayFrame', flags).GetValue(preview)
    if preview_frame is None: raise Exception('particle preview frame missing')
    gpu_member = preview_frame.GetType().GetField('GpuFrame', flags)
    gpu_frame = gpu_member.GetValue(preview_frame) if gpu_member is not None else None
    if gpu_frame is None or not gpu_frame.IsValid: raise Exception('valid GPU preview frame missing')
    renderer_type = next(a.GetType('Nuclei4.ParticlePreviewD3DRenderer') for a in System.AppDomain.CurrentDomain.GetAssemblies() if a.GetType('Nuclei4.ParticlePreviewD3DRenderer') is not None)
    renderer = renderer_type.GetField('instance', BindingFlags.Static | flags).GetValue(None)
    if not bool(renderer_type.GetField('loggedSuccess', flags).GetValue(renderer)): raise Exception('GPU particle renderer did not report a successful draw')
    result['preview_validated'] = {'gpu_frame_valid': True, 'renderer_drew': True, 'draw_callbacks_after_warmup': draws[0]}
    # Capture baseline and visible sample at the same frozen iteration outside
    # timing. No CPU particle/voxel readback is requested by this check.
    frozen = int(field('iteration'))
    if host == 'gh1':
        preview.Hidden = True; preview.ExpireSolution(False); doc.NewSolution(False)
    else:
        si[3].Set(System.Array[System.Boolean]([False])); si[3].Expire()
        preview.Display = ObjectDisplay.Hidden; preview.Expire(); solver.Expire()
        if str(doc.Solution.StartWait(CancellationTokenSource(), SolutionMode.Regular).Phase) != 'Completed': raise Exception('preview-off solution failed')
    if int(field('iteration')) != frozen: raise Exception('preview-off changed iteration')
    bitmap = view.CaptureToBitmap(System.Drawing.Size(800, 800), False, False, False)
    if bitmap is None: raise Exception('preview baseline capture failed')
    bitmap.Save(os.path.join(root, host + '-preview-off.png'), System.Drawing.Imaging.ImageFormat.Png); bitmap.Dispose()
    if host == 'gh1':
        preview.Hidden = False; preview.ExpireSolution(False); doc.NewSolution(False)
    else:
        preview.Display = ObjectDisplay.Visible; preview.Expire(); solver.Expire()
        if str(doc.Solution.StartWait(CancellationTokenSource(), SolutionMode.Regular).Phase) != 'Completed': raise Exception('preview-on solution failed')
    if int(field('iteration')) != frozen: raise Exception('preview-on changed iteration')
    bitmap = view.CaptureToBitmap(System.Drawing.Size(800, 800), False, False, False)
    if bitmap is None: raise Exception('preview validation capture failed')
    bitmap.Save(os.path.join(root, host + '-preview-on.png'), System.Drawing.Imaging.ImageFormat.Png); bitmap.Dispose()
    if host == 'gh2': si[3].Set(System.Array[System.Boolean]([True])); si[3].Expire()
    begin = engine.GetType().GetMethod('BeginGpuTimestampBatch', flags)
    end = engine.GetType().GetMethod('EndGpuTimestampBatch', flags)
    resolve = engine.GetType().GetMethod('ResolveGpuTimestampBatchMilliseconds', flags)
    context = engine.GetType().GetField('context', flags).GetValue(engine)
    for batch in range(batches):
        before = int(field('iteration'))
        begin.Invoke(engine, None)
        clock = System.Diagnostics.Stopwatch.StartNew()
        for _ in range(steps): one_frame()
        clock.Stop(); end.Invoke(engine, None)
        after = int(field('iteration'))
        if after != before + steps or field('gpuFaultMessage') is not None: raise Exception('batch did not complete expected steps')
        context.Flush()
        deadline = System.DateTime.UtcNow.AddSeconds(20)
        while True:
            try: gpu_ms = float(resolve.Invoke(engine, None)); break
            except System.Reflection.TargetInvocationException as error:
                if 'not ready' not in str(error.InnerException) or System.DateTime.UtcNow >= deadline: raise
                System.Threading.Thread.Sleep(1)
        result['samples'].append({'cpu_ms_per_step': clock.Elapsed.TotalMilliseconds / steps,
                                  'gpu_timeline_ms_per_step': gpu_ms / steps,
                                  'first_iteration': before, 'last_iteration': after, 'draw_callbacks': draws[0]})
    result['final_draw_callbacks'] = draws[0]
    result['status'] = 'captured'
except Exception as error:
    result['reason'] = traceback.format_exc() + ' INNER=' + str(getattr(error, 'InnerException', None))
finally:
    try:
        if draw_handler is not None: Rhino.Display.DisplayPipeline.DrawForeground -= draw_handler
    except Exception: result['unsubscribe_error'] = traceback.format_exc()
    if doc is not None:
        try:
            if host == 'gh1':
                if old_doc is not None: Grasshopper.Instances.ActiveCanvas.Document = old_doc
                Grasshopper.Instances.DocumentServer.RemoveDocument(doc); doc.Dispose()
            else:
                for component in reversed(components): doc.Objects.Remove(component)
        except Exception: result['cleanup_error'] = traceback.format_exc()
    if root and host:
        path = os.path.join(root, host + '-preview-perf.json')
        with open(path + '.tmp', 'w') as stream: json.dump(result, stream, sort_keys=True, allow_nan=False)
        System.IO.File.Move(path + '.tmp', path, True)
