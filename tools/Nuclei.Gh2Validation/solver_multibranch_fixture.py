"""Build real two-branch GH1 solver sources in a disposable in-memory document.

Call only after obtaining two distinct, nonempty ParticleGroup objects from
solved GH1 group components. The caller must own the document, then convert,
solve and verify the host actually preserves the fixture. This helper does not
assert migration, serialization, flattening or GPU behavior.
"""
import System
from Grasshopper.Kernel.Data import GH_Path
from Grasshopper.Kernel.Types import GH_String
from Grasshopper.Kernel.Parameters import Param_String


def make_sources(document, solver, groups):
    if document is None or solver is None or len(groups) != 2:
        raise ValueError('document, solver and exactly two groups required')
    if System.Object.ReferenceEquals(groups[0], groups[1]):
        raise ValueError('groups must be distinct instances')
    for group in groups:
        if group is None or group.GetType().FullName != 'Nuclei4.ParticleGroup':
            raise ValueError('expected live Nuclei4 ParticleGroup')
        if group.particles is None or group.particles.Count <= 0:
            raise ValueError('group must contain particles')
    assembly = solver.GetType().Assembly
    parameter_type = assembly.GetType('Nuclei4.ParticleGroup+ParticleGroupParameter')
    goo_type = assembly.GetType('Nuclei4.ParticleGroup+ParticleGroupGoo')
    if parameter_type is None or goo_type is None:
        raise ValueError('custom group parameter or goo type missing')
    group_source = System.Activator.CreateInstance(parameter_type)
    settings_source = Param_String()
    document.AddObject(group_source, False); document.AddObject(settings_source, False)
    if not any(System.Object.ReferenceEquals(x, group_source) for x in document.Objects) or not any(System.Object.ReferenceEquals(x, settings_source) for x in document.Objects):
        raise ValueError('could not add fixture sources')
    paths = [GH_Path(System.Array[System.Int32]([0])), GH_Path(System.Array[System.Int32]([2]))]
    tokens = ['SolverSettings 2', 'SolverSettings 4']
    for path, group, token in zip(paths, groups, tokens):
        goo = System.Activator.CreateInstance(goo_type, System.Array[object]([group]))
        group_source.PersistentData.Append(goo, path)
        settings_source.PersistentData.Append(GH_String(token), path)
    def describe(tree):
        return [{'path': [int(i) for i in path.Indices], 'count': int(branch.Count)}
                for path, branch in zip(tree.Paths, tree.Branches)]
    expected = [{'path':[0], 'count':1}, {'path':[2], 'count':1}]
    if describe(group_source.PersistentData) != expected or describe(settings_source.PersistentData) != expected:
        raise ValueError('fixture did not create exactly two distinct branches')
    p, t = solver.Params.Input[2], solver.Params.Input[3]
    if str(p.DataMapping) != 'Flatten' or str(t.DataMapping) != 'Flatten':
        raise ValueError('GH1 solver inputs are not configured to flatten')
    p.RemoveAllSources(); t.RemoveAllSources()
    p.AddSource(group_source); t.AddSource(settings_source)
    group_source.ExpireSolution(False); settings_source.ExpireSolution(False); solver.ExpireSolution(False)
    return {'group_source':group_source, 'settings_source':settings_source,
            'expected_source_branches':expected, 'tokens':tokens,
            'group_sizes':[int(group.particles.Count) for group in groups],
            'limitations':'in-memory fixture only; migration, reopen, effective order and settings precedence unverified'}
