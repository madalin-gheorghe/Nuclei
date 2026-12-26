"""Bounded runtime check of the actual 03 review, on a disposable copy."""
import shutil
SolutionServer.EnableSolutions=False
fixtures={
    'processerror01':('Slime_Intro_Layout_Review','01_Slime Intro.Yellow.ghz'),
    'processerror02':('02_Transport_Networks_Layout_Review','02_Minimizing Transport Networks Simple.Compact.ghz'),
    'processerror03':('03_Transport_Networks_Complex_Layout_Review','03_Minimizing Transport Networks Complex.ghz')}
fixtures['previewlayer2d']=fixtures['processerror03'];fixtures['previewlayer3d']=fixtures['processerror03']
fixtures['coldgpu04']=('04_Growth_1_Layout_Review','04_Growth 1.ghz')
fixtures['trailcolors06']=('Approved_Definitions','06_Multiple Populations.ghz')
fixtures['trailcolors06nocapture']=fixtures['trailcolors06']
fixtures['gradientruntime']=('07_Gradient_Map_Layout_Review','07_Gradient Map.ghz')
fixtures['gradientruntimediag']=fixtures['gradientruntime']
fixtures['gradientruntimenocapture']=fixtures['gradientruntime']
fixtures['cityruntime']=('08_City_Map_Layout_Review','08_City Map.ghz')
original=os.path.join(repo,'development/gh2-layouts/scratch',*fixtures[result['mode']])
copy=os.path.join(root,'03-runtime-copy.ghz');shutil.copyfile(original,copy)
doc=reopen(copy);s=solver(doc)
if result['mode'].startswith(('trailcolors06','gradientruntime','cityruntime')):
    from Grasshopper2.UI import Editor
    from Grasshopper2.Doc import DocumentState
    Editor.Instance.Documents.Push(doc,None);doc.State=DocumentState.Active
if result['mode']=='cityruntime':
    from Grasshopper2.Parameters.Standard import IntegerParameter
    dimensions=IntegerParameter();doc.Objects.Add(dimensions,PointF(0,0));integer(dimensions,128)
    voxel=next(o for o in doc.Objects.PrimaryAndSecondary if o.GetType().Name=='ConstructVoxels')
    for index in (1,2):
        p=list(voxel.Parameters.Inputs)[index];Connections.DisconnectAllInputs(p,None);Connections.Connect(dimensions,p,None)
    group=next(o for o in doc.Objects.PrimaryAndSecondary if o.GetType().Name=='SlimeParticleGroup')
    p=list(group.Parameters.Inputs)[2];Connections.DisconnectAllInputs(p,None);integer(p,1000)
    result['fixture_override']={'dimensions':[128,128,1],'requested_particles':1000,'saved_definition_changed':False}
if result['mode'] in ('previewlayer2d','previewlayer3d'):
    from Grasshopper2.UI import Editor
    from Grasshopper2.Doc import DocumentState,ObjectDisplay,ObjectActivity
    Editor.Instance.Documents.Push(doc,None);doc.State=DocumentState.Active;doc.Display.Enabled=True;doc.Display.DrawMeshes=True
    preview=System.Activator.CreateInstance(assembly.GetType('Nuclei4.GH2.Gh2ParticlePreviewComponent',True))
    doc.Objects.Add(preview,PointF(0,0));Connections.Connect(list(s.Parameters.Outputs)[0],list(preview.Parameters.Inputs)[0],None)
    for obj in doc.Objects.PrimaryAndSecondary:
        if obj.GetType().Name in ('Gh2VoxelPreviewComponent','ParticleTrailPreview','Gh2ParticlePreviewComponent'):
            obj.Display=ObjectDisplay.Visible;obj.Activity=ObjectActivity.Enabled
            if obj.GetType().Name=='Gh2VoxelPreviewComponent':
                type_input=list(obj.Parameters.Inputs)[1];Connections.DisconnectAllInputs(type_input,None);integer(type_input,7)
    if result['mode']=='previewlayer3d':
        voxel=next(o for o in doc.Objects.PrimaryAndSecondary if o.GetType().Name=='ConstructVoxels')
        for index in (1,2,3):
            p=list(voxel.Parameters.Inputs)[index];Connections.DisconnectAllInputs(p,None);integer(p,8)
        voxel.Expire()
limit=next((o for o in doc.Objects.PrimaryAndSecondary if o.GetType().Name=='Gh2Iterations'),None)
if limit is None:
    limit=System.Activator.CreateInstance(assembly.GetType('Nuclei4.GH2.Gh2Iterations',True))
    doc.Objects.Add(limit,PointF(0,0))
    if not Connections.Connect(list(limit.Parameters.Outputs)[0],list(s.Parameters.Inputs)[4],None):raise Exception('Test-only iteration limit connection failed')
p=list(limit.Parameters.Inputs)[0];Connections.DisconnectAllInputs(p,None);integer(p,3);limit.Expire()
ins=list(s.Parameters.Inputs)
for index in (0,1):Connections.DisconnectAllInputs(ins[index],None)
boolean(ins[0],True);boolean(ins[1],False)
result['process_error_03']={'original':original,'copy':copy,'states':[],'cap':3}
result['_deferred']=True
check={'phase':0,'deadline':System.DateTime.UtcNow.AddSeconds(120 if result['mode'].startswith('gradientruntime') else 50),'held':None}
def finish(error=None):
    Rhino.RhinoApp.Idle-=check_idle
    if result['mode'].startswith('trailcolors06'):colour_timer.Stop()
    if result['mode'].startswith(('gradientruntime','cityruntime')):colour_timer.Stop()
    if error is None and result['mode']=='cityruntime':
        try:
            from Grasshopper2.Doc import ObjectDisplay
            mappers=[o for o in doc.Objects.PrimaryAndSecondary if o.GetType().Name=='Gh2VoxelImageMapper']
            result['mapped_images']=[{'name':str(get(o,'imageName')),'size':[int(get(o,'imageWidth')),int(get(o,'imageHeight'))],'values':len(get(o,'mappedValues'))} for o in mappers]
            assert len(mappers)==2 and all(v['values']==128*128 for v in result['mapped_images'])
            result['node_faults']=[str(o.State.FaultException) for o in doc.Objects.PrimaryAndSecondary if o.ParentObject is None and o.State.FaultException is not None]
            assert not result['node_faults']
            previews=[o for o in doc.Objects.PrimaryAndSecondary if o.GetType().Name in ('ParticleTrailPreview','Gh2VoxelPreviewComponent')]
            result['previews']=[{'type':o.GetType().Name,'display':str(o.Display),'bounds_valid':bool(o.DisplayBounds().IsValid)} for o in previews]
            assert len(previews)==2 and all(p['bounds_valid'] and p['display']=='Visible' for p in result['previews'])
            trail=next(o for o in previews if o.GetType().Name=='ParticleTrailPreview')
            frame=get(trail,'frame');assert frame is not None and bool(get(frame,'HasPoint'))
            from Rhino.Geometry import BoundingBox,Point3d,Vector3d
            from System.Drawing import Size as DrawingSize
            view=Rhino.RhinoDoc.ActiveDoc.Views.ActiveView
            view.ActiveViewport.SetCameraDirection(Vector3d(0,0,-1),True);view.ActiveViewport.CameraUp=Vector3d(0,1,0)
            view.ActiveViewport.ChangeToParallelProjection(True)
            view.ActiveViewport.ZoomBoundingBox(BoundingBox(Point3d(0,0,-1),Point3d(128,128,1)))
            view.Redraw();Rhino.RhinoApp.Wait()
            bitmap=view.CaptureToBitmap(DrawingSize(800,800),False,False,False)
            bitmap.Save(os.path.join(root,'08-runtime.png'),System.Drawing.Imaging.ImageFormat.Png);bitmap.Dispose()
            for o in doc.Objects.PrimaryAndSecondary:
                if o.ParentObject is None:o.Display=ObjectDisplay.Hidden
            doc.Display.Enabled=False;view.Redraw()
        except Exception:error=traceback.format_exc()
    if error is None and result['mode'].startswith('gradientruntime'):
        try:
            System.IO.File.WriteAllText(os.path.join(root,'gradient-stage.txt'),'mapping statistics')
            mapper=next(o for o in doc.Objects.PrimaryAndSecondary if o.GetType().Name=='Gh2VoxelImageMapper')
            extractor=next(o for o in doc.Objects.PrimaryAndSecondary if o.GetType().Name=='Gh2ExtractVoxelValues')
            values=get(mapper,'mappedValues')
            from System.Linq import Enumerable
            low=float(Enumerable.Min[System.Single](values));high=float(Enumerable.Max[System.Single](values))
            field=list(list(mapper.Parameters.Outputs)[0].State.Data.Tree().NonNullPears)[0].Item
            extracted=list(list(extractor.Parameters.Outputs)[0].State.Data.Tree().NonNullPears)
            result['mapping']={'count':len(values),'minimum':low,'maximum':high,'extracted_count':len(extracted),
                'source_is_mapped_field':bool(System.Object.ReferenceEquals(field,get(s,'sourceField'))),
                'image_name':str(get(mapper,'imageName')),'image_size':[int(get(mapper,'imageWidth')),int(get(mapper,'imageHeight'))]}
            if len(values)!=500000 or len(extracted)!=500000 or low<.4999 or high>2.0001 or high-low<1.4:raise Exception('Mapped field range/count changed')
            if not result['mapping']['source_is_mapped_field']:raise Exception('Solver is not using the mapped field')
            result['node_faults']=[{'type':o.GetType().Name,'fault':str(o.State.FaultException)} for o in doc.Objects.PrimaryAndSecondary if o.ParentObject is None and o.State.FaultException is not None]
            if result['node_faults']:raise Exception('Graph has process faults')
            System.IO.File.WriteAllText(os.path.join(root,'gradient-stage.txt'),'legend mesh statistics')
            old_rows=json.load(open(os.path.join(repo,'development/gh2-validation/scratch','layout-07-review-20261203','native-conversion.json')))
            byid={str(o.InstanceId):o for o in doc.Objects.PrimaryAndSecondary}
            mesh_node=byid[old_rows[122]['id']]
            meshes=list(list(mesh_node.Parameters.Outputs)[0].State.Data.Tree().NonNullPears)
            mesh=meshes[0].Item if meshes else None
            if mesh is not None and not hasattr(mesh,'Vertices') and hasattr(mesh,'Value'):mesh=mesh.Value
            result['legend_geometry']={'mesh_count':len(meshes),'vertices':int(mesh.Vertices.Count) if mesh is not None else 0}
            if result['legend_geometry']['vertices']!=500000:raise Exception('Gradient legend mesh does not match the voxel grid')
            System.IO.File.WriteAllText(os.path.join(root,'gradient-stage.txt'),'label input statistics')
            result['label_inputs']={}
            for idx in (126,173):
                node=byid[old_rows[idx]['id']]
                counts=[int(list(node.Parameters.Inputs)[j].State.Data.Tree().ItemCount) for j in (0,1)]
                result['label_inputs'][str(idx)]=counts
                if not all(counts):raise Exception('A retained text preview has no data')
            previews=[]
            for o in doc.Objects.PrimaryAndSecondary:
                if o.GetType().Name in ('ParticleTrailPreview','Gh2ParticlePreviewComponent','Gh2VoxelPreviewComponent'):
                    previews.append({'type':o.GetType().Name,'bounds_valid':bool(o.DisplayBounds().IsValid),'display':str(o.Display)})
            result['previews']=previews
            if not all(p['bounds_valid'] and p['display']=='Visible' for p in previews):raise Exception('A preview has no geometry')
            System.IO.File.WriteAllText(os.path.join(root,'gradient-stage.txt'),'ready to capture')
            System.IO.File.WriteAllText(os.path.join(root,'gradient-before-capture.json'),json.dumps(result,indent=2))
            if result['mode'].endswith('diag'):raise Exception('Diagnostic stop before viewport capture')
            from Rhino.Geometry import BoundingBox,Point3d
            from System.Drawing import Size as DrawingSize
            # RunScript from a UI timer can stall the host command loop.
            view=Rhino.RhinoDoc.ActiveDoc.Views.ActiveView
            if not result['mode'].endswith('nocapture'):
                from Rhino.Geometry import Vector3d
                view.ActiveViewport.SetCameraDirection(Vector3d(0,0,-1),True)
                view.ActiveViewport.CameraUp=Vector3d(0,1,0)
                view.ActiveViewport.ChangeToParallelProjection(True)
                view.ActiveViewport.ZoomBoundingBox(BoundingBox(Point3d(0,0,-1),Point3d(1000,500,1)))
                view.Redraw();Rhino.RhinoApp.Wait()
                bitmap=view.CaptureToBitmap(DrawingSize(1000,600),False,False,False)
                bitmap.Save(os.path.join(root,'07-runtime.png'),System.Drawing.Imaging.ImageFormat.Png);bitmap.Dispose()
            # Release borrowed preview frames before disposing this capture host.
            from Grasshopper2.Doc import ObjectDisplay
            for o in doc.Objects.PrimaryAndSecondary:
                if o.ParentObject is None:o.Display=ObjectDisplay.Hidden
            doc.Display.Enabled=False
            if not result['mode'].endswith('nocapture'):view.Redraw();Rhino.RhinoApp.Wait()
        except Exception:error=traceback.format_exc()
    if error is None and result['mode'].startswith('trailcolors06'):
        try:
            result['source_groups']=[{'color':str(g.color),'count':g.particles.Count} for g in get(s,'sourceGroups')]
            preview=next(o for o in doc.Objects.PrimaryAndSecondary if o.GetType().Name=='ParticleTrailPreview')
            frame=get(preview,'frame');gpu=get(frame,'GpuFrame')
            result['fresh_colors']=[str(c) for c in get(frame,'FreshColors')] if get(frame,'FreshColors') is not None else None
            result['old_colors']=[str(c) for c in get(frame,'OldColors')] if get(frame,'OldColors') is not None else None
            result['gpu_group_colors']=[float(v) for v in get(gpu,'GroupColorData')] if gpu is not None else None
            from Grasshopper2.Extensions import ColourExtensionMethods
            expected=[]
            for o in doc.Objects.PrimaryAndSecondary:
                if o.GetType().Name!='SlimeParticleGroup':continue
                p=list(o.Parameters.Inputs)[9]
                item=list(p.State.Data.Tree().NonNullPears)[0].Item
                color=ColourExtensionMethods.ToGdi(item.ToEto())
                expected.append(int(color.ToArgb()))
            result['expected_group_argb']=expected
            result['actual_group_argb']=[int(g.color.ToArgb()) for g in get(s,'sourceGroups')]
            # Compare membership, since ordered solver branches may differ from canvas order.
            result['colours_match_saved_inputs']=sorted(expected)==sorted(result['actual_group_argb'])
            if not result['colours_match_saved_inputs']:raise Exception('Particle colours differ from saved colour inputs')
            if not result['mode'].endswith('nocapture'):
                from Rhino.Geometry import BoundingBox,Point3d
                from System.Drawing import Size as DrawingSize
                Rhino.RhinoApp.RunScript('_SetView _World _Top',False)
                view=Rhino.RhinoDoc.ActiveDoc.Views.ActiveView
                view.ActiveViewport.ZoomBoundingBox(BoundingBox(Point3d(0,0,-1),Point3d(1000,1000,1)))
                view.Redraw();Rhino.RhinoApp.Wait()
                bitmap=view.CaptureToBitmap(DrawingSize(800,800),False,False,False)
                bitmap.Save(os.path.join(root,'colours-06.png'),System.Drawing.Imaging.ImageFormat.Png);bitmap.Dispose()
        except Exception:error=traceback.format_exc()
    if error is None and result['mode'] in ('previewlayer2d','previewlayer3d'):
        try:
            routes=[]
            for o in doc.Objects.PrimaryAndSecondary:
                if o.GetType().GetProperty('HasPlanarFrame',flags) is not None:o.Expire()
            doc.Solution.StartWait(CancellationTokenSource(),SolutionMode.Regular)
            for o in doc.Objects.PrimaryAndSecondary:
                prop=o.GetType().GetProperty('HasPlanarFrame',flags)
                if prop is None:continue
                names={'Gh2VoxelPreviewComponent':'gpuFrame','ParticleTrailPreview':'frame','Gh2ParticlePreviewComponent':'displayFrame'}
                frame=get(o,names[o.GetType().Name])
                if o.GetType().Name=='Gh2VoxelPreviewComponent':
                    if not get(o,'bounds').IsValid:raise Exception('Voxel preview bounds missing')
                    gpu=frame
                else:
                    if frame is None or not bool(get(frame,'HasPoint')):raise Exception('Preview frame was not produced: '+o.GetType().Name)
                    gpu=get(frame,'GpuFrame')
                gpu_valid=gpu is not None and bool(gpu.GetType().GetProperty('IsValid',flags).GetValue(gpu,None))
                planar=bool(prop.GetValue(o,None));routes.append({'type':str(o.GetType().Name),'planar':planar,'backend':'GPU' if gpu_valid else 'CPU','gpu_dimensions':None if gpu is None else [int(get(gpu,n)) for n in ('ResX','ResY','ResZ')]})
                if planar!=(result['mode']=='previewlayer2d'):raise Exception('Unexpected preview dimension route '+str(routes[-1]))
            if len(routes)!=3:raise Exception('Missing preview routes')
            result['preview_routes']=routes
        except Exception:error=traceback.format_exc()
    result['status']='pass' if error is None else 'failed'
    if error:result['process_error_03']['reason']=error
    result['process_error_03']['assemblies']=[{'name':str(a.GetName().Name),'version':str(a.GetName().Version),'path':str(a.Location),'mvid':str(a.ManifestModule.ModuleVersionId)} for a in System.AppDomain.CurrentDomain.GetAssemblies() if a.GetName().Name.startswith('Nuclei4')]
    result.pop('_deferred',None)
    System.IO.File.WriteAllText(os.path.join(root,'result.json'),json.dumps(result,indent=2))
    doc.Close()
    if result['mode'].startswith(('trailcolors06','gradientruntime','cityruntime')):
        from Eto.Forms import Application
        Application.Instance.AsyncInvoke(System.Action(lambda:Rhino.RhinoApp.RunScript('_-Exit _Enter',False)))
    else:Rhino.RhinoApp.RunScript('_-Exit _Enter',False)
def check_idle(sender,args):
    try:
        if result['mode'].startswith(('trailcolors06','gradientruntime')):System.IO.File.WriteAllText(os.path.join(root,'progress.json'),json.dumps({'phase':check['phase'],'iteration':int(get(s,'iteration')),'running':str(doc.Solution.State.CurrentlyRunning)}))
        if System.DateTime.UtcNow>check['deadline']:raise Exception('Timed out at '+str(get(s,'iteration')))
        if doc.Solution.State.CurrentlyRunning is not None:return
        if s.State.FaultException is not None:raise Exception(str(s.State.FaultException))
        if get(s,'gpuFaultMessage'):raise Exception(str(get(s,'gpuFaultMessage')))
        i=int(get(s,'iteration'))
        if check['phase']==0:
            if get(s,'engine') is None or i!=0:raise Exception('Reset failed')
            result['process_error_03']['states'].append(['Reset',i])
            boolean(ins[0],False);boolean(ins[1],True);check['phase']=1
            s.Expire();doc.Solution.Start(SolutionMode.Regular)
        elif check['phase']==1 and i>=3:
            if i!=3:raise Exception('Cap exceeded')
            result['process_error_03']['states'].append(['Continuous Run reached cap',i]);check['held']=System.DateTime.UtcNow;check['phase']=2
        elif check['phase']==2:
            if i!=3:raise Exception('Cap did not hold')
            if (System.DateTime.UtcNow-check['held']).TotalSeconds>=.3:finish()
    except Exception:finish(traceback.format_exc())
Rhino.RhinoApp.Idle+=check_idle
if result['mode'].startswith(('trailcolors06','gradientruntime','cityruntime')):
    from Eto.Forms import UITimer
    Rhino.RhinoApp.Idle-=check_idle
    colour_timer=UITimer();colour_timer.Interval=.05;colour_timer.Elapsed+=check_idle;colour_timer.Start()
SolutionServer.EnableSolutions=True
s.Expire();doc.Solution.Start(SolutionMode.Regular)



