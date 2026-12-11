"""Synthetic converted-solver cancellation while its implicit reset waits on the GPU gate."""
import System
from System.Reflection import BindingFlags

FLAGS = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic


def _field(obj, name):
    info = obj.GetType().GetField(name, FLAGS)
    if info is None: raise Exception('missing field ' + name)
    return info.GetValue(obj)


def run(document, parts, independent_solver, preview_observation, progress):
    """Use a disposable actual converted GH2 graph; no user document is saved."""
    from Grasshopper2.Doc import SolutionMode
    from System.Threading import CancellationTokenSource
    voxel, group, solver, particle, density, trail = parts
    if not bool(_field(solver, 'gh1SolutionSemantics')): raise Exception('converted legacy flag not present')
    engine_before = _field(solver, 'engine')
    source_before = _field(solver, 'sourceField')
    if engine_before is None or source_before is None: raise Exception('missing live initial session')
    iteration_before = int(_field(solver, 'iteration'))
    independent_before = int(_field(independent_solver, 'iteration'))
    old_x = int(source_before.ResX)
    vi = list(voxel.Parameters.Inputs)
    vi[1].Set(System.Array[System.Int32]([old_x + 1])); vi[1].Expire(); voxel.Expire(); solver.Expire()
    gate = solver.GetType().GetField('GpuContextGate', BindingFlags.Static | BindingFlags.NonPublic).GetValue(None)
    token = CancellationTokenSource()
    phase = None
    gate.Wait()
    try:
        token.CancelAfter(150)
        progress('migrated cancellation while GPU gate is held')
        try:
            cancelled = document.Solution.StartWait(token, SolutionMode.Regular)
            phase = str(cancelled.Phase)
        except System.OperationCanceledException:
            phase = 'Cancelled'
    finally:
        gate.Release()
        token.Dispose()
    after_cancel = {'phase': phase, 'iteration': int(_field(solver, 'iteration')),
                    'source_x': int(_field(solver, 'sourceField').ResX),
                    'same_engine': System.Object.ReferenceEquals(engine_before, _field(solver, 'engine')),
                    'gate_count': int(gate.CurrentCount), 'fault': str(_field(solver, 'gpuFaultMessage')),
                    'independent_iteration': int(_field(independent_solver, 'iteration'))}
    # A cancelled solution can leave inputs expired. Re-expire the changed
    # upstream node and solver, then retry after releasing the gate.
    vi[1].Expire(); voxel.Expire(); solver.Expire()
    progress('migrated input reset retry after cancellation')
    retried = document.Solution.StartWait(CancellationTokenSource(), SolutionMode.Regular)
    retry = {'phase': str(retried.Phase), 'iteration': int(_field(solver, 'iteration')),
             'source_x': int(_field(solver, 'sourceField').ResX),
             'engine_recreated': not System.Object.ReferenceEquals(engine_before, _field(solver, 'engine')),
             'fault': str(_field(solver, 'gpuFaultMessage')),
             'independent_iteration': int(_field(independent_solver, 'iteration')),
             'preview': preview_observation('gh2', solver, particle, density, trail)}
    return {'scope': 'converted graph, upstream resize, cancel at GPU gate, retry; separate native document remains idle',
            'before': {'iteration': iteration_before, 'source_x': old_x, 'independent_iteration': independent_before},
            'after_cancel': after_cancel, 'retry': retry,
            'limitations': ['cancellation is cooperative and external host watchdog is still required',
                            'holding the gate does not prove execution reached the gate before cancellation',
                            'valid GPU frame metadata does not prove rendered pixels']}
