"""Disposable-graph checks for unrelated solutions and upstream reset."""
import System
from System.Reflection import BindingFlags

FLAGS = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic


def _field(obj, name):
    member = obj.GetType().GetField(name, FLAGS)
    if member is None: raise Exception('missing field ' + name)
    return member.GetValue(obj)


def _prop(obj, name):
    member = obj.GetType().GetProperty(name, FLAGS)
    if member is None: raise Exception('missing property ' + name)
    return member.GetValue(obj)


def _preview(host, solver, particle, density, trail):
    before = [int(_field(solver, 'lastParticleOutputSyncIteration' if host == 'gh1' else 'lastParticleSyncIteration')),
              int(_field(solver, 'lastVoxelOutputSyncIteration' if host == 'gh1' else 'lastVoxelSyncIteration'))]
    if host == 'gh1':
        frames = [particle.GetType().GetMethod('tryGetGpuParticlePreviewFrame', FLAGS).Invoke(particle, None),
                  density.GetType().GetMethod('GetGpuDensityFieldPreviewFrame', FLAGS).Invoke(density, None),
                  trail.GetType().GetMethod('tryGetGpuTrailPreviewFrame', FLAGS).Invoke(trail, None)]
    else:
        p = _field(particle, 'displayFrame'); t = _field(trail, 'frame')
        frames = [_field(p, 'GpuFrame') if p is not None else None, _field(density, 'gpuFrame'),
                  _field(t, 'GpuFrame') if t is not None else None]
    report = {}
    for label, frame in zip(('particle', 'density', 'trail'), frames):
        if frame is None: report[label] = {'present': False, 'valid': False}; continue
        handle = _field(frame, 'SharedHandle')
        number = int(handle.ToInt64()) if hasattr(handle, 'ToInt64') else int(handle)
        report[label] = {'present': True, 'valid': bool(_prop(frame, 'IsValid')), 'legacy_handle_nonzero': number != 0}
        if label == 'trail': report[label]['samples'] = int(_field(frame, 'ValidTrailCount'))
    after = [int(_field(solver, 'lastParticleOutputSyncIteration' if host == 'gh1' else 'lastParticleSyncIteration')),
             int(_field(solver, 'lastVoxelOutputSyncIteration' if host == 'gh1' else 'lastVoxelSyncIteration'))]
    result = {'frames': report, 'sync_before_inspection': before, 'sync_after_inspection': after}
    if host == 'gh1':
        try:
            result['density_value_index'] = int(density.GetType().GetMethod('CurrentValueIndex', FLAGS).Invoke(density, None))
            result['density_gpu_active'] = bool(_field(density, 'gpuDensityPreviewActive'))
            result['density_type_input'] = [str(x) for x in density.Params.Input[1].VolatileData.AllData(True)]
            result['density_messages'] = {'label': str(density.Message)}
        except Exception as error: result['density_state_error'] = str(error)
    return result


def _gh1_trace(solver):
    report = {'iteration': int(_field(solver, 'iteration')),
              'reset_values': [str(x) for x in solver.Params.Input[0].VolatileData.AllData(True)],
              'expected_group_counts': [int(x) for x in _field(solver, 'particleGroupParticleCounts')],
              'solver_group_counts': [], 'input_group_counts': [], 'message': str(solver.Message)}
    try:
        for group in _field(solver, 'particleGroupReferences'):
            report['solver_group_counts'].append(int(group.particles.Count) if group is not None and group.particles is not None else 0)
        for goo in solver.Params.Input[2].VolatileData.AllData(True):
            group = goo.Value if hasattr(goo, 'Value') else goo
            report['input_group_counts'].append(int(group.particles.Count) if group is not None and group.particles is not None else 0)
        engine = _field(solver, 'fullSolverEngine')
        report['engine_identity'] = None if engine is None else int(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(engine))
        settings = _field(solver, 'latestSolverSettings')
        member = settings.GetType().GetField('MaxIterations', FLAGS) if settings is not None else None
        report['maximum_iterations'] = None if member is None else int(member.GetValue(settings))
        for name in ('TrailSize', 'TrailFreq'):
            member = settings.GetType().GetField(name, FLAGS) if settings is not None else None
            report[name] = None if member is None else int(member.GetValue(settings))
    except Exception as error: report['trace_error'] = str(error)
    return report


def run_gh1(doc, solver):
    import Grasshopper
    from Grasshopper.Kernel.Types import GH_Integer, GH_Point
    from Rhino.Geometry import Point3d
    objects = list(doc.Objects)
    voxel = next(o for o in objects if o.GetType().FullName == 'Nuclei4.VoxelConstructor')
    group = next(o for o in objects if o.GetType().FullName == 'Nuclei4.ParticleGroup_Constructor_Slime')
    trail = next(o for o in objects if o.GetType().FullName == 'Nuclei4.Preview_Particle_Trails_GPU')
    server = Grasshopper.Instances.ComponentServer
    particle = server.EmitObject(System.Guid('60649521-0784-4a2e-8dfa-27e4a04600ac'))
    density = server.EmitObject(System.Guid('fb2ea9fc-5963-4587-b09b-0422f61174db'))
    unrelated = server.EmitObject(System.Guid('117cfcd7-ca25-4b01-8d76-688e2661ebb6'))
    if any(x is None for x in (particle, density, unrelated)): raise Exception('GH1 component unavailable')
    for item in (particle, density, unrelated): doc.AddObject(item, False)
    particle.Params.Input[0].AddSource(solver.Params.Output[0])
    density.Params.Input[0].AddSource(solver.Params.Output[1])
    density.Params.Input[1].PersistentData.Clear(); density.Params.Input[1].PersistentData.Append(GH_Integer(7))
    unrelated.Params.Input[0].PersistentData.Clear(); unrelated.Params.Input[0].PersistentData.Append(GH_Integer(2))
    points = group.Params.Input[1]; points.RemoveAllSources(); points.PersistentData.Clear()
    for point in (Point3d(4.5, 4.5, 0.5), Point3d(10.5, 10.5, 0.5)): points.PersistentData.Append(GH_Point(point))
    points.ExpireSolution(False); group.ExpireSolution(False)
    # One explicit setup solve enables the new preview recipients before the
    # unrelated-only test; all other changes remain in the task-owned copy.
    solver.ExpireSolution(False); doc.NewSolution(False)
    before = int(_field(solver, 'iteration'))
    unrelated.Params.Input[0].PersistentData.Clear(); unrelated.Params.Input[0].PersistentData.Append(GH_Integer(3))
    unrelated.Params.Input[0].ExpireSolution(False); unrelated.ExpireSolution(False); doc.NewSolution(False)
    after_unrelated = int(_field(solver, 'iteration'))
    field_before = _field(solver, 'inputVoxelReference'); x = int(field_before.ResX)
    engine_before = _field(solver, 'fullSolverEngine')
    input_x = voxel.Params.Input[1]; input_x.RemoveAllSources(); input_x.PersistentData.Clear(); input_x.PersistentData.Append(GH_Integer(x + 1))
    input_x.ExpireSolution(False); voxel.ExpireSolution(False); doc.NewSolution(False)
    report = {'before_unrelated': before, 'after_unrelated': after_unrelated, 'old_x': x,
              'new_x': int(_field(solver, 'inputVoxelReference').ResX), 'input_iteration': int(_field(solver, 'iteration')),
              'voxel_x_values': [str(v) for v in input_x.VolatileData.AllData(True)],
              'engine_recreated': not System.Object.ReferenceEquals(engine_before, _field(solver, 'fullSolverEngine')),
              'fault': str(_field(solver, 'gpuFaultMessage')), 'input_preview': _preview('gh1', solver, particle, density, trail),
              'fixture_override': 'two explicit particle positions; other archive inputs preserved except voxel X edit',
              'history_trace': [_gh1_trace(solver)]}
    for _ in range(max(0, 10 - int(_field(solver, 'iteration')))):
        solver.ExpireSolution(False); doc.NewSolution(False)
        report['history_trace'].append(_gh1_trace(solver))
    report['history_iteration'] = int(_field(solver, 'iteration'))
    report['history_preview'] = _preview('gh1', solver, particle, density, trail)
    return report


def run_gh2(doc, solver):
    from Grasshopper2.Doc import SolutionMode
    from Grasshopper2.Parameters import Connections
    from System.Threading import CancellationTokenSource
    from Eto.Drawing import PointF
    from Rhino.Geometry import Point3d
    objects = list(doc.Objects.PrimaryAndSecondary)
    voxel = next(o for o in objects if o.GetType().FullName == 'Nuclei4.GH2.ConstructVoxels')
    group = next(o for o in objects if o.GetType().FullName == 'Nuclei4.GH2.SlimeParticleGroup')
    trail = next(o for o in objects if o.GetType().FullName == 'Nuclei4.GH2.ParticleTrailPreview')
    assembly = solver.GetType().Assembly
    particle, density, unrelated = [System.Activator.CreateInstance(assembly.GetType('Nuclei4.GH2.' + name))
                                    for name in ('Gh2ParticlePreviewComponent', 'Gh2VoxelPreviewComponent', 'Gh2Iterations')]
    for i, item in enumerate((particle, density, unrelated)):
        if not doc.Objects.Add(item, PointF(2500 + i * 120, 800)): raise Exception('could not add task-owned GH2 component')
    outputs = list(solver.Parameters.Outputs)
    for source, target in ((outputs[1], list(particle.Parameters.Inputs)[0]), (outputs[0], list(density.Parameters.Inputs)[0])):
        if not Connections.Connect(source, target, None): raise Exception('GH2 preview connection failed')
    list(density.Parameters.Inputs)[1].Set(System.Array[System.Int32]([7]))
    other_input = list(unrelated.Parameters.Inputs)[0]; other_input.Set(System.Array[System.Int32]([2]))
    points = list(group.Parameters.Inputs)[1]; Connections.DisconnectAllInputs(points, None)
    points.Set(System.Array[Point3d]([Point3d(4.5, 4.5, 0.5), Point3d(10.5, 10.5, 0.5)])); points.Expire(); group.Expire()
    def solve(label):
        solution = doc.Solution.StartWait(CancellationTokenSource(), SolutionMode.Regular)
        if str(solution.Phase) != 'Completed': raise Exception(label + ' solution did not complete')
    solver.Expire(); solve('preview setup')
    before = int(_field(solver, 'iteration'))
    other_input.Set(System.Array[System.Int32]([3])); other_input.Expire(); unrelated.Expire(); solve('unrelated')
    after_unrelated = int(_field(solver, 'iteration'))
    field_before = _field(solver, 'sourceField'); x = int(field_before.ResX)
    engine_before = _field(solver, 'engine')
    input_x = list(voxel.Parameters.Inputs)[1]; Connections.DisconnectAllInputs(input_x, None)
    input_x.Set(System.Array[System.Int32]([x + 1])); input_x.Expire(); voxel.Expire(); solve('upstream edit')
    report = {'before_unrelated': before, 'after_unrelated': after_unrelated, 'old_x': x,
              'new_x': int(_field(solver, 'sourceField').ResX), 'input_iteration': int(_field(solver, 'iteration')),
              'voxel_x_values': [str(p.Item) for p in input_x.PersistentDataWeak.NonNullPears if p is not None and p.Item is not None],
              'input_group_counts': [int(v) for v in _field(solver, 'sourceGroupCounts')],
              'engine_recreated': not System.Object.ReferenceEquals(engine_before, _field(solver, 'engine')),
              'fault': str(_field(solver, 'gpuFaultMessage')), 'input_preview': _preview('gh2', solver, particle, density, trail),
              'fixture_override': 'two explicit particle positions; other archive inputs preserved except voxel X edit'}
    settings = _field(solver, 'settings')
    report['trail_settings'] = {name: int(settings.GetType().GetField(name, FLAGS).GetValue(settings)) for name in ('TrailSize', 'TrailFreq')}
    for _ in range(max(0, 10 - int(_field(solver, 'iteration')))):
        solver.Expire(); solve('trail history')
    report['history_iteration'] = int(_field(solver, 'iteration'))
    report['history_preview'] = _preview('gh2', solver, particle, density, trail)
    return report
