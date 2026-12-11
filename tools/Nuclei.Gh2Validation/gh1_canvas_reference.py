"""Read-only GH1 canvas reference, with solutions disabled."""
from Grasshopper.GUI.Canvas import GH_Canvas
from System.Drawing import Bitmap,Size as DrawingSize,Point as DrawingPoint,Rectangle
canvas1=GH_Canvas();canvas1.Document=old;canvas1.Size=DrawingSize(2600,1500);canvas1.CreateControl()
try:
    for name,x,y,zoom in [('gh1-overview',100,180,.38),('gh1-main',100,180,.8),('gh1-gradient',4080,1230,.9),('gh1-labels',4080,1670,1.0)]:
        canvas1.Viewport.Zoom=System.Single(zoom);canvas1.Viewport.Target=DrawingPoint(int(30-x*zoom),int(30-y*zoom))
        bitmap=Bitmap(2600,1500);canvas1.DrawToBitmap(bitmap,Rectangle(0,0,2600,1500))
        bitmap.Save(os.path.join(root,name+'.png'),System.Drawing.Imaging.ImageFormat.Png);bitmap.Dispose()
finally:canvas1.Document=None;canvas1.Dispose()
