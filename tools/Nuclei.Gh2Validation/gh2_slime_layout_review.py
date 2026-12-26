"""Slime Intro layout-only pilot; never modifies inputs, values or source files."""
import shutil
from Grasshopper2.UI import Editor
from Grasshopper2.Parameters import IParameter
from Eto.Drawing import RectangleF,SizeF
evidence=os.path.join(repo,'development/gh2-validation/scratch','layout-slime-review-20261202')
SolutionServer.EnableSolutions=False
baseline=os.path.join(evidence,'01-before.ghz')
planfile=os.path.join(evidence,'layout-plan.json')
verify_only=result['mode']=='layoutcheck'
doc=reopen(json.load(open(planfile))['destination'] if verify_only else baseline)
editor=Editor.Instance;editor.Documents.Push(doc,None)
Rhino.RhinoApp.Wait()

def point(p):return [float(p.X),float(p.Y)]
def bounds(b):return [float(b.X),float(b.Y),float(b.Width),float(b.Height)]
def records(document):
    rows=[]
    for o in document.Objects.PrimaryAndSecondary:
        if o.ParentObject is not None or o.Attributes is None:continue
        row={'id':str(o.InstanceId),'type':str(o.GetType().Name),'name':str(o.UserName),'pivot':point(o.Attributes.Pivot),'bounds':bounds(o.Attributes.Bounds)}
        if hasattr(o,'Parameters'):
            row['inputs']=[{'id':str(p.InstanceId),'name':str(p.Nomen.Name),'sources':[str(i) for i in p.Inputs],'inlet':point(p.Attributes.Inlet)} for p in o.Parameters.Inputs]
            row['outputs']=[{'id':str(p.InstanceId),'name':str(p.Nomen.Name),'targets':[str(i) for i in p.Outputs],'outlet':point(p.Attributes.Outlet)} for p in o.Parameters.Outputs]
        if row['type']=='NumberSliderObject':row['number']={'value':str(o.InternalNumber.Value),'lower':str(o.InternalNumber.Lower),'upper':str(o.InternalNumber.Upper)}
        if row['type']=='GroupObject':row['content']=[str(i.InstanceId) for i in o.Content]
        if row['type']=='ToggleObject':row['toggle']=bool(o.ToggleState)
        rows.append(row)
    return rows

def capture(document,prefix):
    editor.Documents.Push(document,None);Rhino.RhinoApp.Wait()
    rows=records(document)
    valid=[r['bounds'] for r in rows if r['type']!='GroupObject' or r.get('content')]
    left=min(b[0] for b in valid)-60;top=min(b[1] for b in valid)-60
    right=max(b[0]+b[2] for b in valid)+60;bottom=max(b[1]+b[3] for b in valid)+60
    region=RectangleF(left,top,right-left,bottom-top)
    def image(name,region,width,height):
        bitmap=editor.Canvas.DrawToBitmap(region,int(width),int(height),True,True,True)
        bitmap.Save(os.path.join(root,prefix+'-'+name+'.png'),ImageFormat.Png);bitmap.Dispose()
    scale=min(1.,1800/(right-left));image('overview',region,(right-left)*scale,(bottom-top)*scale)
    for name,x,width in [('inputs',left,min(600,right-left)),('settings',530,min(610,right-left)),('solver',max(left,right-670),min(670,right-left))]:
        image(name,RectangleF(x,top,width,bottom-top),width*1.35,(bottom-top)*1.35)
    return rows

before=records(doc);result['layout_before']=capture(doc,'before')
System.IO.File.WriteAllText(os.path.join(root,'layout-before.json'),json.dumps(before,indent=2))

# Read the actual GH1 original without solving or saving it.
from GH_IO.Serialization import GH_Archive
from Grasshopper.Kernel import GH_Document
old=GH_Document();old.Enabled=False
archive=GH_Archive();gh1path=os.path.join(repo,'examples','v4','01_Slime Intro.gh')
if not archive.ReadFromFile(gh1path) or not archive.ExtractObject(old,'Definition'):raise Exception('GH1 original read failed')
gh1=[]
for o in old.Objects:
    row={'id':str(o.InstanceGuid),'type':str(o.GetType().Name),'name':str(o.NickName),'pivot':point(o.Attributes.Pivot),'bounds':bounds(o.Attributes.Bounds)}
    if hasattr(o,'Params'):row['inputs']=[{'name':str(p.Name),'sources':[str(s.InstanceGuid) for s in p.Sources]} for p in o.Params.Input]
    if hasattr(o,'Slider'):row['slider']={'value':str(o.Slider.Value),'lower':str(o.Slider.Minimum),'upper':str(o.Slider.Maximum)}
    if hasattr(o,'ObjectIDs'):row['content']=[str(i) for i in o.ObjectIDs]
    gh1.append(row)
System.IO.File.WriteAllText(os.path.join(root,'gh1-workflow.json'),json.dumps(gh1,indent=2))
old.Dispose()

if os.path.exists(planfile) and not verify_only:
    plan=json.load(open(planfile));byid={str(o.InstanceId):o for o in doc.Objects.PrimaryAndSecondary}
    result['layout_moves']=[];result['removed_groups']=[]
    for oid in plan.get('remove_groups',[]):
        group=byid[oid]
        if group.GetType().Name!='GroupObject' or len(list(group.Content))!=0:raise Exception('Refusing to remove nonempty group '+oid)
        result['removed_groups'].append({'id':oid,'name':str(group.UserName),'content':[]})
        doc.Objects.Remove(group)
    for oid,name in plan.get('labels',{}).items():byid[oid].UserName=name
    # Bounds are cached until the canvas lays out the new control names.
    # Measure after rendering rather than applying a stale width repeatedly.
    capture(doc,'labels')
    for attempt in range(3):
        for oid in plan.get('sliders',[]):
            obj=byid[oid];attrs=obj.Attributes
            iface=attrs.GetType().GetInterface('Grasshopper2.Doc.Attributes.IResizableAttributes')
            if iface is None:raise Exception('Slider resizing unavailable')
            actual=attrs.Bounds;size=iface.GetProperty('Size').GetValue(attrs,None)
            iface.GetProperty('Size').SetValue(attrs,SizeF(float(size.Width)+plan['slider_width']-float(actual.Width),plan['slider_height']),None)
        capture(doc,'sizing-'+str(attempt))
        if all(abs(byid[oid].Attributes.Bounds.Width-plan['slider_width'])<.1 for oid in plan['sliders']):break
    else:raise Exception('Could not establish uniform slider widths')
    for oid,target in plan.get('positions',{}).items():
        obj=byid[oid];p=obj.Attributes.Pivot
        result['layout_moves'].append({'id':oid,'before':point(p),'after':target})
        obj.Attributes.Move(System.Single(target[0]-float(p.X)),System.Single(target[1]-float(p.Y)))
    for oid,edge in plan.get('right_edges',{}).items():
        obj=byid[oid];obj.Attributes.Move(System.Single(edge-float(obj.Attributes.Bounds.Right)),System.Single(0))
    capture(doc,'positioned')
    destination=plan['destination']
    if not DocumentIO(doc,False,False,True,False).SaveCopy(destination,FileContents.All,getattr(BackupMethod,'None'),None):raise Exception('Full review save failed')
    doc.Close();doc=reopen(destination)
    result['layout_after']=capture(doc,'after')
    System.IO.File.WriteAllText(os.path.join(root,'layout-after.json'),json.dumps(result['layout_after'],indent=2))
    result['layout_output']=destination
elif verify_only:
    result['layout_after']=capture(doc,'review')
    System.IO.File.WriteAllText(os.path.join(root,'layout-after.json'),json.dumps(result['layout_after'],indent=2))
    result['layout_output']=json.load(open(planfile))['destination']
doc.Close()
