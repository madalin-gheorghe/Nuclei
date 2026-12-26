"""Save a separate GH1 Gradient Map using the user's requested Nuclei mapper."""
from GH_IO.Serialization import GH_Archive
from Grasshopper.Kernel import GH_Document,GH_DocumentIO,GH_Component
from System.Drawing import PointF as GhPoint
import hashlib
GH_Document.EnableSolutions=False
source=os.path.join(repo,'examples','v4','07_Gradient Map.gh')
destination=os.path.join(repo,'development/gh2-layouts/scratch','07_Gradient_Map_Layout_Review','GH1_Revised','07_Gradient Map.gh')
if not os.path.isdir(os.path.dirname(destination)):os.makedirs(os.path.dirname(destination))
original_hash=hashlib.sha256(open(source,'rb').read()).hexdigest()
def load_gh1(path):
    d=GH_Document();d.Enabled=False;a=GH_Archive()
    if not a.ReadFromFile(path) or not a.ExtractObject(d,'Definition'):raise Exception('GH1 read failed')
    return d
doc1=load_gh1(source);old=list(doc1.Objects)
def state(d):
    objects={};edges={}
    for o in d.Objects:
        v={'type':str(o.GetType().FullName),'nickname':str(o.NickName),'hidden':bool(o.Hidden) if hasattr(o,'Hidden') else None}
        if hasattr(o,'Slider'):v['slider']=[str(o.Slider.Value),str(o.Slider.Minimum),str(o.Slider.Maximum)]
        if hasattr(o,'Value'):v['value']=str(o.Value)
        if hasattr(o,'ListItems'):v['choices']=[[str(x.Name),str(x.Expression),bool(x.Selected)] for x in o.ListItems]
        objects[str(o.InstanceGuid)]=v
        params=list(o.Params.Input) if hasattr(o,'Params') else [o] if hasattr(o,'Sources') else []
        for p in params:edges[str(p.InstanceGuid)]=[str(s.InstanceGuid) for s in p.Sources]
    return objects,edges
before,before_edges=state(doc1)
asm=old[183].GetType().Assembly
mapper=System.Activator.CreateInstance(asm.GetType('Nuclei4.Voxel_ImageMapper',True))
extractor=System.Activator.CreateInstance(asm.GetType('Nuclei4.Voxel_Extractor_Values',True))
mapper.CreateAttributes();mapper.Attributes.Pivot=GhPoint(1300,300)
extractor.CreateAttributes();extractor.Attributes.Pivot=GhPoint(4240,1550)
mapper.Hidden=True;extractor.Hidden=True
doc1.AddObject(mapper,False);doc1.AddObject(extractor,False)
asset=os.path.join(repo,'development/gh2-layouts/scratch','07_Gradient_Map_Layout_Review','Assets','07-gradient-image.png')
mapper.GetType().GetField('embeddedImage',flags).SetValue(mapper,System.IO.File.ReadAllBytes(asset))
mapper.GetType().GetField('imageName',flags).SetValue(mapper,'07-gradient-image.png')
mapper.GetType().GetMethod('RestoreImage',flags).Invoke(mapper,None)
removed_indices=[13,14,15,16,17,26,27,36,185]
removed_ids=[str(old[i].InstanceGuid) for i in removed_indices]
removed_ports=set(removed_ids)
for i in removed_indices:
    o=old[i]
    if hasattr(o,'Params'):removed_ports.update(str(p.InstanceGuid) for p in list(o.Params.Input)+list(o.Params.Output))
for group in [o for o in old if hasattr(o,'ObjectIDs')]:
    for i in removed_indices:group.RemoveObject(old[i].InstanceGuid)
for i in removed_indices:doc1.RemoveObject(old[i],False)
added=[]
def wire(src,out,target,inp,replace=False):
    s=src if out is None else src.Params.Output[out];t=target.Params.Input[inp]
    if replace:t.RemoveAllSources()
    t.AddSource(s);added.append((str(t.InstanceGuid),str(s.InstanceGuid)))
wire(old[183],0,mapper,0);wire(old[186],None,mapper,1)
wire(old[30],None,mapper,2);wire(old[29],None,mapper,3)
voxel_index=next(i for i,p in enumerate(old[191].Params.Input) if p.Name=='Voxels')
wire(mapper,0,old[191],voxel_index,True)
wire(mapper,0,extractor,0);wire(old[186],None,extractor,1);wire(extractor,0,old[59],2,True)
# Use the original group memberships, recorded before removal.
groups=json.load(open(os.path.join(repo,'development/gh2-validation/scratch','layout-07-review-20261203','gh1-workflow.json')))
for row in groups:
    members=row.get('members',[])
    g=doc1.FindObject(System.Guid(row['id']),False)
    if g is None or not hasattr(g,'AddObject'):continue
    if str(old[185].InstanceGuid) in members:g.AddObject(mapper.InstanceGuid)
    if str(old[59].InstanceGuid) in members:g.AddObject(extractor.InstanceGuid)
after,after_edges=state(doc1)
assert set(before)-set(after)==set(removed_ids)
assert set(after)-set(before)=={str(mapper.InstanceGuid),str(extractor.InstanceGuid)}
assert all(before[k]==after[k] for k in set(before)&set(after))
expected={k:[s for s in v if s not in removed_ports] for k,v in before_edges.items() if k not in removed_ports}
for k in set(after_edges)-set(before_edges):expected[k]=[]
for target,src in added:expected[target].append(src)
assert expected==after_edges,'Unexpected GH1 ordered connection change'
archive=GH_Archive();assert archive.AppendObject(doc1,'Definition')
assert archive.WriteToFile(destination,True,False),'GH1 save failed'
doc1.Dispose();doc1=load_gh1(destination)
reopened,reopened_edges=state(doc1)
assert after==reopened and after_edges==reopened_edges,'GH1 reopen changed identities, controls or graph'
loaded=next(o for o in doc1.Objects if o.GetType().Name=='Voxel_ImageMapper')
embedded=loaded.GetType().GetField('embeddedImage',flags).GetValue(loaded)
assert bytes(bytearray(embedded))==open(asset,'rb').read()
assert hashlib.sha256(open(source,'rb').read()).hexdigest()==original_hash
result['gh1_revision']={'path':destination,'original_sha256':original_hash,'removed_objects':len(removed_ids),'retained_controls_states_and_edges':'pass','reopened':'pass','embedded_image':'exact'}
old=doc1
script=os.path.join(os.environ['NUCLEI_INTERFACE_TOOLS'],'gh1_canvas_reference.py')
exec(compile(open(script).read(),script,'exec'),globals())
doc1.Dispose()
