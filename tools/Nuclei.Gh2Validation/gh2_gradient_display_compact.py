"""Compact the corrected display and preserve local wireless dependencies."""
from Grasshopper2.Doc import IDocumentObject,ObjectRelevance
from Grasshopper2.Parameters.Special import Shout,Listen
from Grasshopper2.UI.Flex import Projection
from Eto.Drawing import RectangleF,ImageFormat
SolutionServer.EnableSolutions=False
# Match the annotation's Type name to the actual selected voxel property.
wire(item(187),None,item(147),1,True)
if not list(list(item(109).Parameters.Outputs)[0].Outputs):
    for p in item(109).Parameters.Inputs:Connections.DisconnectAllInputs(p,None)
    removed.add(str(item(109).InstanceId));doc.Objects.Remove(item(109))
for g in list(doc.Objects.PrimaryAndSecondary):
    if g.GetType().Name=='GroupObject':
        for oid in removed:g.RemoveContent(System.Guid(oid))
current={str(o.InstanceId):o for o in doc.Objects.PrimaryAndSecondary if o.ParentObject is None}
selection=set()
def include(oid):
    if oid in selection or oid not in current:return
    selection.add(oid);o=current[oid]
    if o.GetType().Name=='GroupObject':
        for v in o.ContentIds:include(str(v))
for i in [6,25,28]:include(rows[i]['id'])
include(str(extractor.InstanceId));include(str(sampler.InstanceId));include(rows[196]['id'])
# GH2 clusters do not forward their internal previews. Keep only the two text
# preview components outside, and expose the internal mesh through a mesh param.
outside_previews=[item(126),item(173)]
for o in outside_previews:selection.discard(str(o.InstanceId))
for g in list(doc.Objects.PrimaryAndSecondary):
    if g.GetType().Name=='GroupObject' and str(g.InstanceId) in selection:
        for o in outside_previews:g.RemoveContent(o.InstanceId)
mesh_preview=System.Activator.CreateInstance(clr.GetClrType(Document).Assembly.GetType('Grasshopper2.Parameters.Standard.MeshParameter',True))
mesh_preview.UserName='Gradient Surface';mesh_preview.Display=ObjectDisplay.Visible
doc.Objects.Add(mesh_preview,PointF(3300,870));assert Connections.Connect(list(item(122).Parameters.Outputs)[0],mesh_preview,None)
item(122).Display=ObjectDisplay.Hidden
# Find every signal entering the annotation subgraph. Native Shout/Listen pairs
# remove the long cross-canvas wires while keeping live, named dependencies.
incoming={}
for oid in list(selection):
    o=current[oid]
    params=list(o.Parameters.Inputs) if hasattr(o,'Parameters') else [o] if hasattr(o,'Inputs') else []
    for p in params:
        for srcid in list(p.Inputs):
            source=doc.Objects.FindParameter(srcid)
            if source is not None and str(source.FoundingObject.InstanceId) not in selection:
                incoming.setdefault(str(srcid),[source,[]])[1].append(p)
result['wireless']=[]
for source,targets in incoming.values():
    owner=source.FoundingObject;b=owner.Attributes.Bounds
    name=unicode(owner.UserName) or unicode(owner.Nomen.Name)
    if hasattr(owner,'Parameters'):name=unicode(source.Nomen.Name)
    split=doc.Methods.SplitWire(source,targets[0],name,PointF(b.Right+85,source.Attributes.Outlet.Y+14),None)
    shout,listen=split[-2:]
    # Listen.UserName is the source query, initially the sender GUID. Keep it
    # exact: friendly names can match multiple senders and duplicate the data.
    shout.UserName=name
    shout.Display=ObjectDisplay.Hidden;listen.Display=ObjectDisplay.Hidden
    shout.Relevance=ObjectRelevance.Auxiliary
    selection.add(str(listen.InstanceId))
    for target in targets[1:]:
        Connections.Disconnect(source,target,None);assert Connections.Connect(listen,target,None)
    # Keep each receiver next to its first consumer inside the cluster.
    pivot=listen.Attributes.Pivot;anchor=targets[0].Attributes.Inlet
    listen.Attributes.Move(System.Single(anchor.X-100-pivot.X),System.Single(anchor.Y-pivot.Y))
    result['wireless'].append({'source':str(source.InstanceId),'shout':str(shout.InstanceId),'listen':str(listen.InstanceId),'name':name})
    for g in list(doc.Objects.PrimaryAndSecondary):
        if g.GetType().Name=='GroupObject' and str(g.InstanceId) not in selection and owner.InstanceId in list(g.ContentIds):g.AddContent(shout.InstanceId)
objects=[o for o in doc.Objects.PrimaryAndSecondary if o.ParentObject is None and str(o.InstanceId) in selection]
result['selected_ids']=sorted(selection)
System.IO.File.WriteAllText(os.path.join(root,'wireless-created.json'),json.dumps(result,indent=2,default=str))
cluster=doc.Methods.ClusterObjects(System.Array[IDocumentObject](objects),None)
assert cluster is not None,'Display graph could not be clustered'
cluster.UserName='Gradient Display and Labels';cluster.Display=ObjectDisplay.Hidden
p=cluster.Attributes.Pivot;cluster.Attributes.Move(System.Single(3020-p.X),System.Single(1080-p.Y))
for o,y in [(item(173),1040),(item(126),1280)]:
    p=o.Attributes.Pivot;o.Attributes.Move(System.Single(3300-p.X),System.Single(y-p.Y))
preview_group=next(o for o in doc.Objects.PrimaryAndSecondary if o.GetType().Name=='GroupObject' and unicode(o.UserName)=='Preview')
preview_group.AddContent(cluster.InstanceId)
preview_group.AddContent(mesh_preview.InstanceId)
for o in outside_previews:preview_group.AddContent(o.InstanceId)
result['moved_external_preview_ids']=[str(o.InstanceId) for o in outside_previews]
result['mesh_preview_id']=str(mesh_preview.InstanceId)
result['cluster']={'id':str(cluster.InstanceId),'inner_primary_count':len([o for o in cluster.InnerDocument.Objects.PrimaryAndSecondary if o.ParentObject is None]),
                   'input_count':len(list(cluster.Parameters.Inputs)),'output_count':len(list(cluster.Parameters.Outputs))}
assert result['cluster']['input_count']==0,'Wireless display has unexpected wired inputs'
valid=set(str(o.InstanceId) for o in doc.Objects.PrimaryAndSecondary);empty=[]
while True:
    gone=[]
    for g in list(doc.Objects.PrimaryAndSecondary):
        if g.GetType().Name=='GroupObject' and not(set(str(v) for v in g.ContentIds)&valid):gone.append(g)
    if not gone:break
    for g in gone:empty.append(str(g.InstanceId));valid.discard(str(g.InstanceId));doc.Objects.Remove(g)
    for g in list(doc.Objects.PrimaryAndSecondary):
        if g.GetType().Name=='GroupObject':
            for oid in empty:g.RemoveContent(System.Guid(oid))
result['removed_orphan_groups']=empty;result['superseded_display_objects']=sorted(removed)
solver(doc).Activity=original_solver_activity
editor=Editor.Instance;editor.Documents.Push(doc,None);Rhino.RhinoApp.Wait()
bitmap=editor.Canvas.DrawToBitmap();bitmap.Dispose()
for link in result['wireless']:
    source=doc.Objects.FindParameter(System.Guid(link['source']));shout=next(o for o in doc.Objects.PrimaryAndSecondary if str(o.InstanceId)==link['shout'])
    b=source.FoundingObject.Attributes.Bounds;s=shout.Attributes.Bounds
    target_top=source.Attributes.Outlet.Y+8
    if str(source.FoundingObject.InstanceId)==rows[120]['id']:target_top=b.Top-36
    shout.Attributes.Move(System.Single(b.Right+12-s.Left),System.Single(target_top-s.Top))
for g in doc.Objects.PrimaryAndSecondary:
    if g.GetType().Name=='GroupObject':g.Attributes.GetType().GetMethod('InvalidateLayout',flags).Invoke(g.Attributes,None)
def capture(name):
    boxes=[o.Attributes.Bounds for o in doc.Objects.PrimaryAndSecondary if o.ParentObject is None and o.Attributes is not None and(o.GetType().Name!='GroupObject' or list(o.Content))]
    x=min(b.Left for b in boxes)-40;y=min(b.Top for b in boxes)-40
    w=max(b.Right for b in boxes)+40-x;h=max(b.Bottom for b in boxes)+40-y
    bitmap=editor.Canvas.DrawToBitmap(RectangleF(x,y,w,h),int(w*.8),int(h*.8),True,True,True)
    bitmap.Save(os.path.join(root,name+'.png'),ImageFormat.Png);bitmap.Dispose()
    return boxes
boxes=capture('compact-overview')
left=min(b.Left for b in boxes);top=min(b.Top for b in boxes);width=max(b.Right for b in boxes)-left;height=max(b.Bottom for b in boxes)-top
frame=editor.Canvas.InnerBounds;zoom=min(1.,(frame.Width-48)/width,(frame.Height-48)/height)
editor.Canvas.Projection=Projection(PointF(frame.X+frame.Width/2-(left+width/2)*zoom,frame.Y+frame.Height/2-(top+height/2)*zoom),zoom)
parking=Document.NewInertDocument();editor.Documents.Push(parking,None);Rhino.RhinoApp.Wait();editor.Documents.Push(doc,None)
destination=os.path.join(repo,'development/gh2-layouts/scratch','07_Gradient_Map_Layout_Review','07_Gradient Map.Display Fixed.ghz')
assert DocumentIO(doc,False,False,True,False).SaveCopy(destination,FileContents.All,getattr(BackupMethod,'None'),None)
result['destination']=destination
doc.Close()
script=os.path.join(os.environ['NUCLEI_INTERFACE_TOOLS'],'gh2_gradient_display_verify.py')
exec(compile(open(script).read(),script,'exec'),globals())
