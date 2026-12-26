"""Definition 02: whitelist presentation changes and compare every saved field."""
import json,sys,zipfile,hashlib
from pathlib import Path
repo=Path(__file__).resolve().parents[2]
e=Path(sys.argv[2]) if len(sys.argv)>2 else repo/'development/gh2-validation/scratch/layout-02-review-20261202'
plan=json.loads((e/'layout-plan.json').read_text())
result=json.loads((Path(sys.argv[1])/'result.json').read_text())
assert result['status']=='pass'
before=json.loads((e/'archive-before.json').read_text(encoding='utf-8-sig'))
after=json.loads((e/'archive-after.json').read_text(encoding='utf-8-sig'))
def items(n):return {i['name']:(i['type'],i['value']) for i in n['items']}
def child(n,k):return next(n for n in n['nodes'] if n['name']==k)
def norm(n,oid=None,top=False):
    values=items(n)
    if n['name']=='CustomValues':
        pairs={}
        for i in range(values.get('Count',('',0))[1]):
            key=values['Key#'+str(i)][1]
            if key in ('Attr.Bounds','Attr.Pivot','HostingWidth'):continue
            pairs[key]=(values['Typ#'+str(i)],values['Val#'+str(i)])
        return pairs
    if top and oid in plan['labels']:values.pop('UserName',None)
    if top and oid in plan['colours']:values.pop('GroupColour',None)
    return {'items':values,'nodes':{c['name']:norm(c,oid,False) for c in n['nodes']}}
def objects(root):
    out={};raw={}
    for blob in child(root,'Objects')['nodes']:
        obj=child(blob,'obj');oid=items(obj)['id'][1]
        meta=items(blob);meta.pop('kind',None)
        out[oid]={'meta':meta,'data':norm(obj,oid,True)};raw[oid]=obj
    return out,raw
b,rawb=objects(before);a,rawa=objects(after)
assert set(b)-set(a)==set(plan['remove_groups'])
assert set(a)-set(b)=={g['id'] for g in result['new_groups']}
fail=[oid for oid in set(b)&set(a) if b[oid]!=a[oid]]
if fail:(e/'unexpected-diff.json').write_text(json.dumps({oid:{'before':b[oid],'after':a[oid]} for oid in fail},indent=2))
assert not fail,'Unexpected nonpresentation field changes: '+str(fail)
for oid,name in plan['labels'].items():assert items(rawa[oid])['UserName'][1]==name
for oid,colour in plan['colours'].items():assert items(rawa[oid])['GroupColour'][1]==colour
for group in result['new_groups']:
    v=items(rawa[group['id']]);assert sorted(v['Content'][1])==sorted(group['members']);assert v['UserName'][1]==group['name'];assert v['GroupColour'][1]==group['colour']
# None of the removed group references resolve to a primary or child parameter.
all_ids=set()
def ids(n):
    for key,value in items(n).items():
        if key=='id':all_ids.add(value[1])
    for c in n['nodes']:ids(c)
ids(child(before,'Objects'))
for oid in plan['remove_groups']:
    assert not (set(items(rawb[oid]).get('Content',('',[]))[1])&all_ids),'Removed group has live content'
with zipfile.ZipFile(e/'02-before.ghz') as bz,zipfile.ZipFile(plan['destination']) as az:
    preserved=[]
    for name in bz.namelist():
        if name not in ('Document.root','canvas.png','version'):
            assert bz.read(name)==az.read(name),'Changed embedded asset '+name;preserved.append(name)
summary={'status':'pass','before_primary_objects':len(b),'after_primary_objects':len(a),'removed_empty_group_ids':plan['remove_groups'],'new_preview_groups':result['new_groups'],'all_retained_nonpresentation_fields_equal':True,'ordered_connections_values_ranges_states_assets_preserved':True,'preserved_entries':preserved,'retained_group_memberships_equal':True,'sha256':hashlib.sha256(Path(plan['destination']).read_bytes()).hexdigest().upper()}
(e/'preservation-result.json').write_text(json.dumps(summary,indent=2))
print('PASS: all retained identities, ordered connections, values/ranges, states, existing group memberships and assets preserved;',len(plan['remove_groups']),'empty groups removed;',len(result['new_groups']),'groups added.')
