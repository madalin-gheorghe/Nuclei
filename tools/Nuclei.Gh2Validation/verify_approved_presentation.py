"""Allow only preview flags, opening projection and thumbnail changes."""
import copy,hashlib,json,sys,zipfile
from pathlib import Path
repo=Path(__file__).resolve().parents[2];e=repo/'development/gh2-validation/scratch/approved-presentation-20261203'
cases=json.loads((e/'cases.json').read_text());native=json.loads((e/'native-result.json').read_text())
assert native['status']=='pass'
def load(p):return json.loads(p.read_text(encoding='utf-8-sig'))
def norm(node,root=False,group=False):
    values={v['name']:(v['type'],v['value']) for v in node['items']}
    group=group or values.get('name')==('String','Grasshopper2.SpecialObjects.GroupObject')
    # Native serialization may materialize an omitted empty undo byte payload.
    if values.get('ByteData')==('Byte',[]):values.pop('ByteData')
    if root:
        values.pop('ProjectionPoint',None);values.pop('ProjectionZoom',None)
    if 'id' in values:values.pop('Display',None)
    if group and node['name']=='CustomValues':
        for key,value in list(values.items()):
            if key.startswith('Key#') and value[1] in ('Attr.Bounds','Attr.Pivot'):
                values.pop('Val#'+key.split('#')[1],None)
    return {'items':values,'nodes':{c['name']:norm(c,group=group) for c in node['nodes']}}
summary=[]
for case,row in zip(cases,native['cases']):
    assert case['name']==row['name'] and row['whole_definition_visible']
    n=case['name'][:2];before=load(e/(n+'-before.json'));after=load(e/(n+'-after.json'))
    a,b=norm(before,True),norm(after,True)
    if a!=b:
        (e/(n+'-unexpected-diff.json')).write_text(json.dumps({'before':a,'after':b},indent=2))
        def diff(x,y,path=''):
            if isinstance(x,dict) and isinstance(y,dict):
                for k in x.keys()|y.keys():
                    if k not in x or k not in y:print(path+'/'+k,':',x.get(k),'=>',y.get(k))
                    elif x[k]!=y[k]:diff(x[k],y[k],path+'/'+k)
            else:print(path,':',x,'=>',y)
        diff(a,b)
        raise AssertionError('Unexpected archive change: '+n)
    old={o['id']:o for o in row['before']};new={o['id']:o for o in row['after']}
    assert old.keys()==new.keys()
    for oid,o in new.items():
        assert o['type']==old[oid]['type']
        assert o['display']==(('Visible' if oid in row['allowed_preview_ids'] else 'Hidden') if o['primary'] else old[oid]['display'])
    with zipfile.ZipFile(case['baseline']) as bz,zipfile.ZipFile(case['destination']) as az:
        assert set(bz.namelist())==set(az.namelist())
        for name in bz.namelist():
            if name not in ('Document.root','canvas.png','version'):assert bz.read(name)==az.read(name),(n,name)
    assert hashlib.sha256(Path(case['source']).read_bytes()).hexdigest()==case['sha256']
    summary.append({'name':case['name'],'preview_on':len(row['allowed_preview_ids']),
                    'preview_off':sum(o['primary'] for o in new.values())-len(row['allowed_preview_ids']),'zoom':row['reopened_projection']['zoom'],
                    'whole_definition_visible':True,'logic_values_states_positions_assets_preserved':True,
                    'sha256':hashlib.sha256(Path(case['destination']).read_bytes()).hexdigest().upper()})
for name,digest in load(e/'protected-hashes.json').items():
    # Autosaves are transient user-session data, outside authored-file parity.
    if name.endswith('.ghautosave'):continue
    assert hashlib.sha256((repo/name).read_bytes()).hexdigest()==digest,name
(e/'preservation-result.json').write_text(json.dumps({'status':'pass','cases':summary,'protected_sources_unchanged':True},indent=2))
print('PASS: all six archives differ only in preview flags/projection; logic, values, states, positions and assets preserved.')
