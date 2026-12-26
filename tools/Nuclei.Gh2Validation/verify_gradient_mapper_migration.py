"""Verify only the authorized mapper replacement and its exact edge changes."""
import copy,hashlib,json
from pathlib import Path
repo=Path(__file__).resolve().parents[2];e=repo/'development/gh2-validation/scratch/layout-07-review-20261203'
def load(n):return json.loads((e/n).read_text(encoding='utf-8-sig'))
def items(n):return {v['name']:v['value'] for v in n['items']}
def child(n,k):return next(v for v in n['nodes'] if v['name']==k)
def objects(n):return {items(child(v,'obj'))['id']:v for v in child(n,'Objects')['nodes']}
before=objects(load('archive-conversion.json'));after=objects(load('archive-before.json'));m=load('migration-result.json')
assert m['status']=='pass'
assert before.keys()-after.keys()==set(m['removed_ids'])
assert after.keys()-before.keys()=={m['mapper'],m['extractor'],m['tree_paths']}
def ports(objects):
    out={}
    def scan(n):
        v=items(n)
        if 'id' in v:
            links={c['name']:items(c).get('Ids',[]) for c in n['nodes'] if c['name'] in ('Inputs','Outputs')}
            if links:out[v['id']]=links
        for c in n['nodes']:scan(c)
    for blob in objects.values():scan(blob)
    return out
old=ports(before);new=ports(after);removed=set(m['all_removed_ids'])
expected={oid:{direction:[x for x in ids if x not in removed] for direction,ids in links.items()} for oid,links in old.items() if oid not in removed}
for oid in new.keys()-old.keys():expected[oid]={k:[] for k in new[oid]}
for edge in m['added_connections']:
    expected[edge['source']].setdefault('Outputs',[]).append(edge['target'])
    expected[edge['target']].setdefault('Inputs',[]).append(edge['source'])
if expected!=new:
    print({oid:{'expected':expected.get(oid),'actual':new.get(oid)} for oid in expected.keys()|new.keys() if expected.get(oid)!=new.get(oid)})
assert expected==new,'Unexpected ordered graph edge changes'
for oid in before.keys()&after.keys():
    a,b=child(before[oid],'obj'),child(after[oid],'obj')
    if 'Content' in items(a):
        assert items(b)['Content']==[v for v in items(a)['Content'] if v not in m['removed_ids']]+m['group_additions'].get(oid,[])
    if items(before[oid]).get('name','').endswith('.ValueObject'):
        def custom(obj):
            v=items(child(obj,'CustomValues'))
            return {v['Key#'+str(i)]:v['Val#'+str(i)] for i in range(v['Count'])}
        x,y=custom(a)['Attr.Bounds'],custom(b)['Attr.Bounds']
        assert x[:3]==y[:3] and x[3] in (20,22) and y[3] in (20,22),'Unexpected value control geometry change'
def norm(n,group=False,value_object=False):
    v={x['name']:(x['type'],x['value']) for x in n['items']}
    group=group or v.get('name')==('String','Grasshopper2.SpecialObjects.GroupObject')
    value_object=value_object or v.get('name')==('String','Grasshopper2.Parameters.Special.ValueObject')
    if n['name'] in ('Inputs','Outputs'):v.pop('Ids',None)
    if group:v.pop('Content',None)
    if v.get('ByteData')==('Byte',[]):v.pop('ByteData')
    if n['name']=='CustomValues':
        for key,value in list(v.items()):
            if key.startswith('Key#') and ((group and value[1] in ('Attr.Bounds','Attr.Pivot')) or (value_object and value[1]=='Attr.Bounds')):
                v.pop('Val#'+key.split('#')[1],None)
    return {'items':v,'nodes':{c['name']:norm(c,group,value_object) for c in n['nodes']}}
fail=[oid for oid in before.keys()&after.keys() if norm(before[oid])!=norm(after[oid])]
if fail:(e/'migration-unexpected-diff.json').write_text(json.dumps({oid:{'before':norm(before[oid]),'after':norm(after[oid])} for oid in fail},indent=2))
assert not fail,'Unexpected retained-object changes: '+str(fail)
image=repo/'development/gh2-layouts/scratch/07_Gradient_Map_Layout_Review/Assets/07-gradient-image.png'
assert hashlib.sha256(image.read_bytes()).hexdigest().upper()==m['embedded_image_sha256']
mapper=child(after[m['mapper']],'obj');stored=items(mapper)['EmbeddedMapImage']
assert bytes(stored)==image.read_bytes()
assert not any(items(v).get('name','').endswith('ImageSamplerObject') for v in after.values())
result={'status':'pass','removed_primary_objects':len(m['removed_ids']),'added_primary_objects':3,
        'ordered_edges_exact':True,'unrelated_objects_values_states_preserved':True,
        'embedded_image_sha256':m['embedded_image_sha256']}
(e/'migration-verification.json').write_text(json.dumps(result,indent=2))
print('PASS: authorized Nuclei mapper replacement only; unrelated values, identities and ordered edges preserved.')
