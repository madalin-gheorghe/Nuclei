"""Actual viewport captures of overlapping CPU previews in both insertion orders."""
from Grasshopper2.UI import Editor
from Grasshopper2.Doc import DocumentState
from Rhino.Geometry import BoundingBox,Point3d,Vector3d,PointCloud,Line
from Rhino.Display import DisplayModeDescription
from System.Drawing import Color,Size as DrawingSize
SolutionServer.EnableSolutions=False
shared=next(a for a in System.AppDomain.CurrentDomain.GetAssemblies() if a.GetName().Name=='Nuclei4')
display=System.Reflection.Assembly.LoadFrom(os.path.join(os.path.dirname(assembly.Location),'Nuclei4.Display.Abstractions.dll'))
# This fixture deliberately checks CPU fallback compositing. Direct D3D draws
# can target Rhino's live backbuffer rather than its off-screen capture target.
render=System.Reflection.Assembly.LoadFrom(os.path.join(os.path.dirname(assembly.Location),'Nuclei4.Display.D3D11.dll'))
renderer=render.GetType('Nuclei4.ParticlePreviewD3DRenderer',True)
instance=renderer.GetField('instance',BindingFlags.Static|BindingFlags.NonPublic).GetValue(None)
renderer.GetField('disabled',flags).SetValue(instance,True)
def create(asm,name):return System.Activator.CreateInstance(asm.GetType(name,True),True)
def setvalue(o,name,value):
    field=o.GetType().GetField(name,flags)
    if field is None:raise Exception('Missing test field '+name)
    field.SetValue(o,value)
view=Rhino.RhinoDoc.ActiveDoc.Views.ActiveView
Rhino.RhinoApp.RunScript('_SetView _World _Top',False)
vp=view.ActiveViewport;vp.ChangeToParallelProjection(True)
vp.DisplayMode=DisplayModeDescription.FindByName('Shaded')
box=BoundingBox(Point3d(0,0,-1),Point3d(20,20,1));vp.ZoomBoundingBox(box)
result['layer_captures']=[]
keepalive=[]
orders=[('particle','trail','voxel')] if result['mode']=='previewlayersreverse' else [('voxel','trail','particle')]
for order in orders:
    doc=Document.NewInertDocument();doc.State=DocumentState.Active;doc.Display.Enabled=True;doc.Display.DrawMeshes=True
    objects={'voxel':create(assembly,'Nuclei4.GH2.Gh2VoxelPreviewComponent'),'particle':create(assembly,'Nuclei4.GH2.Gh2ParticlePreviewComponent'),'trail':create(assembly,'Nuclei4.GH2.ParticleTrailPreview')}
    for name in order:doc.Objects.Add(objects[name],PointF(0,0))
    Editor.Instance.Documents.Push(doc,None);Rhino.RhinoApp.Wait()
    doc.State=DocumentState.Active;doc.Display.Enabled=True;doc.Display.DrawMeshes=True;doc.Display.OnlySelected=False
    colour=System.Func[System.Int32,System.Int32,Color](lambda u,v:Color.FromArgb(255,30,80,150))
    position=System.Func[System.Double,System.Double,Point3d](lambda u,v:Point3d(u,v,0))
    texture_type=shared.GetType('Nuclei4.PlanarVoxelTexture',True)
    texture=System.Activator.CreateInstance(texture_type,flags,None,System.Array[object]([System.Int32(20),System.Int32(20),colour,position]),None)
    voxel=objects['voxel'];setvalue(voxel,'tridimensional',False);setvalue(voxel,'bounds',box);setvalue(voxel,'planarTexture',texture)
    cloud=PointCloud();cloud.Add(Point3d(10,10,.5),Color.Yellow)
    frame=create(display,'Nuclei4.ParticlePreviewDisplayFrame')
    for name,value in [('SlimePointCloud',cloud),('ClippingBox',box),('PointSize',System.Double(45)),('HasPoint',True)]:setvalue(frame,name,value)
    particle=objects['particle'];setvalue(particle,'displayFrame',frame)
    if particle.GetType().GetField('planarFrame',flags) is not None:setvalue(particle,'planarFrame',True)
    trail=objects['trail'];trailframe=create(display,'Nuclei4.ParticleTrailPreviewDisplayFrame');batch=create(display,'Nuclei4.CpuParticleTrailPreviewBatch')
    setvalue(batch,'Lines',System.Array[Line]([Line(Point3d(2,5,.5),Point3d(18,5,.5))]));setvalue(batch,'Color',Color.Magenta)
    batchtype=display.GetType('Nuclei4.CpuParticleTrailPreviewBatch',True)
    batcharray=System.Array.CreateInstance(batchtype,1);batcharray.SetValue(batch,0)
    for name,value in [('CpuBatches',batcharray),('ClippingBox',box),('HasPoint',True),('IsPlanar',True),('PlanarBackgroundPolygon',System.Array[Point3d]([]))]:setvalue(trailframe,name,value)
    setvalue(trail,'frame',trailframe)
    progress('capturing '+str(order)+' state '+str(doc.State)+' enabled '+str(doc.Display.Enabled)+' meshes '+str(doc.Display.DrawMeshes))
    state={'order':list(order),'state':str(doc.State),'enabled':bool(doc.Display.Enabled),'meshes':bool(doc.Display.DrawMeshes),'objects':[]}
    for label,obj in objects.items():
        prop=obj.GetType().GetProperty('HasPlanarFrame',flags)
        state['objects'].append({'name':label,'display':str(obj.Display),'planar':None if prop is None else bool(prop.GetValue(obj,None))})
    result.setdefault('fixture_states',[]).append(state)
    view.Redraw();Rhino.RhinoApp.Wait()
    filename='layers-'+('-'.join(order))+'.png'
    bitmap=view.CaptureToBitmap(DrawingSize(800,800),False,False,False)
    if bitmap is None:raise Exception('Native viewport capture unavailable')
    bitmap.Save(os.path.join(root,filename),System.Drawing.Imaging.ImageFormat.Png);bitmap.Dispose()
    result['layer_captures'].append({'order':list(order),'file':filename})
    doc.Display.Enabled=False
    bitmap=view.CaptureToBitmap(DrawingSize(800,800),False,False,False);bitmap.Save(os.path.join(root,'hidden-'+filename),System.Drawing.Imaging.ImageFormat.Png);bitmap.Dispose()
    # Keep injected native geometry alive until this isolated host exits.
    # Closing the document already disposes its texture; never dispose it twice.
    keepalive.extend([doc,texture,cloud])
result['layer_capture_note']='Pixel comparison and actual image inspection are required; capture alone is not a visibility pass.'
