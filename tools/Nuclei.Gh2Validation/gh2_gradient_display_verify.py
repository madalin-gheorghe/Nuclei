"""Reopen the compact display; compare every tag to its actual source cell."""
from Grasshopper2.Doc import ObjectActivity,ObjectDisplay,DocumentState
from Grasshopper2.UI import Editor
from Rhino.Geometry import Point3d,Vector3d
from Eto.Drawing import RectangleF,ImageFormat
from Grasshopper2.UI.Flex import Projection
SolutionServer.EnableSolutions=False
editor=Editor.Instance
result['sampler_output_offset']=1
destination=os.path.join(repo,'development/gh2-layouts/scratch','07_Gradient_Map_Layout_Review','07_Gradient Map.Display Fixed.ghz')
def capture(name):
    boxes=[o.Attributes.Bounds for o in doc.Objects.PrimaryAndSecondary if o.ParentObject is None and o.Attributes is not None and(o.GetType().Name!='GroupObject' or list(o.Content))]
    x=min(b.Left for b in boxes)-40;y=min(b.Top for b in boxes)-40
    w=max(b.Right for b in boxes)+40-x;h=max(b.Bottom for b in boxes)+40-y
    bitmap=editor.Canvas.DrawToBitmap(RectangleF(x,y,w,h),int(w*.8),int(h*.8),True,True,True)
    bitmap.Save(os.path.join(root,name+'.png'),ImageFormat.Png);bitmap.Dispose()
    return boxes

doc=reopen(destination);editor.Documents.Push(doc,None);Rhino.RhinoApp.Wait()
capture('opening-canvas')
cluster=next(o for o in doc.Objects.PrimaryAndSecondary if o.GetType().Name=='Cluster')
solver(doc).Activity=ObjectActivity.Disabled
doc.State=DocumentState.Active
SolutionServer.EnableSolutions=True;doc.Solution.StartWait(CancellationTokenSource(),SolutionMode.Regular)
sampler=next(o for o in cluster.InnerDocument.Objects.PrimaryAndSecondary if o.GetType().Name=='CSharpComponent' and unicode(o.UserName)=='Gradient Tag Sampler')
result['reopened_sampler_values']=[{'name':str(p.Nomen.Name),'count':p.State.Data.Tree().ItemCount,'values':[str(v.Item) for v in p.State.Data.Tree().NonNullPears]} for p in sampler.Parameters.Outputs]
assert all(v['count']==50 for v in result['reopened_sampler_values'][result['sampler_output_offset']:]),'Wireless cluster lost tag data after reopen'
result['reopened_text_previews']=[{'display':str(o.Display),'inputs':[int(p.State.Data.Tree().ItemCount) for p in o.Parameters.Inputs]} for o in doc.Objects.PrimaryAndSecondary if o.GetType().Name=='DrawText3D']
assert sorted(v['inputs'][0] for v in result['reopened_text_previews'])==[28,50]
assert any(v['inputs'][0]==50 and v['inputs'][1]==50 and v['inputs'][5]==50 for v in result['reopened_text_previews'])
result['root_primary_count']=len([o for o in doc.Objects.PrimaryAndSecondary if o.ParentObject is None])
capture('reopened-overview')
frame=editor.Canvas.VisibleFrame
boxes=[o.Attributes.Bounds for o in doc.Objects.PrimaryAndSecondary if o.ParentObject is None and (o.GetType().Name!='GroupObject' or list(o.Content))]
result['saved_extents_visible']=all(frame.Left<=b.Left+.1 and frame.Top<=b.Top+.1 and frame.Right>=b.Right-.1 and frame.Bottom>=b.Bottom-.1 for b in boxes)
assert result['saved_extents_visible'],'Saved opening view crops the compact graph'
opening_projection=editor.Canvas.Projection
editor.Canvas.Projection=Projection(PointF(0,0),1.0)
for name,region in [('mapping',(60,60,1550,520)),('controls',(1530,470,800,1020)),('previews',(2650,60,850,1450))]:
    x,y,w,h=region;bitmap=editor.Canvas.DrawToBitmap(RectangleF(x,y,w,h),w,h,True,True,True)
    bitmap.Save(os.path.join(root,'reading-'+name+'.png'),ImageFormat.Png);bitmap.Dispose()
editor.Canvas.Projection=opening_projection
result['root_objects']=[]
for o in doc.Objects.PrimaryAndSecondary:
    if o.ParentObject is not None:continue
    b=o.Attributes.Bounds
    row={'id':str(o.InstanceId),'type':o.GetType().Name,'name':unicode(o.UserName),'display':str(o.Display),'pivot':[float(o.Attributes.Pivot.X),float(o.Attributes.Pivot.Y)],'bounds':[float(b.X),float(b.Y),float(b.Width),float(b.Height)]}
    if hasattr(o,'Parameters'):row['inputs']=[{'id':str(p.InstanceId),'sources':[str(v) for v in p.Inputs]} for p in o.Parameters.Inputs]
    result['root_objects'].append(row)
# Compare every location and string to the source voxel arrays, independently
# of the script's output-count checks.
raw=[[v.Item for v in p.State.Data.Tree().NonNullPears] for p in sampler.Parameters.Inputs]
actual=[[v.Item for v in p.State.Data.Tree().NonNullPears] for p in sampler.Parameters.Outputs][result['sampler_output_offset']:]
nx=int(raw[3][0]);ny=int(raw[4][0]);stride=int(raw[5][0]);offset=raw[6][0]
sampled=[]
for x in range(0,nx,stride):
    for y in range(0,ny,stride):
        idx=x*ny+y;j=len(sampled);expected=raw[0][idx]+offset
        assert actual[0][j].DistanceTo(expected)<1e-8
        expected_value=System.Math.Floor(float(raw[1][idx])*100)/100.
        assert abs(float(str(actual[1][j]))-expected_value)<1e-9
        sampled.append({'cell':[x,y],'flat_index':idx,'value':float(raw[1][idx]),'label':str(actual[1][j]),'point':str(actual[0][j])})
assert len(sampled)==50 and len(set(v['point'] for v in sampled))==50
result['verified_cell_labels']=sampled
System.IO.File.WriteAllText(os.path.join(root,'verified-before-capture.json'),json.dumps(result,indent=2,default=str))
from Rhino.Geometry import BoundingBox
from System.Drawing import Size as DrawingSize
for o in doc.Objects.PrimaryAndSecondary:
    if o.ParentObject is None:o.Display=ObjectDisplay.Visible if o.GetType().Name in ('MeshParameter','DrawText3D') else ObjectDisplay.Hidden
doc.Display.Enabled=True
doc.Display.DrawMeshes=True
result['visible_preview_bounds']=[{'type':o.GetType().Name,'name':unicode(o.UserName),'bounds':str(o.DisplayBounds())} for o in doc.Objects.PrimaryAndSecondary if o.ParentObject is None and o.GetType().Name in ('MeshParameter','DrawText3D')]
view=Rhino.RhinoDoc.ActiveDoc.Views.ActiveView
view.ActiveViewport.SetCameraDirection(Vector3d(0,0,-1),True);view.ActiveViewport.CameraUp=Vector3d(0,1,0)
view.ActiveViewport.ChangeToParallelProjection(True)
view.ActiveViewport.ZoomBoundingBox(BoundingBox(Point3d(-20,500,-1),Point3d(1020,1040,1)))
view.Redraw();Rhino.RhinoApp.Wait()
bitmap=view.CaptureToBitmap(DrawingSize(1400,800),False,False,False)
bitmap.Save(os.path.join(root,'gradient-tags-viewport.png'),System.Drawing.Imaging.ImageFormat.Png);bitmap.Dispose()
for o in doc.Objects.PrimaryAndSecondary:
    if o.ParentObject is None:o.Display=ObjectDisplay.Hidden
doc.Display.Enabled=False;view.Redraw()

result['status']='pass'
System.IO.File.WriteAllText(os.path.join(root,'result.json'),json.dumps(result,indent=2,default=str))
doc.Close();Rhino.RhinoApp.RunScript('_-Exit _Enter',False)
