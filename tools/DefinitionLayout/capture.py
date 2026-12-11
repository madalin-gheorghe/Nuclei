"""Capture a batch of saved GH1 canvases in one isolated Rhino process."""
import json
import os
import sys
import traceback
from System.IO import File
import System

root = os.environ['NUCLEI_INTERFACE_ROOT']
request = json.loads(File.ReadAllText(os.environ['NUCLEI_CAPTURE_REQUEST']))
if 'entries' not in request:
    request['entries'] = [{'source': request['source'], 'overview': request['overview']}]
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from native import Canvas, kind, rect
File.AppendAllText(os.path.join(root, 'progress.txt'), '\nNative canvas module imported')

def control_state(c, obj):
    name = kind(obj)
    if name == 'GH_NumberSlider':
        return {'type': 'slider', 'value': str(obj.Slider.Value)}
    if name == 'GH_BooleanToggle':
        return {'type': 'toggle', 'value': bool(obj.Value)}
    if name == 'GH_ValueList':
        return {'type': 'valueList', 'selected': [
            {'name': unicode(i.Name), 'expression': unicode(i.Expression)}
            for i in obj.ListItems if i.Selected]}
    return None

results = []
for entry in request['entries']:
    File.AppendAllText(os.path.join(root, 'progress.txt'), '\nOpening ' + entry['source'])
    row = {'source': entry['source'], 'overview': entry['overview'], 'status': 'failed'}
    try:
        c = Canvas(entry['source'])
        try:
            objects = c.objects()
            unresolved = [c.label(o) for o in objects if 'proxy' in kind(o).lower() or 'unknown' in kind(o).lower()]
            if unresolved:
                raise ValueError('Unresolved objects: ' + ', '.join(unresolved))
            frames = [rect(o.Attributes.Bounds) for o in objects if o.Attributes is not None and o.Attributes.Bounds.Width > 0]
            if not frames:
                raise ValueError('No drawable objects')
            left = min(f[0] for f in frames)
            top = min(f[1] for f in frames)
            right = max(f[0] + f[2] for f in frames)
            bottom = max(f[1] + f[3] for f in frames)
            box = [left - 46, top - 46, right - left + 92, bottom - top + 92]
            scale = min(1.0, 1840.0 / box[2])
            c.render(entry['overview'], box, scale)
            loaded = [{'name': str(a.GetName().Name), 'path': str(a.Location)}
                      for a in System.AppDomain.CurrentDomain.GetAssemblies()
                      if str(a.GetName().Name).startswith('Nuclei4')]
            expected_plugin = os.path.normcase(os.path.abspath(os.environ['NUCLEI_EXPECTED_GH1_PLUGIN']))
            main_plugins = [a for a in loaded if a['name'] == 'Nuclei4']
            if len(main_plugins) != 1 or os.path.normcase(os.path.abspath(main_plugins[0]['path'])) != expected_plugin:
                raise ValueError('GH1 loaded the wrong Nuclei4.gha: ' + repr(main_plugins))
            row.update(status='pass', objects=len(objects), imageWidth=int(box[2] * scale),
                       loadedNucleiAssemblies=loaded,
                       controls={c.id(o): control_state(c,o) for o in objects if control_state(c,o) is not None},
                       graph=[{'id': c.id(o), 'name': c.name(o), 'guid': str(o.ComponentGuid) if hasattr(o, 'ComponentGuid') else None,
                               'inputs': [{'id': c.id(p), 'name': c.name(p), 'sources': c.sources(p)} for p in c.ports(o)[0]],
                               'outputs': [{'id': c.id(p), 'name': c.name(p)} for p in c.ports(o)[1]]} for o in objects])
        finally:
            c.close()
    except:
        row['reason'] = traceback.format_exc()
    results.append(row)
    File.AppendAllText(os.path.join(root, 'progress.txt'), '\nFinished ' + entry['source'] + ': ' + row['status'])
File.WriteAllText(request['report'], json.dumps(results, indent=2))
File.WriteAllText(os.path.join(root, 'result.json'), json.dumps({'status': 'pass', 'reason': '%s/%s captures passed' % (sum(r['status']=='pass' for r in results), len(results))}))
