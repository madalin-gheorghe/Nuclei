"""Read-only bounded field inspection of an already-created GH2 C# node.

Call inspect(script) in Rhino before starting the suspect solution and again
after a completed solution. This does not start, expire, compile, or modify the
component. It reads private implementation fields, so results are diagnostic
for the installed Rhino build rather than a stable public API contract.
"""
import itertools
import traceback

import System
from System.Reflection import BindingFlags

DECLARED = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly
MAX_TEXT = 16000
MAX_DIAGNOSTICS = 16


def _type(value):
    if value is None: return None
    try: return str(value.GetType().FullName)
    except Exception: return type(value).__name__


def _error():
    return traceback.format_exc()[-1200:]


def _field(obj, name):
    if obj is None: return {'status': 'unavailable'}
    typ = obj.GetType()
    while typ is not None:
        member = typ.GetField(name, DECLARED)
        if member is not None:
            try: return {'status': 'found', 'value': member.GetValue(obj)}
            except Exception: return {'status': 'error', 'error': _error()}
        typ = typ.BaseType
    return {'status': 'missing_field', 'field': name}


def _raw(obj, name):
    record = _field(obj, name)
    return record.get('value') if record['status'] == 'found' else None


def _scalar(obj, name):
    result = _field(obj, name)
    if result['status'] != 'found': return result
    value = result.pop('value')
    result['type'] = _type(value)
    if value is None: result['value'] = None
    elif isinstance(value, str) or result['type'] == 'System.String':
        text = str(value)
        result['length'] = len(text)
        result['text'] = text[:MAX_TEXT]
        result['truncated'] = len(text) > MAX_TEXT
    elif isinstance(value, (bool, int, float)):
        result['value'] = value
    elif value.GetType().IsPrimitive or value.GetType().IsEnum:
        if result['type'] == 'System.Boolean': result['value'] = bool(value)
        elif value.GetType().IsEnum: result['value'] = str(value)
        else: result['value'] = str(value)
    else: result['non_scalar'] = True
    return result


def _diagnostics(items):
    if items is None: return {'status': 'unavailable', 'items': []}
    result = {'status': 'captured', 'items': []}
    try:
        # A concurrent mutation may invalidate enumeration. Catch it and
        # report unavailable instead of assuming no warnings/errors.
        for item in itertools.islice(iter(items), MAX_DIAGNOSTICS + 1):
            if len(result['items']) >= MAX_DIAGNOSTICS:
                result['truncated'] = True
                break
            result['items'].append({'type': _type(item),
                'id': _scalar(item, '<Id>k__BackingField'),
                'severity': _scalar(item, '<Severity>k__BackingField'),
                'message': _scalar(item, '<Message>k__BackingField')})
    except Exception:
        result['status'] = 'unavailable'; result['error'] = _error()
    return result


def inspect(script):
    """Return JSON-ready snapshot without acquiring editor/compile locks."""
    result = {'status': 'blocked', 'scope': 'bounded existing CSharpComponent fields; no compile or solve'}
    try:
        if script is None or _type(script) != 'ScriptComponents.Components.CSharpComponent':
            raise ValueError('expected an existing GH2 CSharpComponent')
        result['type'] = _type(script)
        result['id'] = str(script.InstanceId)
        result['activity'] = str(script.Activity)
        # Capture GH2 state before/after solutions, not from a concurrent
        # background thread; these getters may belong to the host UI.
        result['component_phase'] = str(script.State.Phase)
        result['component_fault'] = str(script.State.FaultException)
        context_record = _field(script, 'Context')
        context = context_record.pop('value', None)
        result['context'] = dict(context_record, type=_type(context))
        solve_state = _raw(script, '_state')
        result['solve_state'] = {'type': _type(solve_state)}
        for name in ('IsSolving', 'HasBeforeSolveError', 'HasParamError', 'HasError', 'HasSolveContext', 'Iterations'):
            result['solve_state'][name] = _scalar(solve_state, '<' + name + '>k__BackingField')
        diagnosis = _raw(solve_state, '<Diags>k__BackingField')
        result['solve_state']['diagnostics'] = _diagnostics(_raw(diagnosis, 'm_diagnostics'))
        if context is not None:
            result['context']['disconnected'] = _scalar(context, 'm_isDisconnected')
            init = _raw(context, 'm_initLock')
            result['context']['initialization'] = {'type': _type(init)}
            if init is not None:
                try:
                    # Task.Status/IsCompleted never wait for the task result.
                    task = init.Task
                    result['context']['initialization'].update({'status': str(task.Status), 'is_completed': bool(task.IsCompleted),
                        'is_faulted': bool(task.IsFaulted), 'is_canceled': bool(task.IsCanceled)})
                except Exception: result['context']['initialization']['error'] = _error()
            saved_script = _raw(context, '<Script>k__BackingField')
            result['script'] = {'type': _type(saved_script),
                                'source': _scalar(saved_script, '<Text>k__BackingField'),
                                'title': _scalar(saved_script, '<Title>k__BackingField'),
                                'build_error': _scalar(saved_script, '<HasBuildError>k__BackingField')}
            code = _raw(saved_script, 'm_cachedCode')
            result['compiled_code'] = {'type': _type(code), 'last_exit_code': _scalar(code, 'm_lastExitCode'),
                                       'in_run_group': _scalar(code, 'm_inRunGroup')}
            diagset = _raw(code, '<Diagnostics>k__BackingField')
            result['compiled_code']['diagnostics'] = _diagnostics(_raw(diagset, 'm_items'))
        result['status'] = 'captured'
    except Exception:
        result['reason'] = _error()
    return result
