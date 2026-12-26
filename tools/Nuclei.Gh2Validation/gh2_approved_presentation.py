"""Preview/view-only updates on frozen approved definitions; never solve."""
from Grasshopper2.UI import Editor
from Grasshopper2.Doc import ObjectDisplay,FileContents,BackupMethod
from Grasshopper2.UI.Flex import Projection
from Eto.Drawing import RectangleF,Size,ImageFormat
from System.IO.Compression import ZipFile,ZipArchiveMode
e=os.path.join(repo,'development/gh2-validation/scratch','approved-presentation-20261203')
cases=json.load(open(os.path.join(e,'cases.json')))
SolutionServer.EnableSolutions=False
editor=Editor.Instance
api={}
for name,obj in [('editor',editor),('canvas',editor.Canvas)]:
    api[name]={'properties':[str(p)+' writable='+str(p.CanWrite) for p in obj.GetType().GetProperties(flags|BindingFlags.Static)],
               'methods':[str(m) for m in obj.GetType().GetMethods(flags|BindingFlags.Static) if any(w in m.Name.lower() for w in ('zoom','frame','fit','project'))]}
System.IO.File.WriteAllText(os.path.join(root,'api.json'),json.dumps(api,indent=2))
result['cases']=[]
parking=Document.NewInertDocument()
preview_types={'Gh2VoxelPreviewComponent','ParticleTrailPreview','Gh2ParticlePreviewComponent'}
expected=json.load(open(os.path.join(e,'native-result.json'))) if result['mode']=='approvedviewverify' else None
def bbox(document):
    objects=[o for o in document.Objects.PrimaryAndSecondary if o.ParentObject is None and o.Attributes is not None
             and (o.GetType().Name!='GroupObject' or list(o.Content))]
    boxes=[o.Attributes.Bounds for o in objects]
    x=min(b.Left for b in boxes);y=min(b.Top for b in boxes)
    return RectangleF(x,y,max(b.Right for b in boxes)-x,max(b.Bottom for b in boxes)-y)
def values(p):
    origin=p.Origin if hasattr(p,'Origin') else p.Item1
    zoom=p.Zoom if hasattr(p,'Zoom') else p.Item2
    return {'origin':[float(origin.X),float(origin.Y)],'zoom':float(zoom)}
def contains(a,b):return a.Left<=b.Left+.1 and a.Top<=b.Top+.1 and a.Right>=b.Right-.1 and a.Bottom>=b.Bottom-.1
def snapshot(document):
    return [{'id':str(o.InstanceId),'type':str(o.GetType().Name),'display':str(o.Display),'primary':o.ParentObject is None} for o in document.Objects.PrimaryAndSecondary]
for case in cases:
    System.IO.File.WriteAllText(os.path.join(root,'progress.json'),json.dumps({'case':case['name']}))
    doc=reopen(case['destination'] if expected is not None else case['baseline'])
    row={'name':case['name'],'source_projection':values(doc.Projection),'before':snapshot(doc)}
    if result['mode']=='approvedviewupdate':
        allowed=[o for o in doc.Objects.PrimaryAndSecondary if o.ParentObject is None and o.GetType().Name in preview_types
                 and list(list(o.Parameters.Inputs)[0].Inputs)]
        for obj in doc.Objects.PrimaryAndSecondary:
            if obj.ParentObject is None:obj.Display=ObjectDisplay.Hidden
        for obj in allowed:obj.Display=ObjectDisplay.Visible
        row['allowed_preview_ids']=[str(o.InstanceId) for o in allowed]
        editor.Documents.Push(doc,None);Rhino.RhinoApp.Wait()
        # Layout once before fitting; bounds include the native labels/group headers.
        bmp=editor.Canvas.DrawToBitmap();bmp.Dispose()
        focus=bbox(doc);frame=editor.Canvas.InnerBounds
        inset=RectangleF(frame.X+24,frame.Y+24,frame.Width-48,frame.Height-48)
        # Use the measured affine transform directly. This host's SetFrame
        # helper fits its rectangles in the opposite order to its XML docs.
        zoom=min(1.,float(inset.Width)/focus.Width,float(inset.Height)/focus.Height)
        target_projection=Projection(PointF(inset.X+inset.Width/2-(focus.X+focus.Width/2)*zoom,
                                           inset.Y+inset.Height/2-(focus.Y+focus.Height/2)*zoom),zoom)
        editor.Canvas.Projection=target_projection
        for attempt in range(30):
            Rhino.RhinoApp.Wait()
            bmp=editor.Canvas.DrawToBitmap();bmp.Dispose()
            if contains(editor.Canvas.VisibleFrame,focus):break
            System.Threading.Thread.Sleep(20)
        row['fitted_canvas']=values(editor.Canvas.Projection)
        row['fitted_visible']=str(editor.Canvas.VisibleFrame)
        if not contains(editor.Canvas.VisibleFrame,focus):
            System.IO.File.WriteAllText(os.path.join(root,'fit-diagnostic.json'),json.dumps({'focus':str(focus),'frame':str(frame),'inset':str(inset),'target':values(target_projection),'actual':values(editor.Canvas.Projection),'visible':str(editor.Canvas.VisibleFrame)},indent=2))
            raise Exception('Extents fit failed: '+case['name'])
        # Switching documents commits the current canvas projection to its document.
        editor.Documents.Push(parking,None);Rhino.RhinoApp.Wait()
        row['saved_projection']=values(doc.Projection)
        editor.Documents.Push(doc,None);Rhino.RhinoApp.Wait()
        if not DocumentIO(doc,False,False,True,False).SaveCopy(case['destination'],FileContents.All,getattr(BackupMethod,'None'),None):raise Exception('Save failed')
        doc.Close()
        # Restore nonpresentation assets byte-for-byte from the source archive.
        source=ZipFile.OpenRead(case['baseline']);target=ZipFile.Open(case['destination'],ZipArchiveMode.Update)
        try:
            for entry in source.Entries:
                if entry.FullName in ('Document.root','canvas.png','version'):continue
                previous=target.GetEntry(entry.FullName)
                if previous is not None:previous.Delete()
                copy=target.CreateEntry(entry.FullName);a=entry.Open();b=copy.Open()
                try:a.CopyTo(b)
                finally:a.Dispose();b.Dispose()
        finally:source.Dispose();target.Dispose()
        doc=reopen(case['destination']);row['reopened_projection']=values(doc.Projection)
        editor.Documents.Push(doc,None);Rhino.RhinoApp.Wait()
        row['after']=snapshot(doc);row['reopened_visible']=str(editor.Canvas.VisibleFrame)
        row['whole_definition_visible']=contains(editor.Canvas.VisibleFrame,bbox(doc))
        if not row['whole_definition_visible']:raise Exception('Reopened view crops the definition: '+case['name'])
        for obj in doc.Objects.PrimaryAndSecondary:
            before=next(v for v in row['before'] if v['id']==str(obj.InstanceId))
            expected_display=('Visible' if str(obj.InstanceId) in row['allowed_preview_ids'] else 'Hidden') if obj.ParentObject is None else before['display']
            if str(obj.Display)!=expected_display:raise Exception('Preview flag did not persist: '+str(obj.InstanceId))
        bitmap=editor.Canvas.DrawToBitmap(editor.Canvas.VisibleFrame,int(editor.Canvas.InnerBounds.Width),int(editor.Canvas.InnerBounds.Height),True,True,True);bitmap.Save(os.path.join(root,case['name'][:2]+'-opening.png'),ImageFormat.Png);bitmap.Dispose()
    if expected is not None:
        editor.Documents.Push(doc,None);Rhino.RhinoApp.Wait()
        row['whole_definition_visible']=contains(editor.Canvas.VisibleFrame,bbox(doc))
        if not row['whole_definition_visible']:raise Exception('Opening view crops '+case['name'])
        editor.Title='Approved opening check - '+case['name']
        bitmap=editor.Canvas.DrawToBitmap(editor.Canvas.VisibleFrame,int(editor.Canvas.InnerBounds.Width),int(editor.Canvas.InnerBounds.Height),True,True,True)
        bitmap.Save(os.path.join(root,case['name'][:2]+'-opening.png'),ImageFormat.Png);bitmap.Dispose()
        System.IO.File.WriteAllText(os.path.join(root,'current.json'),json.dumps({'name':case['name'],'number':case['name'][:2]}))
        deadline=System.DateTime.UtcNow.AddSeconds(90)
        while not os.path.exists(os.path.join(root,case['name'][:2]+'-ack')):
            if System.DateTime.UtcNow>deadline:raise Exception('Visual check timed out')
            Rhino.RhinoApp.Wait();System.Threading.Thread.Sleep(30)
    result['cases'].append(row)
    doc.Close()
parking.Close()
System.IO.File.WriteAllText(os.path.join(root,'api.json'),json.dumps(api,indent=2))
result['status']='pass'
System.IO.File.WriteAllText(os.path.join(root,'result.json'),json.dumps(result,indent=2))
Rhino.RhinoApp.RunScript('_-Exit _Enter',False)
