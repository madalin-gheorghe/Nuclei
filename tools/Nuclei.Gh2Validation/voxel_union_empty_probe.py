"""Disposable GH1/GH2 union input-coverage diagnostic. No saved user graph is changed."""
import itertools
import json
import os
import traceback

import clr
import System
from System.Reflection import BindingFlags

host = System.Environment.GetEnvironmentVariable('NUCLEI_UNION_HOST')
root = System.Environment.GetEnvironmentVariable('NUCLEI_UNION_ROOT')
flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic
result = {'status': 'blocked', 'host': host, 'cases': [],
          'scope': 'tiny synthetic union coverage and active masks; mode settings inspected but arithmetic on differing fields is not exercised'}


def progress(value):
    System.IO.File.WriteAllText(os.path.join(root, 'progress.txt'), host + ' | ' + value)


def field_summary(value):
    while value is not None and hasattr(value, 'Value') and not hasattr(value, 'Data'):
        value = value.Value
    if value is None: return {'kind': 'null'}
    if value.GetType().FullName != 'Nuclei4.VoxelField':
        return {'kind': 'unsupported', 'type': str(value.GetType().FullName)}
    member = value.GetType().GetProperty('Data', flags)
    if member is None: raise Exception('voxel backing data unavailable')
    data = member.GetValue(value)
    shape = [int(value.ResX), int(value.ResY), int(value.ResZ)]
    total = shape[0] * shape[1] * shape[2]
    if shape != [16, 16, 1] or total > 4096: raise Exception('unexpected field shape')
    active = data.GetType().GetMethod('IsActive', flags)
    if active is None: raise Exception('voxel activity method unavailable')
    mask = [bool(active.Invoke(data, System.Array[object]([System.Int32(i)]))) for i in range(total)]
    return {'kind': 'voxel_field', 'dimensions': shape, 'active_count': sum(mask), 'active_mask': mask}


def gh1_tree(tree):
    if tree is None: return {'state': 'missing'}
    branches = []
    for path, branch in zip(tree.Paths, tree.Branches):
        branches.append({'path': [int(i) for i in path.Indices], 'item_count': int(branch.Count)})
    return {'state': 'captured', 'branches': branches}


def gh2_source_trees(port, solution):
    from Grasshopper2.Doc import CallStack
    stack = clr.GetClrType(CallStack).GetProperty('Empty', BindingFlags.Static | flags).GetValue(None)
    method = port.GetType().GetMethod('GetAllSourceTrees', flags)
    trees = method.Invoke(port, System.Array[object]([solution, stack, System.Array[System.Guid](list(port.Inputs))]))
    output = []
    for tree in trees:
        if tree is None: output.append({'state': 'missing'}); continue
        paths = list(tree.Paths); twigs = list(tree.Twigs)
        if len(paths) != len(twigs): raise Exception('GH2 path/twig count differs')
        output.append({'state': 'captured', 'branches': [
            {'path': [int(path[i]) for i in range(int(path.Length))], 'item_count': int(twig.ItemCount)}
            for path, twig in zip(paths, twigs)]})
    return trees, output


def run_gh1(shape, mode):
    import Grasshopper
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Parameters import Param_GenericObject
    from Grasshopper.Kernel.Types import GH_Integer
    server = Grasshopper.Instances.ComponentServer
    voxel_id = System.Guid('a3940a4d-9015-411c-9ffa-e38ecc90d394')
    merge_id = System.Guid('0e3c0d1c-1057-4f08-9368-a0078a3d9d35')
    first = server.EmitObject(voxel_id)
    merge = server.EmitObject(merge_id)
    if first is None or merge is None: raise Exception('missing GH1 fixture components')
    doc = GH_Document()
    try:
        for obj in (first, merge): doc.AddObject(obj, False)
        for i in (1, 2):
            first.Params.Input[i].PersistentData.Clear(); first.Params.Input[i].PersistentData.Append(GH_Integer(16))
        merge.min = mode == 1; merge.max = mode == 2; merge.average = mode == 0
        merge.Params.Input[0].AddSource(first.Params.Output[0])
        if shape == 'connected': merge.Params.Input[1].AddSource(first.Params.Output[0])
        elif shape == 'empty_source':
            empty = Param_GenericObject(); empty.CreateAttributes(); doc.AddObject(empty, False); merge.Params.Input[1].AddSource(empty)
        Grasshopper.Instances.DocumentServer.AddDocument(doc); doc.Enabled = True; doc.NewSolution(True)
        output = list(itertools.islice(merge.Params.Output[0].VolatileData.AllData(False), 3))
        return {'input_connected': [len(list(p.Sources)) for p in merge.Params.Input],
                'input_trees': [gh1_tree(p.VolatileData) for p in merge.Params.Input],
                'mode_flags': {'min': bool(merge.min), 'max': bool(merge.max), 'average': bool(merge.average)},
                'output_tree': gh1_tree(merge.Params.Output[0].VolatileData),
                'output_count': len(output), 'output': [field_summary(x) for x in output],
                'errors': [str(x) for x in merge.RuntimeMessages(Grasshopper.Kernel.GH_RuntimeMessageLevel.Error)],
                'warnings': [str(x) for x in merge.RuntimeMessages(Grasshopper.Kernel.GH_RuntimeMessageLevel.Warning)]}
    finally:
        Grasshopper.Instances.DocumentServer.RemoveDocument(doc); doc.Dispose()


def run_gh2(shape, mode):
    clr.AddReference('Grasshopper2')
    from Grasshopper2.Doc import Document, SolutionMode
    from Grasshopper2.Parameters import Connections, Access
    from Grasshopper2.Parameters.Standard import GenericParameter
    from Eto.Drawing import PointF
    from System.Threading import CancellationTokenSource
    assembly = next(a for a in System.AppDomain.CurrentDomain.GetAssemblies() if a.GetName().Name == 'Nuclei4.GH2')
    first, merge = [System.Activator.CreateInstance(assembly.GetType('Nuclei4.GH2.' + name))
                    for name in ('ConstructVoxels', 'Gh2VoxelSelectionUnion')]
    doc = Document.NewInertDocument(); items = [first, merge]
    try:
        for i, obj in enumerate(items):
            if not doc.Objects.Add(obj, PointF(i * 200, 200)): raise Exception('could not add fixture component')
        source_inputs = list(first.Parameters.Inputs)
        for i in (1, 2): source_inputs[i].Set(System.Array[System.Int32]([16]))
        inputs = list(merge.Parameters.Inputs)
        if len(inputs) != 3: raise Exception('unexpected GH2 union input schema')
        inputs[2].Set(System.Array[System.Int32]([mode]))
        if not Connections.Connect(list(first.Parameters.Outputs)[0], inputs[0], None): raise Exception('first source connection failed')
        if shape == 'connected':
            if not Connections.Connect(list(first.Parameters.Outputs)[0], inputs[1], None): raise Exception('second source connection failed')
        elif shape == 'empty_source':
            empty = GenericParameter('Empty', 'Empty', 'Empty task-owned source', Access.Item)
            if not doc.Objects.Add(empty, PointF(300, 450)): raise Exception('could not add empty source')
            items.append(empty)
            if not Connections.Connect(empty, inputs[1], None): raise Exception('empty source connection failed')
        receiver = GenericParameter('Result', 'Result', 'Task-owned result receiver', Access.Item)
        if not doc.Objects.Add(receiver, PointF(800, 200)): raise Exception('could not add output receiver')
        items.append(receiver)
        if not Connections.Connect(list(merge.Parameters.Outputs)[0], receiver, None): raise Exception('result connection failed')
        solution = doc.Solution.StartWait(CancellationTokenSource(), SolutionMode.Regular)
        if str(solution.Phase) != 'Completed': raise Exception('GH2 solution did not complete: ' + str(solution.Phase))
        tree_records = [gh2_source_trees(p, solution)[1] for p in inputs[:2]]
        trees, output_tree = gh2_source_trees(receiver, solution)
        output = [pear.Item for tree in trees if tree is not None for pear in itertools.islice(tree.NonNullPears, 3) if pear is not None and pear.Item is not None]
        mode_tree = inputs[2].PersistentDataWeak
        mode_items = [pear.Item for pear in mode_tree.NonNullPears if pear is not None and pear.Item is not None]
        return {'input_connected': [len(list(p.Inputs)) for p in inputs[:2]], 'input_trees': tree_records,
                'mode_value': int(mode_items[0]) if len(mode_items) == 1 else None,
                'output_tree': output_tree, 'output_count': len(output), 'output': [field_summary(x) for x in output],
                'phase': str(merge.State.Phase), 'fault': str(merge.State.FaultException)}
    finally:
        for obj in reversed(items):
            try: doc.Objects.Remove(obj)
            except Exception: pass


try:
    if host not in ('gh1', 'gh2') or not root: raise Exception('host or run directory missing')
    result['assemblies'] = [{'name': str(a.GetName().Name), 'location': str(a.Location), 'mvid': str(a.ManifestModule.ModuleVersionId)}
                            for a in System.AppDomain.CurrentDomain.GetAssemblies() if a.GetName().Name in ('Nuclei4', 'Nuclei4.GH2', 'Nuclei4.Gpu.D3D11', 'Grasshopper2', 'Grasshopper')]
    for shape in ('connected', 'disconnected', 'empty_source'):
        for mode in (0, 1, 2):
            progress(shape + ' mode ' + str(mode))
            entry = {'input_case': shape, 'mode': mode}
            try:
                entry['capture'] = run_gh1(shape, mode) if host == 'gh1' else run_gh2(shape, mode)
                entry['status'] = 'captured'
            except Exception:
                entry['status'] = 'blocked'; entry['reason'] = traceback.format_exc()[-3000:]
            result['cases'].append(entry)
            path = os.path.join(root, host + '-union.json')
            with open(path + '.tmp', 'w') as stream: json.dump(result, stream, sort_keys=True)
            System.IO.File.Move(path + '.tmp', path, True)
    result['status'] = 'captured' if all(case['status'] == 'captured' for case in result['cases']) else 'blocked'
except Exception:
    result['reason'] = traceback.format_exc()[-3000:]
finally:
    if root and host:
        path = os.path.join(root, host + '-union.json')
        with open(path + '.tmp', 'w') as stream: json.dump(result, stream, sort_keys=True)
        System.IO.File.Move(path + '.tmp', path, True)
