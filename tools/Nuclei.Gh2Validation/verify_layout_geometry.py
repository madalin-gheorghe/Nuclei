"""Geometry checks supplement, but never replace, native rendered inspection."""
import itertools,json,sys
from pathlib import Path
e=Path(sys.argv[1]);run=Path(sys.argv[2])
p=json.loads((e/'layout-plan.json').read_text(encoding='utf-8-sig'))
r=json.loads((run/'result.json').read_text(encoding='utf-8-sig'))
assert r['status']=='pass'
rows={o['id']:o for o in r['layout_after']}
overlaps=[]
for a,b in itertools.combinations((v for v in rows.values() if v['type']!='GroupObject'),2):
    x,y,w,h=a['bounds'];xx,yy,ww,hh=b['bounds']
    dx=min(x+w,xx+ww)-max(x,xx);dy=min(y+h,yy+hh)-max(y,yy)
    if dx>.01 and dy>.01:overlaps.append({'a':a['id'],'b':b['id'],'width':dx,'height':dy})
assert not overlaps,overlaps
group_overlaps=[]
def descendants(obj,seen=None):
    seen=set() if seen is None else set(seen)
    if obj['id'] in seen:return set()
    seen.add(obj['id']);out=set(obj.get('members',[]))
    for oid in list(out):
        if oid in rows and rows[oid]['type']=='GroupObject':out|=descendants(rows[oid],seen)
    return out
for a,b in itertools.combinations((v for v in rows.values() if v['type']=='GroupObject'),2):
    # GH1's invisible singleton metadata groups remain as neutral, untitled
    # GH2 frames. Their native padded hit bounds can overlap between rows.
    if all(v.get('colour')=='Flat' and not v.get('name') for v in (a,b)):continue
    x,y,w,h=a['bounds'];xx,yy,ww,hh=b['bounds']
    dx=min(x+w,xx+ww)-max(x,xx);dy=min(y+h,yy+hh)-max(y,yy)
    if dx<=.01 or dy<=.01:continue
    am=descendants(a);bm=descendants(b)
    if a['id'] in bm or b['id'] in am:continue
    if am<=bm or bm<=am:continue # Intentional nested range groups.
    group_overlaps.append({'a':a['id'],'b':b['id'],'width':dx,'height':dy})
assert not group_overlaps,group_overlaps
for oid,right in p['right_edges'].items():
    x,y,w,h=rows[oid]['bounds'];assert abs(x+w-right)<.01,(oid,x+w,right)
for oid in p['sliders']:
    assert all(abs(a-b)<.01 for a,b in zip(rows[oid]['bounds'][2:],(263,22)))
for oid in p['value_lists']:assert rows[oid]['mode']=='ShowAll'
exceptions=[v for v in r['exact_horizontal_checks'] if v['delta']>.01]
result={'status':'pass','component_body_overlaps':overlaps,'declared_right_edges_match':True,
        'unintended_group_overlaps':group_overlaps,
        'exact_alignment_exceptions':exceptions,'sliders':len(p['sliders']),
        'slider_dimensions':[263,22],'value_list_mode':'ShowAll',
        'visual_inspection_required':True}
(e/'visual-geometry-result.json').write_text(json.dumps(result,indent=2))
print('PASS: no component-body overlaps; declared edges, slider sizes and list modes match.')
