"""Bounded script-only solution on a task-owned converted GH2 document.

Call run(document, run_root, enabled=True) from an isolated Rhino process
after reopening the converted 07 GHZ. The caller must enforce an external
host watchdog; the script engine may not respond to cancellation. The helper
edits only this disposable in-memory document and never saves it.
"""
import json
import os
import traceback

import System


def _write(root, name, data):
    path = os.path.join(root, name)
    with open(path + '.tmp', 'w') as stream:
        json.dump(data, stream, sort_keys=True, indent=2)
    System.IO.File.Move(path + '.tmp', path, True)
    return path


def _progress(root, message):
    System.IO.File.WriteAllText(os.path.join(root, 'progress.txt'), '07 script-only | ' + message)


def _diagnostic(script):
    # Load through the same file mechanism as the existing archive pilot;
    # no dependency on Python's working directory or sys.path.
    script_root = System.Environment.GetEnvironmentVariable('NUCLEI_SCRIPT_DIAGNOSTIC_DIR')
    if not script_root: raise ValueError('NUCLEI_SCRIPT_DIAGNOSTIC_DIR is required')
    path = os.path.join(script_root, 'script_component_diagnostic.py')
    namespace = {'__name__': 'script_component_probe'}
    exec(compile(System.IO.File.ReadAllText(path), path, 'exec'), namespace)
    return namespace['inspect'](script)


def run(document, run_root, enabled=True, cancel_after_ms=30000):
    """Disable other components, retain original toggle/slider inputs and solve.

    Writes the before-solution record and progress before StartWait, so even a
    hung host yields a precise last stage. A completed solution with unavailable
    script output is evidence of completion only, not behavioral parity.
    """
    from Grasshopper2.Doc import ObjectActivity, SolutionMode
    from System.Threading import CancellationTokenSource
    result = {'status': 'blocked', 'scope': 'one converted C# script with its saved toggle and slider; other components disabled',
              'mode': 'enabled' if enabled else 'disabled_control', 'disabled': [],
              'limits': 'in-memory disposable graph only; no original changes; script output semantics not scored'}
    try:
        if not (1000 <= int(cancel_after_ms) <= 120000): raise ValueError('cancel_after_ms outside 1–120 seconds')
        if not run_root or document is None or document.File is None:
            raise ValueError('an opened, task-owned GHZ document is required')
        root = os.path.normcase(os.path.abspath(run_root))
        source = os.path.normcase(os.path.abspath(str(document.File.Path)))
        if not source.startswith(root.rstrip('\\/') + os.sep) or not source.endswith('.ghz'):
            raise ValueError('document is not a GHZ inside the task-owned run root')
        result['document'] = source
        objects = list(document.Objects.PrimaryAndSecondary)
        scripts = [item for item in objects if str(item.GetType().FullName) == 'ScriptComponents.Components.CSharpComponent']
        if len(scripts) != 1: raise ValueError('expected exactly one converted C# component')
        script = scripts[0]
        inputs = list(script.Parameters.Inputs)
        if len(inputs) != 2: raise ValueError('expected exactly two script inputs')
        by_id = {str(item.InstanceId): item for item in objects}
        input_records = []
        for port in inputs:
            source_ids = [str(x) for x in port.Inputs]
            sources = [by_id.get(identifier) for identifier in source_ids]
            input_records.append({'name': str(port.Nomen.Name), 'source_ids': source_ids,
                                  'source_types': [None if x is None else str(x.GetType().FullName) for x in sources]})
        expected = ['Grasshopper2.Parameters.Special.ToggleObject', 'Grasshopper2.Parameters.Special.NumberSliderObject']
        actual = [record['source_types'][0] if len(record['source_types']) == 1 else None for record in input_records]
        if actual != expected: raise ValueError('script sources differ from the expected saved toggle/slider: ' + str(actual))
        result['script_inputs'] = input_records
        for item in objects:
            if System.Object.ReferenceEquals(item, script) or not hasattr(item, 'Parameters'): continue
            previous = str(item.Activity)
            item.Activity = ObjectActivity.Disabled
            item.Expire()
            pivot = item.Attributes.Pivot if item.Attributes is not None else None
            result['disabled'].append({'type': str(item.GetType().FullName), 'id': str(item.InstanceId),
                                       'previous_activity': previous,
                                       'pivot': None if pivot is None else [float(pivot.X), float(pivot.Y)]})
        script.Activity = ObjectActivity.Enabled if enabled else ObjectActivity.Disabled
        script.Expire()
        result['script_before'] = _diagnostic(script)
        result['cancel_after_ms'] = int(cancel_after_ms)
        _write(run_root, 'script-only-before.json', result)
        _progress(run_root, 'starting ' + result['mode'] + ' solution; external watchdog required')
        token = CancellationTokenSource()
        token.CancelAfter(int(cancel_after_ms))
        clock = System.Diagnostics.Stopwatch.StartNew()
        try:
            solution = document.Solution.StartWait(token, SolutionMode.Regular)
            clock.Stop()
            result['solution_phase'] = str(solution.Phase)
            result['elapsed_ms'] = clock.Elapsed.TotalMilliseconds
            result['script_after'] = _diagnostic(script)
            result['status'] = 'completed' if str(solution.Phase) == 'Completed' else 'blocked'
            if result['status'] != 'completed': result['reason'] = 'solution did not complete'
        except System.OperationCanceledException:
            clock.Stop()
            result['elapsed_ms'] = clock.Elapsed.TotalMilliseconds
            result['reason'] = 'solution observed cancellation; this is not a successful script run'
            result['script_after'] = _diagnostic(script)
        finally:
            token.Dispose()
        _progress(run_root, 'solution returned: ' + result['status'])
    except Exception:
        result['reason'] = traceback.format_exc()[-3000:]
        try: _progress(run_root, 'probe setup failed')
        except Exception: pass
    try: _write(run_root, 'script-only-result.json', result)
    except Exception: result['write_error'] = traceback.format_exc()[-1500:]
    return result
