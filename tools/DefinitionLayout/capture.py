"""Render saved definitions in the native Grasshopper canvas without solving."""
import json
import os
import sys
import traceback
from System.IO import File

root = os.environ['NUCLEI_INTERFACE_ROOT']
request = json.loads(File.ReadAllText(os.environ['NUCLEI_CAPTURE_REQUEST']))
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
try:
    from native import Canvas, kind, rect
    c = Canvas(request['source'])
    try:
        objects = c.objects()
        sliders = [o for o in objects if kind(o) in ('NumberSliderObject', 'GH_NumberSlider')]
        labels = [c.label(o) for o in sliders]
        if len(sliders) != request['expected_slider_count']:
            raise ValueError('Expected %s native sliders, loaded %s: %s' %
                             (request['expected_slider_count'], len(sliders), labels))
        if any('proxy' in kind(o).lower() or 'unknown' in kind(o).lower() for o in objects):
            raise ValueError('The canvas contains an unresolved object.')
        frames = [rect(o.Attributes.Bounds) for o in objects if kind(o) not in ('GroupObject','GH_Group')]
        left = min(f[0] for f in frames)
        top = min(f[1] for f in frames)
        right = max(f[0]+f[2] for f in frames)
        bottom = max(f[1]+f[3] for f in frames)
        box = [left-40,top-40,right-left+80,bottom-top+80]
        c.render(request['overview'],box,min(1.3,2000.0/box[2],1300.0/box[3]))
        focus = [o for o in objects if c.label(o) in request['focus_labels']]
        if len(focus) != len(request['focus_labels']):
            raise ValueError('A focused slider did not load.')
        frames = [rect(o.Attributes.Bounds) for o in focus]
        left = min(f[0] for f in frames)
        top = min(f[1] for f in frames)
        right = max(f[0]+f[2] for f in frames)
        bottom = max(f[1]+f[3] for f in frames)
        box = [left-100,top-60,right-left+500,bottom-top+120]
        c.render(request['focus'],box,min(2.0,1700.0/box[2],1000.0/box[3]))
        File.WriteAllText(request['report'],json.dumps(dict(status='pass',objects=len(objects),sliders=labels)))
    finally:
        c.close()
    File.WriteAllText(os.path.join(root,'result.json'),json.dumps(dict(status='pass',reason='')))
except:
    error=traceback.format_exc()
    File.WriteAllText(os.path.join(root,'result.json'),json.dumps(dict(status='failed',reason=error)))
