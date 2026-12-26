"""Diagnose approved preview routing on disposable runtime copies."""
from Grasshopper2.UI import Editor
from Grasshopper2.Doc import DocumentState,ObjectDisplay
import shutil
e=os.path.join(repo,'development/gh2-validation/scratch','approved-presentation-20261203')
cases=json.load(open(os.path.join(e,'cases.json')))
SolutionServer.EnableSolutions=False
result['cases']=[]
for case in cases:
    if not result['mode'].endswith(case['name'][:2]):continue
    path=os.path.join(root,case['name'][:2]+'-runtime.ghz');shutil.copyfile(case['destination'],path)
    doc=reopen(path);Editor.Instance.Documents.Push(doc,None)
    row={'name':case['name'],'document_display':str(doc.Display.Enabled),'meshes':str(doc.Display.DrawMeshes),'only_selected':str(doc.Display.OnlySelected),'state':str(doc.State)}
    s=solver(doc);ins=list(s.Parameters.Inputs)
    for i in (0,1):Connections.DisconnectAllInputs(ins[i],None)
    boolean(ins[0],True);boolean(ins[1],False)
    SolutionServer.EnableSolutions=True
    doc.Solution.StartWait(CancellationTokenSource(),SolutionMode.Regular)
    boolean(ins[0],False);boolean(ins[1],True)
    for step in range(3):
        s.Expire();doc.Solution.StartWait(CancellationTokenSource(),SolutionMode.Regular)
    boolean(ins[1],False)
    s.Expire();doc.Solution.StartWait(CancellationTokenSource(),SolutionMode.Regular)
    row['iteration']=int(get(s,'iteration'))
    row['source_groups']=[{'color':str(g.color),'count':len(list(g.particles)) if hasattr(g,'particles') else None} for g in get(s,'sourceGroups')]
    for o in doc.Objects.PrimaryAndSecondary:
        if o.GetType().Name=='ParticleTrailPreview':
            frame=get(o,'frame')
            if frame is not None:
                row['fresh_colors']=[str(c) for c in get(frame,'FreshColors')] if get(frame,'FreshColors') is not None else None
                row['old_colors']=[str(c) for c in get(frame,'OldColors')] if get(frame,'OldColors') is not None else None
                gpu=get(frame,'GpuFrame')
                if gpu is not None:row['gpu_group_colors']=[float(v) for v in get(gpu,'GroupColorData')]
    row['solver_fault']=str(s.State.FaultException);row['gpu_fault']=str(get(s,'gpuFaultMessage'))
    row['objects']=[]
    for o in doc.Objects.PrimaryAndSecondary:
        if o.ParentObject is not None:continue
        if 'Preview' not in o.GetType().Name and 'TrailSettings' not in o.GetType().Name:continue
        r={'type':o.GetType().Name,'display':str(o.Display),'capable':bool(o.DisplayCapable),'fault':str(o.State.FaultException),'bounds':str(o.DisplayBounds())}
        if hasattr(o,'Parameters'):r['ports']=[{'name':str(p.Nomen.Name),'display':str(p.Display),'sources':len(list(p.Inputs))} for p in o.Parameters.Inputs]
        row['objects'].append(r)
    result['cases'].append(row)
    System.IO.File.WriteAllText(os.path.join(root,'partial-result.json'),json.dumps(result,indent=2))
    if result['mode'].endswith('06'):
        from Rhino.Geometry import BoundingBox,Point3d
        from System.Drawing import Size as DrawingSize
        Rhino.RhinoApp.RunScript('_SetView _World _Top',False)
        view=Rhino.RhinoDoc.ActiveDoc.Views.ActiveView
        view.ActiveViewport.ZoomBoundingBox(BoundingBox(Point3d(0,0,-1),Point3d(1000,1000,1)))
        view.Redraw();Rhino.RhinoApp.Wait()
        bitmap=view.CaptureToBitmap(DrawingSize(800,800),False,False,False)
        bitmap.Save(os.path.join(root,'06-runtime.png'),System.Drawing.Imaging.ImageFormat.Png);bitmap.Dispose()
    SolutionServer.EnableSolutions=False;doc.Close()
result['status']='pass'
System.IO.File.WriteAllText(os.path.join(root,'result.json'),json.dumps(result,indent=2))
Rhino.RhinoApp.RunScript('_-Exit _Enter',False)


