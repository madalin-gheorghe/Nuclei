"""Verify the display-only boundary against the user's frozen saved review."""
import copy,hashlib,itertools,json,sys,zipfile
from pathlib import Path
repo=Path(__file__).resolve().parents[2];e=repo/'development/gh2-validation/scratch/gradient-display-fix-20261203'
run=Path(sys.argv[1]);r=json.loads((run/'verified-before-capture.json').read_text())
def load(name):return json.loads((e/name).read_text(encoding='utf-8-sig'))
def vals(n):return {x['name']:x['value'] for x in n['items']}
def child(n,name):return next(x for x in n['nodes'] if x['name']==name)
def objects(n):return {vals(child(x,'obj'))['id']:x for x in child(n,'Objects')['nodes']}
a=objects(load('archive-before.json'));b=objects(load('archive-after.json'))
removed=set(r['selected_ids'])|set(r['superseded_display_objects'])|set(r['removed_orphan_groups'])
assert set(a)-set(b)==set(a)&removed,'Unexpected root object removed'
assert set(b)-set(a)=={r['cluster']['id'],r['mesh_preview_id']}|{v['shout'] for v in r['wireless']}
moved=set(r['moved_external_preview_ids'])
def norm(n,oid,group=False):
    values={x['name']:(x['type'],x['value']) for x in n['items']}
    group=group or values.get('name')==('String','Grasshopper2.SpecialObjects.GroupObject')
    if n['name']=='Outputs':values.pop('Ids',None) # Annotation recipients move behind portals.
    if oid in moved and n['name']=='Inputs':values.pop('Ids',None) # Exposed cluster outputs feed retained previews.
    if group:values.pop('Content',None)
    if n['name']=='CustomValues':
        return {values['Key#'+str(i)][1]:values['Val#'+str(i)] for i in range(values.get('Count',('',0))[1])
                if values['Key#'+str(i)][1] not in ('Attr.Bounds','Attr.Pivot')}
    return {'items':values,'nodes':{c['name']:norm(c,oid,group) for c in n['nodes']}}
fail=[oid for oid in set(a)&set(b) if norm(a[oid],oid)!=norm(b[oid],oid)]
if fail:(e/'unexpected-diff.json').write_text(json.dumps({oid:{'before':norm(a[oid],oid),'after':norm(b[oid],oid)} for oid in fail},indent=2))
assert not fail,'Unexpected retained processing/control changes: '+str(fail)
rows={v['id']:v for v in r['root_objects']}
before_native=json.loads((repo/'development/gh2-validation/scratch/interface-gradientdisplayinspect-527bdad275b64b7cbde98bb68b531531/metadata.json').read_text())
for v in before_native['objects']:
    if v['id'] not in rows or v['type'].endswith('GroupObject') or v['id'] in moved:continue
    assert rows[v['id']]['pivot']==v['pivot'],'Retained object moved'
    if 'inputs' in v:
        assert [p['sources'] for p in rows[v['id']]['inputs']]==[p['sources'] for p in v['inputs']],'Main workflow rewired'
overlaps=[]
for x,y in itertools.combinations((v for v in rows.values() if v['type']!='GroupObject'),2):
    ax,ay,aw,ah=x['bounds'];bx,by,bw,bh=y['bounds']
    if min(ax+aw,bx+bw)-max(ax,bx)>.01 and min(ay+ah,by+bh)-max(ay,by)>.01:overlaps.append([x['name'],y['name'],x['id'],y['id']])
assert not overlaps,overlaps
for name,digest in load('protected-hashes.json').items():assert hashlib.sha256((repo/name).read_bytes()).hexdigest()==digest
assert hashlib.sha256((e/'gh2-before.ghz').read_bytes()).hexdigest()==hashlib.sha256((repo/'development/gh2-layouts/scratch/07_Gradient_Map_Layout_Review/07_Gradient Map.ghz').read_bytes()).hexdigest()
approved=e/'gh1-user-approved.gh';original=repo/'examples/v4/07_Gradient Map.gh'
assert approved.read_bytes()==original.read_bytes()
backup=repo/'development/gh2-layouts/scratch/07_Gradient_Map_Layout_Review/GH1_Revised/Backups/07_Gradient Map.Before Approved Replacement.gh'
assert backup.read_bytes()==(e/'gh1-original-backup.gh').read_bytes()
result={'status':'pass','root_objects_before':len(a),'root_objects_after':len(b),'wireless_senders':len(r['wireless']),
        'retained_processing_inputs_values_states_positions':'exact','protected_sources':'unchanged',
        'gh1_approved_replacement':'exact','previous_gh1_backup':'exact','component_body_overlaps':overlaps}
(e/'preservation-result.json').write_text(json.dumps(result,indent=2));print(json.dumps(result))
