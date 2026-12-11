"""Synthetic GH1/migrated/native GH2 implicit-reset preview diagnostic."""
import json
import os
import traceback

import clr
import System
import Grasshopper
from System.Reflection import BindingFlags

root = System.Environment.GetEnvironmentVariable('NUCLEI_IMPLICIT_PREVIEW_ROOT')
flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic
result = {'status': 'blocked', 'scope': 'two-particle planar preview frames after initial/input-triggered implicit reset and explicit reset',
          'limitations': ['valid GPU frame and trail history are not proof of nonblank viewport pixels',
                          'native control uses matching synthetic graph, not a migrated archive',
                          'preview-provider inspections occur after solutions and are checked for readback side effects',
                          'GH1 can synchronize particles when it falls back to CPU before GPU trail history exists'],
          'hosts': {}}
old = None
converted = None
native = None


def progress(message):
    System.IO.File.WriteAllText(os.path.join(root, 'progress.txt'), message)


def field(obj, name):
    member = obj.GetType().GetField(name, flags)
    if member is None: raise Exception('missing field ' + name)
    return member.GetValue(obj)


def property_value(obj, name):
    member = obj.GetType().GetProperty(name, flags)
    if member is None: raise Exception('missing property ' + name + ' on ' + obj.GetType().FullName)
    return member.GetValue(obj)


def frame_status(frame):
    # Frame classes are internal. Their IsValid getter checks the effective
    # texture descriptor as well as dimensions/count/history. Pythonnet
    # cannot reliably expose the boxed internal descriptor struct; inspect
    # the separate legacy SharedHandle field, without equating it to the
    # possibly different effective native descriptor.
    if frame is None:
        return {'present': False, 'object_valid': False, 'descriptor_valid_inferred': None,
                'legacy_shared_handle_nonzero': False}
    object_valid = bool(property_value(frame, 'IsValid'))
    handle = field(frame, 'SharedHandle')
    handle_integer = int(handle.ToInt64()) if hasattr(handle, 'ToInt64') else int(handle)
    return {'present': True, 'object_valid': object_valid,
            'descriptor_valid_inferred': True if object_valid else None,
            'legacy_shared_handle_nonzero': handle_integer != 0}


def observation(host, solver, particle_preview, voxel_preview, trail_preview):
    iteration = int(field(solver, 'iteration'))
    before = [int(field(solver, 'lastParticleOutputSyncIteration' if host == 'gh1' else 'lastParticleSyncIteration')),
              int(field(solver, 'lastVoxelOutputSyncIteration' if host == 'gh1' else 'lastVoxelSyncIteration'))]
    if host == 'gh1':
        particle = particle_preview.GetType().GetMethod('tryGetGpuParticlePreviewFrame', flags).Invoke(particle_preview, None)
        voxel = voxel_preview.GetType().GetMethod('GetGpuDensityFieldPreviewFrame', flags).Invoke(voxel_preview, None)
        trail = trail_preview.GetType().GetMethod('tryGetGpuTrailPreviewFrame', flags).Invoke(trail_preview, None)
    else:
        particle_wrapper = field(particle_preview, 'displayFrame')
        particle = field(particle_wrapper, 'GpuFrame') if particle_wrapper is not None else None
        voxel = field(voxel_preview, 'gpuFrame')
        trail_wrapper = field(trail_preview, 'frame')
        trail = field(trail_wrapper, 'GpuFrame') if trail_wrapper is not None else None
    after = [int(field(solver, 'lastParticleOutputSyncIteration' if host == 'gh1' else 'lastParticleSyncIteration')),
             int(field(solver, 'lastVoxelOutputSyncIteration' if host == 'gh1' else 'lastVoxelSyncIteration'))]
    if int(field(solver, 'iteration')) != iteration: raise Exception('preview inspection changed solver iteration')
    particle_status, density_status, trail_status = [frame_status(frame) for frame in (particle, voxel, trail)]
    return {'iteration': iteration, 'fault': str(field(solver, 'gpuFaultMessage')),
            'readback_iterations_before': before, 'readback_iterations_after': after,
            'particle_frame_valid': particle_status['object_valid'], 'particle_frame': particle_status,
            'particle_count': int(field(particle, 'ParticleCount')) if particle is not None else 0,
            'density_frame_valid': density_status['object_valid'], 'density_frame': density_status,
            'trail_frame_valid': trail_status['object_valid'], 'trail_frame': trail_status,
            'trail_particle_count': int(field(trail, 'ParticleCount')) if trail is not None else 0,
            'trail_sample_count': int(field(trail, 'ValidTrailCount')) if trail is not None else 0}


def create_gh1():
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Types import GH_Integer, GH_Boolean, GH_Point, GH_String
    from Rhino.Geometry import Point3d
    ids = ('a3940a4d-9015-411c-9ffa-e38ecc90d394', '24ede5e7-2957-4f98-8f83-80c6f5dfd31f',
           'e794ab27-6d27-4107-929f-b88e16209976', '60649521-0784-4a2e-8dfa-27e4a04600ac',
           'fb2ea9fc-5963-4587-b09b-0422f61174db', 'b17ecf97-0425-4ae2-a6b0-b3f869a5bc72')
    parts = [Grasshopper.Instances.ComponentServer.EmitObject(System.Guid(identifier)) for identifier in ids]
    if any(x is None for x in parts): raise Exception('GH1 fixture component unavailable')
    voxel, group, solver, particles, density, trail = parts
    doc = GH_Document()
    for part in parts: doc.AddObject(part, False)
    for i in (1, 2): voxel.Params.Input[i].PersistentData.Clear(); voxel.Params.Input[i].PersistentData.Append(GH_Integer(16))
    group.Params.Input[0].AddSource(voxel.Params.Output[0])
    group.Params.Input[1].PersistentData.Append(GH_Point(Point3d(4.5, 4.5, 0.5)))
    group.Params.Input[1].PersistentData.Append(GH_Point(Point3d(10.5, 10.5, 0.5)))
    solver.Params.Input[0].SetPersistentData(GH_Boolean(False))
    solver.Params.Input[1].AddSource(voxel.Params.Output[0]); solver.Params.Input[2].AddSource(group.Params.Output[0])
    solver.Params.Input[3].PersistentData.Clear()
    for text in ('WrapSettings True', 'TrailSettings 5 1'): solver.Params.Input[3].PersistentData.Append(GH_String(text))
    particles.Params.Input[0].AddSource(solver.Params.Output[0]); density.Params.Input[0].AddSource(solver.Params.Output[1])
    density.Params.Input[1].PersistentData.Clear(); density.Params.Input[1].PersistentData.Append(GH_Integer(7))
    trail.Params.Input[0].AddSource(solver.Params.Output[0])
    voxel.Hidden = True; group.Hidden = True
    Grasshopper.Instances.DocumentServer.AddDocument(doc); doc.Enabled = True
    return doc, parts


def find_gh2(doc):
    objects = list(doc.Objects.PrimaryAndSecondary)
    names = ('ConstructVoxels', 'SlimeParticleGroup', 'SolverGpu', 'Gh2ParticlePreviewComponent', 'Gh2VoxelPreviewComponent', 'ParticleTrailPreview')
    return [next(o for o in objects if o.GetType().FullName == 'Nuclei4.GH2.' + name) for name in names]


def create_native():
    from Grasshopper2.Doc import Document
    from Grasshopper2.Parameters import Connections
    from Rhino.Geometry import Point3d
    from Eto.Drawing import PointF
    assembly = next(a for a in System.AppDomain.CurrentDomain.GetAssemblies() if a.GetName().Name == 'Nuclei4.GH2')
    names = ('ConstructVoxels', 'SlimeParticleGroup', 'SolverGpu', 'Gh2ParticlePreviewComponent', 'Gh2VoxelPreviewComponent', 'ParticleTrailPreview')
    parts = [System.Activator.CreateInstance(assembly.GetType('Nuclei4.GH2.' + name)) for name in names]
    voxel, group, solver, particle, density, trail = parts
    doc = Document.NewInertDocument()
    for i, part in enumerate(parts):
        if not doc.Objects.Add(part, PointF(i * 200, 200)): raise Exception('could not add native GH2 fixture component')
    vi, gi, si = [list(o.Parameters.Inputs) for o in parts[:3]]
    for i in (1, 2): vi[i].Set(System.Array[System.Int32]([16]))
    gi[1].Set(System.Array[Point3d]([Point3d(4.5, 4.5, 0.5), Point3d(10.5, 10.5, 0.5)]))
    si[2].Set(System.Array[System.Boolean]([False])); si[3].Set(System.Array[System.Boolean]([True])); si[4].Set(System.Array[System.Boolean]([False]))
    si[7].Set(System.Array[System.String](['WrapSettings True', 'TrailSettings 5 1']))
    list(density.Parameters.Inputs)[1].Set(System.Array[System.Int32]([7]))
    vo, go, so = [list(o.Parameters.Outputs) for o in parts[:3]]
    for source, target in ((vo[0], gi[0]), (vo[0], si[0]), (go[0], si[1]),
                           (so[1], list(particle.Parameters.Inputs)[0]), (so[0], list(density.Parameters.Inputs)[0]),
                           (so[1], list(trail.Parameters.Inputs)[0])):
        if not Connections.Connect(source, target, None): raise Exception('native GH2 fixture connection failed')
    return doc, parts


def run_gh1(doc, parts):
    from Grasshopper.Kernel.Types import GH_Integer, GH_Boolean
    voxel, group, solver, particles, density, trail = parts
    def observe(label): return observation('gh1', solver, particles, density, trail)
    progress('GH1 initial implicit reset and step'); doc.NewSolution(True)
    samples = {'initial_implicit': observe('initial_implicit')}
    for _ in range(9): solver.ExpireSolution(False); doc.NewSolution(False)
    samples['initial_history'] = observe('initial_history')
    reset = solver.Params.Input[0]; reset.PersistentData.Clear(); reset.PersistentData.Append(GH_Boolean(True)); reset.ExpireSolution(False)
    solver.ExpireSolution(False); progress('GH1 explicit reset'); doc.NewSolution(False)
    samples['explicit_reset'] = observe('explicit_reset')
    reset.PersistentData.Clear(); reset.PersistentData.Append(GH_Boolean(False)); reset.ExpireSolution(False)
    solver.ExpireSolution(False); doc.NewSolution(False)
    samples['after_reset_step'] = observe('after_reset_step')
    voxel.Params.Input[1].PersistentData.Clear(); voxel.Params.Input[1].PersistentData.Append(GH_Integer(17)); voxel.Params.Input[1].ExpireSolution(False)
    voxel.ExpireSolution(False); solver.ExpireSolution(False); progress('GH1 input-triggered implicit reset'); doc.NewSolution(False)
    samples['input_implicit'] = observe('input_implicit')
    for _ in range(9): solver.ExpireSolution(False); doc.NewSolution(False)
    samples['input_history'] = observe('input_history')
    return samples


def run_gh2(doc, parts, label):
    from Grasshopper2.Doc import SolutionMode
    from System.Threading import CancellationTokenSource
    voxel, group, solver, particles, density, trail = parts
    si, vi = list(solver.Parameters.Inputs), list(voxel.Parameters.Inputs)
    def solve(stage):
        progress(label + ' ' + stage); solver.Expire()
        completed = doc.Solution.StartWait(CancellationTokenSource(), SolutionMode.Regular)
        if str(completed.Phase) != 'Completed': raise Exception(label + ' solution did not complete')
    def observe(stage): return observation('gh2', solver, particles, density, trail)
    # Force only task-local controls; retain the migration-provided legacy flag.
    si[2].Set(System.Array[System.Boolean]([False])); si[2].Expire()
    si[3].Set(System.Array[System.Boolean]([True])); si[3].Expire()
    si[4].Set(System.Array[System.Boolean]([False])); si[4].Expire()
    solve('initial implicit'); samples = {'initial_implicit': observe('initial_implicit')}
    for _ in range(10 - int(field(solver, 'iteration'))): solve('initial history')
    samples['initial_history'] = observe('initial_history')
    si[4].Set(System.Array[System.Boolean]([True])); si[4].Expire(); solve('explicit reset')
    samples['explicit_reset'] = observe('explicit_reset')
    si[4].Set(System.Array[System.Boolean]([False])); si[4].Expire(); solve('step after reset')
    samples['after_reset_step'] = observe('after_reset_step')
    vi[1].Set(System.Array[System.Int32]([17])); vi[1].Expire(); voxel.Expire(); solve('input implicit')
    samples['input_implicit'] = observe('input_implicit')
    for _ in range(10 - int(field(solver, 'iteration'))): solve('input history')
    samples['input_history'] = observe('input_history')
    return {'legacy_flag': bool(field(solver, 'gh1SolutionSemantics')), 'samples': samples}


try:
    if not root: raise Exception('missing task-owned result directory')
    clr.AddReference('Grasshopper2')
    from Grasshopper2.Doc import DocumentIO
    from Grasshopper2.Doc.Migration import MigrationLevel
    from Grasshopper2.Interop import IGH_Document
    old, old_parts = create_gh1()
    method = clr.GetClrType(DocumentIO).GetMethod('Convert1', BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
    progress('converting synthetic GH1 graph')
    converted = method.Invoke(None, System.Array[object]([IGH_Document(old), MigrationLevel.Total]))
    if converted is None: raise Exception('synthetic conversion failed')
    converted_parts = find_gh2(converted)
    if not bool(field(converted_parts[2], 'gh1SolutionSemantics')): raise Exception('converted legacy flag missing')
    result['assemblies'] = [{'name': str(a.GetName().Name), 'location': str(a.Location), 'mvid': str(a.ManifestModule.ModuleVersionId)}
                            for a in System.AppDomain.CurrentDomain.GetAssemblies() if a.GetName().Name in ('Nuclei4', 'Nuclei4.Gpu.D3D11', 'Nuclei4.GH2', 'Grasshopper2', 'Grasshopper')]
    result['hosts']['gh1'] = {'samples': run_gh1(old, old_parts)}
    old.Enabled = False
    result['hosts']['migrated'] = run_gh2(converted, converted_parts, 'migrated')
    native, native_parts = create_native()
    if bool(field(native_parts[2], 'gh1SolutionSemantics')): raise Exception('native GH2 incorrectly acquired legacy flag')
    result['hosts']['native'] = run_gh2(native, native_parts, 'native')
    helper_dir = System.Environment.GetEnvironmentVariable('NUCLEI_IMPLICIT_CANCEL_HELPER_DIR')
    if not helper_dir: raise Exception('missing cancellation helper directory')
    helper_path = os.path.join(helper_dir, 'migrated_implicit_cancel.py')
    helper = {'__name__': 'migrated_implicit_cancel'}
    exec(compile(System.IO.File.ReadAllText(helper_path), helper_path, 'exec'), helper)
    result['hosts']['migrated_cancel'] = helper['run'](converted, converted_parts, native_parts[2], observation, progress)
    result['status'] = 'observed'
except Exception:
    result['reason'] = traceback.format_exc()[-5000:]
finally:
    try:
        if old is not None:
            Grasshopper.Instances.DocumentServer.RemoveDocument(old); old.Dispose()
        if converted is not None: converted.Close()
        if native is not None:
            for item in reversed(native_parts): native.Objects.Remove(item)
    except Exception:
        result['status'] = 'blocked'; result['cleanup_error'] = traceback.format_exc()[-1500:]
    if root:
        path = os.path.join(root, 'implicit-cancel-preview.json')
        with open(path + '.tmp', 'w') as stream: json.dump(result, stream, indent=2, sort_keys=True)
        System.IO.File.Move(path + '.tmp', path, True)
