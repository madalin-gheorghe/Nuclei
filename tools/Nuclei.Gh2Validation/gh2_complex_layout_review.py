"""Definition 03 review: explicit presentation plan with one authorized Run control."""
from Grasshopper2.Parameters.Special import ToggleObject, ValueListMode
from System.IO.Compression import ZipFile, ZipArchiveMode
plan=json.load(open(plan_path))
byid={str(o.InstanceId):o for o in doc.Objects.PrimaryAndSecondary}
result['removed_groups']=[]
for oid in plan['remove_groups']:
    g=byid[oid]
    if g.GetType().Name!='GroupObject' or list(g.Content):raise Exception('Refusing nonempty group removal')
    result['removed_groups'].append({'id':oid,'name':unicode(g.UserName),'stored_members':[str(i) for i in g.ContentIds]})
    doc.Objects.Remove(g)
for oid,name in plan['labels'].items():byid[oid].UserName=name
for oid,colour in plan['colours'].items():byid[oid].GroupColour=System.Enum.Parse(clr.GetClrType(OpenColor.Family),colour)
for oid,members in plan.get('group_additions',{}).items():
    for member in members:byid[oid].AddContent(System.Guid(member))
for oid in plan['value_lists']:byid[oid].Mode=ValueListMode.ShowAll
capture('labelled')
def resize(obj,w,h):
    attrs=obj.Attributes;iface=attrs.GetType().GetInterface('Grasshopper2.Doc.Attributes.IResizableAttributes')
    prop=iface.GetProperty('Size');size=prop.GetValue(attrs,None)
    prop.SetValue(attrs,SizeF(float(size.Width)+w-float(attrs.Bounds.Width),float(size.Height)+h-float(attrs.Bounds.Height)),None)
for attempt in range(3):
    for oid in plan['sliders']:resize(byid[oid],263,22)
    for oid,size in plan['value_lists'].items():resize(byid[oid],size[0],size[1])
    for oid,size in plan.get('sizes',{}).items():resize(byid[oid],size[0],size[1])
    capture('sized-'+str(attempt))
for oid,p in plan['positions'].items():
    o=byid[oid];old=o.Attributes.Pivot;o.Attributes.Move(System.Single(p[0]-old.X),System.Single(p[1]-old.Y))
capture('placed')
for oid,right in plan['right_edges'].items():
    o=byid[oid];o.Attributes.Move(System.Single(right-float(o.Attributes.Bounds.Right)),System.Single(0))
capture('aligned')
s=byid[plan['solver']];run=ToggleObject();run.UserName='Run';run.ToggleState=False
doc.Objects.Add(run,PointF(0,0));byid[str(run.InstanceId)]=run
if list(list(s.Parameters.Inputs)[1].Inputs):raise Exception('Existing Run source must be preserved')
if not Connections.Connect(run,list(s.Parameters.Inputs)[1],None):raise Exception('Run connection failed')
result['new_run']={'id':str(run.InstanceId),'solver':str(s.InstanceId),'input_index':1,'state':False}
result['new_groups']=[]
for item in plan['new_groups']:
    g=GroupObject();g.UserName=item['name'];g.GroupColour=System.Enum.Parse(clr.GetClrType(OpenColor.Family),item['colour']);doc.Objects.Add(g,PointF(0,0))
    for oid in item['members']:g.AddContent(System.Guid(oid))
    result['new_groups'].append({'id':str(g.InstanceId),'name':item['name'],'colour':item['colour'],'members':item['members']})
    capture_plan.setdefault('focus_groups',{})[item['name'].lower()]=str(g.InstanceId)
capture('controls')
def move_exact(o,x=None,y=None,tolerance=.01):
    # Native toggle movement has a different gain; measure it rather than assume.
    gainx=gainy=1.0
    for n in range(5):
        old=o.Attributes.Pivot;dx=0 if x is None else x-float(old.X);dy=0 if y is None else y-float(old.Y)
        if abs(dx)<=tolerance and abs(dy)<=tolerance:return
        sx=dx/gainx;sy=dy/gainy;o.Attributes.Move(System.Single(sx),System.Single(sy));capture('snap')
        now=o.Attributes.Pivot
        if abs(sx)>.01 and abs(now.X-old.X)>.01:gainx=float(now.X-old.X)/sx
        if abs(sy)>.01 and abs(now.Y-old.Y)>.01:gainy=float(now.Y-old.Y)/sy
    if (x is not None and abs(o.Attributes.Pivot.X-x)>tolerance) or (y is not None and abs(o.Attributes.Pivot.Y-y)>tolerance):raise Exception('Move did not converge: '+str(o.InstanceId)+' target '+str((x,y))+' actual '+str(o.Attributes.Pivot))
reset=byid[plan['reset']]
for oid,p in plan['positions'].items():
    if byid[oid].GetType().Name=='ToggleObject':move_exact(byid[oid],p[0],p[1])
for obj,index in [(reset,0),(run,1)]:
    inlet=list(s.Parameters.Inputs)[index].Attributes.Inlet
    move_exact(obj,plan['toggle_right']+55*index,float(inlet.Y))
# Single-control connections and selected main workflow wires use actual port coordinates.
for pair in plan['horizontal_pairs']:
    source=byid[pair['source']];target=byid[pair['target']]
    out=source.Attributes.Outlet if 'output' not in pair else list(source.Parameters.Outputs)[pair['output']].Attributes.Outlet
    inlet=target.Attributes.Inlet if 'input' not in pair else list(target.Parameters.Inputs)[pair['input']].Attributes.Inlet
    mover=source if pair.get('move','source')=='source' else target
    delta=float(inlet.Y-out.Y) if mover is source else float(out.Y-inlet.Y)
    move_exact(mover,y=float(mover.Attributes.Pivot.Y)+delta,tolerance=pair.get('rounding_tolerance',.01))
capture('positioned')
if result['mode'] in ('gradientlayout','citylayout','citypoplayout'):
    from Grasshopper2.Doc import ObjectDisplay
    from Grasshopper2.UI.Flex import Projection
    for stack in plan.get('control_stacks',[]):
        target=list(byid[stack['component']].Parameters.Inputs)[stack['input']].Attributes.Inlet
        for n,oid in enumerate(stack['ids']):
            obj=byid[oid];outlet=obj.Attributes.Outlet
            move_exact(obj,y=float(obj.Attributes.Pivot.Y)+float(target.Y)+n*stack['spacing']-float(outlet.Y))
    # Main workflow alignment can shift the solver; finish its toggles last.
    for obj,index in [(reset,0),(run,1)]:
        inlet=list(s.Parameters.Inputs)[index].Attributes.Inlet
        move_exact(obj,plan['toggle_right']+55*index,float(inlet.Y))
    visible=set(plan['visible_preview_ids'])
    from Grasshopper2.Doc import ObjectRelevance
    for oid in plan.get('auxiliary_ids',[]):byid[oid].Relevance=ObjectRelevance.Auxiliary
    for obj in doc.Objects.PrimaryAndSecondary:
        if obj.ParentObject is None:obj.Display=ObjectDisplay.Visible if str(obj.InstanceId) in visible else ObjectDisplay.Hidden
    capture('presentation')
    bounds=[r['bounds'] for r in records() if r['type']!='GroupObject' or r['members']]
    left=min(b[0] for b in bounds);top=min(b[1] for b in bounds)
    width=max(b[0]+b[2] for b in bounds)-left;height=max(b[1]+b[3] for b in bounds)-top
    frame=editor.Canvas.InnerBounds;zoom=min(1.,(frame.Width-48)/width,(frame.Height-48)/height)
    editor.Canvas.Projection=Projection(PointF(frame.X+frame.Width/2-(left+width/2)*zoom,frame.Y+frame.Height/2-(top+height/2)*zoom),zoom)
    parking=Document.NewInertDocument();editor.Documents.Push(parking,None);Rhino.RhinoApp.Wait()
    result['saved_zoom']=float(doc.Projection.Item2)
    editor.Documents.Push(doc,None);Rhino.RhinoApp.Wait()
destination=plan['destination']
if not DocumentIO(doc,False,False,True,False).SaveCopy(destination,FileContents.All,getattr(BackupMethod,'None'),None):raise Exception('Save failed')
doc.Close()
source_zip=ZipFile.OpenRead(os.path.join(evidence,'02-before.ghz'));target_zip=ZipFile.Open(destination,ZipArchiveMode.Update)
try:
    for entry in source_zip.Entries:
        if entry.FullName in ('Document.root','Requirements.root','canvas.png','version'):continue
        previous=target_zip.GetEntry(entry.FullName)
        if previous is not None:previous.Delete()
        target=target_zip.CreateEntry(entry.FullName);a=entry.Open();b=target.Open()
        try:a.CopyTo(b)
        finally:a.Dispose();b.Dispose()
finally:source_zip.Dispose();target_zip.Dispose()
doc=reopen(destination);result['layout_after']=capture('review',True)
if result['mode'] in ('gradientlayout','citylayout','citypoplayout'):
    frame=editor.Canvas.VisibleFrame
    bounds=[r['bounds'] for r in result['layout_after'] if r['type']!='GroupObject' or r['members']]
    result['whole_definition_visible']=all(frame.Left<=b[0]+.1 and frame.Top<=b[1]+.1 and frame.Right>=b[0]+b[2]-.1 and frame.Bottom>=b[1]+b[3]-.1 for b in bounds)
    if not result['whole_definition_visible']:raise Exception('Saved opening view crops the definition')
    bitmap=editor.Canvas.DrawToBitmap(frame,int(editor.Canvas.InnerBounds.Width),int(editor.Canvas.InnerBounds.Height),True,True,True)
    bitmap.Save(os.path.join(root,'review-opening.png'),ImageFormat.Png);bitmap.Dispose()
System.IO.File.WriteAllText(os.path.join(root,'layout-after.json'),json.dumps(result['layout_after'],indent=2))
rows={r['id']:r for r in result['layout_after']}
checks=[]
for pair in plan['horizontal_pairs']:
    a=rows[pair['source']];b=rows[pair['target']]
    ay=a['output_point'][1] if 'output' not in pair else a['outputs'][pair['output']]['point'][1]
    by=b['input_point'][1] if 'input' not in pair else b['inputs'][pair['input']]['point'][1]
    checks.append({'source':pair['source'],'target':pair['target'],'delta':abs(ay-by),'rounding_tolerance':pair.get('rounding_tolerance',.01)})
    if abs(ay-by)>pair.get('rounding_tolerance',.01):raise Exception('Horizontal alignment not preserved')
for oid in plan['sliders']:
    b=rows[oid]['bounds']
    if abs(b[2]-263)>.01 or abs(b[3]-22)>.01:raise Exception('Slider dimensions changed')
for oid in plan['value_lists']:
    if rows[oid]['mode']!='ShowAll':raise Exception('Value list not expanded')
for index,oid in [(0,plan['reset']),(1,str(run.InstanceId))]:
    a=rows[oid];b=rows[plan['solver']]['inputs'][index]
    if abs(a['output_point'][1]-b['point'][1])>.01:raise Exception('Toggle wire not horizontal')
if rows[str(run.InstanceId)]['name']!='Run' or rows[str(run.InstanceId)]['toggle']:raise Exception('Run control changed')
result['exact_horizontal_checks']=checks;result['review_path']=destination
