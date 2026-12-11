"""Run GH1 canvas capture in a task-owned Rhino process without starting GH2."""
import json
import os
import sys
import traceback
import System
import Rhino

root = os.environ['NUCLEI_INTERFACE_ROOT']
tools = os.path.dirname(os.path.abspath(__file__))
def mark(name, value):
    System.IO.File.WriteAllText(os.path.join(root, name), value)

try:
    prepare = os.path.join(tools, '..', 'Nuclei.Gh2Validation', 'gh1_prepare.py')
    exec(compile(open(prepare).read(), prepare, 'exec'), {})
    mark('progress.txt', 'GH1 private root configured')
    if not Rhino.RhinoApp.RunScript('_Grasshopper', False):
        raise Exception('Grasshopper command failed')
    mark('progress.txt', 'GH1 started')
    import Grasshopper
    server = Grasshopper.Instances.ComponentServer
    guid = System.Guid('a3940a4d-9015-411c-9ffa-e38ecc90d394')
    methods = [str(m.Name) for m in server.GetType().GetMethods() if 'Assembly' in str(m.Name) or 'Library' in str(m.Name) or 'GHA' in str(m.Name)]
    mark('registry.json', json.dumps({'constructVoxelsRegistered': server.EmitObjectProxy(guid) is not None,
                                      'candidateMethods': sorted(set(methods))}))
    obj = server.EmitObject(guid)
    if obj is None:
        raise Exception('GH1 Nuclei components were not registered')
    actual = os.path.normcase(os.path.abspath(str(obj.GetType().Assembly.Location)))
    expected = os.path.normcase(os.path.abspath(os.environ['NUCLEI_EXPECTED_GH1_PLUGIN']))
    if actual != expected:
        raise Exception('GH1 registered wrong Nuclei4.gha: ' + actual)
    mark('progress.txt', 'GH1 registered expected plugin: ' + actual)
    capture = os.path.join(tools, 'capture_gh1_batch.py')
    exec(compile(open(capture).read(), capture, 'exec'), {'__file__': capture})
except:
    error = traceback.format_exc()
    mark('result.json', json.dumps({'status': 'failed', 'reason': error}))
finally:
    Rhino.RhinoApp.RunScript('_-Exit _Enter', False)
