"""Compare every saved object field, allowing only declared presentation edits."""
import json,sys,hashlib,zipfile
from pathlib import Path
repo=Path(__file__).resolve().parents[2]
evidence=repo/'development/gh2-validation/scratch/layout-slime-review-20261202'
plan=json.loads((evidence/'layout-plan.json').read_text())
before=json.loads((evidence/'archive-before.json').read_text(encoding='utf-8-sig'))
after=json.loads((evidence/'archive-after.json').read_text(encoding='utf-8-sig'))
def items(node):return {i['name']:(i['type'],i['value']) for i in node['items']}
def child(node,name):return next(n for n in node['nodes'] if n['name']==name)
def norm(node,owner=None,at_object=False):
    values=items(node)
    if node['name']=='CustomValues':
        pairs={}
        for i in range(values.get('Count',('',0))[1]):
            key=values['Key#'+str(i)][1]
            if key in ('Attr.Bounds','Attr.Pivot','HostingWidth'):continue
            pairs[key]=(values['Typ#'+str(i)],values['Val#'+str(i)])
        return {'pairs':pairs}
    if at_object and owner in plan['labels']:values.pop('UserName',None)
    return {'items':values,'nodes':{n['name']:norm(n,owner,False) for n in node['nodes']}}
def objects(root):
    output={}
    for blob in child(root,'Objects')['nodes']:
        obj=child(blob,'obj');oid=items(obj)['id'][1]
        data=norm(obj,oid,True);metadata=items(blob);metadata.pop('kind',None)
        output[oid]={'metadata':metadata,'object':data}
    return output
b=objects(before);a=objects(after)
assert set(b)==set(a),'Object identities changed'
fail=[oid for oid in b if b[oid]!=a[oid]]
if fail:
    (evidence/'semantic-diff.json').write_text(json.dumps({oid:{'before':b[oid],'after':a[oid]} for oid in fail},indent=2))
assert not fail,'Saved nonpresentation fields changed: '+str(fail)
for blob in child(after,'Objects')['nodes']:
    obj=child(blob,'obj');v=items(obj);oid=v['id'][1]
    if oid in plan['labels']:assert v['UserName'][1]==plan['labels'][oid]
root_changes=[]
for name in ['Backup','Display','Undo']:
    if norm(child(before,name))!=norm(child(after,name)):root_changes.append(name)
assert not root_changes,'Document state changed: '+str(root_changes)
document_before=items(before);document_after=items(after)
projection_change={key:{'before':document_before.pop(key,None),'after':document_after.pop(key,None)} for key in ('ProjectionPoint','ProjectionZoom')}
assert document_before==document_after,'Document state changed'
source=evidence/'01-before.ghz';destination=Path(plan['destination'])
with zipfile.ZipFile(source) as s,zipfile.ZipFile(destination) as d:
    assets=[n for n in s.namelist() if n not in ('Document.root','canvas.png','version')]
    for n in assets:assert s.read(n)==d.read(n),'Asset/requirement changed: '+n
report={'status':'pass','objects':len(a),'all_nonpresentation_object_fields_equal':True,'ordered_connections_values_ranges_control_display_states_equal':True,'group_memberships_equal':True,'document_display_backup_undo_equal':True,'projection_presentation':projection_change,'preserved_embedded_entries':assets,'canvas_thumbnail':'regenerated for the new layout','removed_groups':[],'declared_labels':plan['labels']}
(evidence/'preservation-result.json').write_text(json.dumps(report,indent=2))
print('PASS:',len(a),'objects; all nonpresentation fields, ordered connections, values, control states, groups and assets preserved.')
