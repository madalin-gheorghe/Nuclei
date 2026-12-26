"""Check the saved07 opening view and actual reading views; never save or solve."""
from Grasshopper2.UI import Editor
from Grasshopper2.UI.Flex import Projection
from Eto.Drawing import RectangleF,ImageFormat
SolutionServer.EnableSolutions=False
path=os.path.join(repo,'development/gh2-layouts/scratch','07_Gradient_Map_Layout_Review','07_Gradient Map.ghz')
if result['mode']=='cityview':path=os.path.join(repo,'development/gh2-layouts/scratch','08_City_Map_Layout_Review','08_City Map.ghz')
if result['mode']=='citypopview':path=os.path.join(repo,'development/gh2-layouts/scratch','09_City_Map_Multiple_Populations_Layout_Review','09_City Map + Multiple Populations.ghz')

doc=reopen(path);editor=Editor.Instance;editor.Documents.Push(doc,None);Rhino.RhinoApp.Wait()
bitmap=editor.Canvas.DrawToBitmap();bitmap.Dispose()
original=editor.Canvas.Projection
boxes=[o.Attributes.Bounds for o in doc.Objects.PrimaryAndSecondary if o.ParentObject is None and o.Attributes is not None and (o.GetType().Name!='GroupObject' or list(o.Content))]
frame=editor.Canvas.VisibleFrame
result['whole_definition_visible']=all(frame.Left<=b.Left+.1 and frame.Top<=b.Top+.1 and frame.Right>=b.Right-.1 and frame.Bottom>=b.Bottom-.1 for b in boxes)
if not result['whole_definition_visible']:raise Exception('Saved opening view crops the graph')
stages=[('opening',None),('mapping',(780,65,780,650)),('controls',(1540,480,780,960))]
if result['mode']=='cityview':stages=[('opening',None),('mapping',(800,50,760,460)),('controls',(1730,1150,760,560))]
if result['mode']=='citypopview':stages=[('opening',None),('mapping',(800,50,760,800)),('populations',(1730,1200,760,1000))]
for n,(name,region) in enumerate(stages):
    if region is not None:
        x,y,w,h=region;inner=editor.Canvas.InnerBounds;z=min((inner.Width-40)/w,(inner.Height-40)/h,1.2)
        editor.Canvas.Projection=Projection(PointF(inner.X+inner.Width/2-(x+w/2)*z,inner.Y+inner.Height/2-(y+h/2)*z),z)
    editor.Title=('City Map + Multiple Populations' if result['mode']=='citypopview' else 'City Map' if result['mode']=='cityview' else 'Gradient Map')+' review - '+name
    Rhino.RhinoApp.Wait();visible=editor.Canvas.VisibleFrame
    bitmap=editor.Canvas.DrawToBitmap(visible,int(editor.Canvas.InnerBounds.Width),int(editor.Canvas.InnerBounds.Height),True,True,True)
    bitmap.Save(os.path.join(root,name+'.png'),ImageFormat.Png);bitmap.Dispose()
    System.IO.File.WriteAllText(os.path.join(root,'current.json'),json.dumps({'stage':n,'name':name}))
    deadline=System.DateTime.UtcNow.AddSeconds(90)
    while not os.path.exists(os.path.join(root,str(n)+'-ack')):
        if System.DateTime.UtcNow>deadline:raise Exception('Visual inspection timed out')
        Rhino.RhinoApp.Wait();System.Threading.Thread.Sleep(30)
editor.Canvas.Projection=original
doc.Close();result['status']='pass'
System.IO.File.WriteAllText(os.path.join(root,'result.json'),json.dumps(result,indent=2))
Rhino.RhinoApp.RunScript('_-Exit _Enter',False)
