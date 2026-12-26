"""Definition 02 presentation-only layout, disabled solver, explicit identity plan."""
from Grasshopper2.UI import Editor
from Grasshopper2.Eto.Drawing import OpenColor
from Grasshopper2.SpecialObjects import GroupObject
from Eto.Drawing import RectangleF,SizeF
evidence_name='user-layout-corrections-20261202' if result['mode']=='userlayoutcheck' else 'layout-02-spacing-20261202' if result['mode']=='networkspacing' else 'layout-02-review-20261202'
if result['mode'] in ('complexinspect','complexlayout'):evidence_name='layout-03-review-20261202'
if result['mode'] in ('growthinspect','growthlayout'):evidence_name='layout-04-review-20261203'
if result['mode'] in ('growth2inspect','growth2layout'):evidence_name='layout-05-review-20261203'
if result['mode'] in ('populationsinspect','populationslayout'):evidence_name='layout-06-review-20261203'
if result['mode'] in ('gradientinspect','gradientlayout'):evidence_name='layout-07-review-20261203'
if result['mode'] in ('cityinspect','citylayout','citypopinspect','citypoplayout'):evidence_name='layout-08-review-20261203'
if result['mode'] in ('citypopinspect','citypoplayout'):evidence_name='layout-09-review-20261203'

evidence=os.path.join(repo,'development/gh2-validation/scratch',evidence_name)
plan_path=os.path.join(evidence,'layout-plan.json')
capture_plan=json.load(open(plan_path)) if os.path.exists(plan_path) else {}
SolutionServer.EnableSolutions=False
doc=reopen(os.path.join(evidence,'02-before.ghz'))
editor=Editor.Instance;editor.Documents.Push(doc,None);Rhino.RhinoApp.Wait()
def point(p):return [float(p.X),float(p.Y)]
def box(b):return [float(b.X),float(b.Y),float(b.Width),float(b.Height)]
def records():
    rows=[]
    for o in doc.Objects.PrimaryAndSecondary:
        if o.ParentObject is not None or o.Attributes is None:continue
        row={'id':str(o.InstanceId),'type':str(o.GetType().Name),'name':unicode(o.UserName),'nomen':unicode(o.Nomen.Name),'pivot':point(o.Attributes.Pivot),'bounds':box(o.Attributes.Bounds)}
        if hasattr(o,'Parameters'):
            row['inputs']=[{'id':str(p.InstanceId),'name':unicode(p.Nomen.Name),'sources':[str(i) for i in p.Inputs],'point':point(p.Attributes.Inlet)} for p in o.Parameters.Inputs]
            row['outputs']=[{'id':str(p.InstanceId),'name':unicode(p.Nomen.Name),'targets':[str(i) for i in p.Outputs],'point':point(p.Attributes.Outlet)} for p in o.Parameters.Outputs]
        else:
            if hasattr(o,'Inputs'):row['sources']=[str(i) for i in o.Inputs]
            if hasattr(o,'Outputs'):row['targets']=[str(i) for i in o.Outputs]
            if hasattr(o.Attributes,'Inlet'):row['input_point']=point(o.Attributes.Inlet)
            if hasattr(o.Attributes,'Outlet'):row['output_point']=point(o.Attributes.Outlet)
        if row['type']=='GroupObject':row.update({'members':[str(p.InstanceId) for p in o.Content],'stored_members':[str(i) for i in o.ContentIds],'colour':str(o.GroupColour)})
        if row['type']=='NumberSliderObject':row['number']={'value':str(o.InternalNumber.Value),'lower':str(o.InternalNumber.Lower),'upper':str(o.InternalNumber.Upper)}
        if row['type']=='ToggleObject':row['toggle']=bool(o.ToggleState)
        if row['type']=='ValueListObject':
            row['mode']=str(o.Mode) if hasattr(o,'Mode') else 'See saved Mode field'
        rows.append(row)
    return rows
def capture(prefix,reading=False):
    editor.Documents.Push(doc,None);Rhino.RhinoApp.Wait()
    rows=records();valid=[r['bounds'] for r in rows if r['type']!='GroupObject' or r['members']]
    left=min(b[0] for b in valid)-45;top=min(b[1] for b in valid)-45
    right=max(b[0]+b[2] for b in valid)+45;bottom=max(b[1]+b[3] for b in valid)+45
    def image(name,x,y,w,h,scale):
        bitmap=editor.Canvas.DrawToBitmap(RectangleF(x,y,w,h),int(w*scale),int(h*scale),True,True,True)
        bitmap.Save(os.path.join(root,prefix+'-'+name+'.png'),ImageFormat.Png);bitmap.Dispose()
    image('overview',left,top,right-left,bottom-top,min(1.,3000/(right-left)))
    rows=records()
    focus=[r for r in rows if r['id'] in capture_plan.get('focus_groups',{}).values()]
    if result['mode'] in ('complexlayout','growthlayout','growth2layout','populationslayout','gradientlayout','citylayout','citypoplayout') and prefix!='review':focus=[]
    if focus:
        geometry_ids=capture_plan.get('geometry_groups')
        geometry=focus if geometry_ids is None else [row for row in focus if row['id'] in geometry_ids]
        fl=min(r['bounds'][0] for r in geometry)-30;ft=min(r['bounds'][1] for r in geometry)-30
        fr=max(r['bounds'][0]+r['bounds'][2] for r in geometry)+30;fb=max(r['bounds'][1]+r['bounds'][3] for r in geometry)+30
        image('geometry',fl,ft,fr-fl,fb-ft,1.15)
        for label,oid in capture_plan['focus_groups'].items():
            r=next(r for r in rows if r['id']==oid);x,y,w,h=r['bounds'];image(label,x-25,y-25,w+50,h+50,1.4)
    if prefix=='review':
        for label,region in capture_plan.get('regions',{}).items():image(label,*region)
    if reading:
        index=0;x=left
        while x<right:
            image('reading-'+str(index),x,top,min(1050,right-x),bottom-top,1.1);index+=1;x+=950
    return rows
result['layout_before']=capture('before',result['mode']=='userlayoutcheck')
System.IO.File.WriteAllText(os.path.join(root,'layout-before.json'),json.dumps(result['layout_before'],indent=2))
if result['mode'] in ('growth2inspect','growth2layout','populationsinspect','populationslayout','gradientinspect','gradientlayout','cityinspect','citylayout','citypopinspect','citypoplayout'):
    from GH_IO.Serialization import GH_Archive
    from Grasshopper.Kernel import GH_Document
    old=GH_Document();old.Enabled=False;archive=GH_Archive()
    reference='06_Multiple Populations.gh' if result['mode'].startswith('populations') else '05_Growth 2.gh'
    if result['mode'].startswith('gradient'):reference='07_Gradient Map.gh'
    if result['mode'].startswith('city'):reference='08_City Map.gh'
    if result['mode'].startswith('citypop'):reference='09_City Map + Multiple Populations.gh'
    if not archive.ReadFromFile(os.path.join(repo,'examples','v4',reference)) or not archive.ExtractObject(old,'Definition'):raise Exception('GH1 original read failed')
    gh1=[]
    for o in old.Objects:
        row={'id':str(o.InstanceGuid),'type':str(o.GetType().Name),'name':unicode(o.Name),'label':unicode(o.NickName),'pivot':point(o.Attributes.Pivot),'bounds':box(o.Attributes.Bounds)}
        if hasattr(o,'Params'):row['inputs']=[{'name':unicode(p.Name),'sources':[str(s.InstanceGuid) for s in p.Sources]} for p in o.Params.Input]
        if hasattr(o,'ObjectIDs'):row.update({'members':[str(i) for i in o.ObjectIDs],'colour':str(o.Colour.ToArgb())})
        gh1.append(row)
    def safe_gh1(v):
        if isinstance(v,(str,unicode,System.String)):
            # IronPython's JSON encoder can re-coerce CLR strings to cp1252
            # bytes. Preserve non-ASCII symbols explicitly in this inventory.
            return ''.join(c if ord(c)<128 else '[U+%04X]'%ord(c) for c in v)
        if isinstance(v,dict):return {safe_gh1(k):safe_gh1(x) for k,x in v.items()}
        if isinstance(v,list):return [safe_gh1(x) for x in v]
        return v
    System.IO.File.WriteAllText(os.path.join(evidence,'gh1-workflow.json'),json.dumps(safe_gh1(gh1),indent=2,encoding='cp1252'))
    if result['mode'].startswith(('gradient','city')):
        script=os.path.join(os.environ['NUCLEI_INTERFACE_TOOLS'],'gh1_canvas_reference.py')
        exec(compile(open(script).read(),script,'exec'),globals())
    old.Dispose()
if result['mode'] in ('complexlayout','growthlayout','growth2layout','populationslayout','gradientlayout','citylayout','citypoplayout'):
    script=os.path.join(os.environ['NUCLEI_INTERFACE_TOOLS'],'gh2_complex_layout_review.py')
    exec(compile(open(script).read(),script,'exec'),globals())
if result['mode'] in ('networklayout','networkspacing'):
    plan=json.load(open(plan_path))
    byid={str(o.InstanceId):o for o in doc.Objects.PrimaryAndSecondary}
    result['removed_groups']=[]
    for oid in plan.get('remove_groups',[]):
        group=byid[oid]
        if group.GetType().Name!='GroupObject' or len(list(group.Content))!=0:raise Exception('Nonempty group removal refused')
        result['removed_groups'].append({'id':oid,'name':unicode(group.UserName),'stored_members':[str(i) for i in group.ContentIds]})
        doc.Objects.Remove(group)
    for oid,name in plan.get('labels',{}).items():byid[oid].UserName=name
    capture('labelled')
    for attempt in range(3):
        for oid in plan.get('sliders',[]):
            attrs=byid[oid].Attributes;iface=attrs.GetType().GetInterface('Grasshopper2.Doc.Attributes.IResizableAttributes')
            size=iface.GetProperty('Size').GetValue(attrs,None)
            iface.GetProperty('Size').SetValue(attrs,SizeF(float(size.Width)+plan['slider_width']-float(attrs.Bounds.Width),22),None)
        capture('sized-'+str(attempt))
        if all(abs(byid[oid].Attributes.Bounds.Width-plan['slider_width'])<.1 for oid in plan['sliders']):break
    else:raise Exception('Slider widths did not converge')
    for oid,p in plan.get('positions',{}).items():
        obj=byid[oid]
        if obj.GetType().Name=='ToggleObject':obj.Attributes.Pivot=PointF(p[0],p[1])
        else:
            old=obj.Attributes.Pivot;obj.Attributes.Move(System.Single(p[0]-old.X),System.Single(p[1]-old.Y))
    capture('moved')
    # This host's floating toggle applies movement to both its bounds and pivot.
    # Measure after layout, correct the observed response, and verify on reopen.
    for oid,target in plan.get('positions',{}).items():
        obj=byid[oid]
        if obj.GetType().Name!='ToggleObject':continue
        gain_x=gain_y=2.0
        for attempt in range(3):
            previous=obj.Attributes.Pivot
            dx=target[0]-float(previous.X);dy=target[1]-float(previous.Y)
            if abs(dx)<1.1 and abs(dy)<1.1:break
            step_x=dx/gain_x;step_y=dy/gain_y
            obj.Attributes.Move(System.Single(step_x),System.Single(step_y))
            capture('toggle-snap-'+str(attempt))
            current=obj.Attributes.Pivot
            if abs(step_x)>.1 and abs(current.X-previous.X)>.1:gain_x=float(current.X-previous.X)/step_x
            if abs(step_y)>.1 and abs(current.Y-previous.Y)>.1:gain_y=float(current.Y-previous.Y)/step_y
    for oid,right in plan.get('right_edges',{}).items():
        obj=byid[oid];obj.Attributes.Move(System.Single(right-float(obj.Attributes.Bounds.Right)),System.Single(0))
    for oid,colour in plan.get('colours',{}).items():byid[oid].GroupColour=System.Enum.Parse(clr.GetClrType(OpenColor.Family),colour)
    result['new_groups']=[]
    for item in plan.get('new_groups',[]):
        group=GroupObject();group.UserName=item['name'];group.GroupColour=System.Enum.Parse(clr.GetClrType(OpenColor.Family),item['colour'])
        doc.Objects.Add(group,PointF(0,0))
        for oid in item['members']:
            if oid not in byid:raise Exception('Missing group member '+oid)
            group.AddContent(System.Guid(oid))
        result['new_groups'].append({'id':str(group.InstanceId),'name':item['name'],'colour':item['colour'],'members':item['members']})
    capture('positioned')
    destination=plan['destination']
    if not DocumentIO(doc,False,False,True,False).SaveCopy(destination,FileContents.All,getattr(BackupMethod,'None'),None):raise Exception('Review save failed')
    doc.Close()
    from System.IO.Compression import ZipFile,ZipArchiveMode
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
    if result['mode']=='networkspacing':
        final_rows={r['id']:r for r in result['layout_after']}
        for oid,target in plan['positions'].items():
            actual=final_rows[oid]
            if abs(actual['pivot'][1]-target[1])>1.1:raise Exception('Reopened vertical alignment differs: '+oid)
            if oid not in plan['right_edges'] and abs(actual['pivot'][0]-target[0])>1.1:raise Exception('Reopened horizontal alignment differs: '+oid)
        for oid,target in plan['right_edges'].items():
            b=final_rows[oid]['bounds']
            if abs(b[0]+b[2]-target)>1.1:raise Exception('Reopened right edge differs: '+oid)
    System.IO.File.WriteAllText(os.path.join(root,'layout-after.json'),json.dumps(result['layout_after'],indent=2))
    result['review_path']=destination
doc.Close()
