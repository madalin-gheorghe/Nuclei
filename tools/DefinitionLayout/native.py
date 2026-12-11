"""Grasshopper document adapters for the private Rhino review process."""
import math
import os
import System
import Rhino
import clr
for library in ('GH_IO','Grasshopper','GrasshopperIO','Grasshopper2','Eto','System.IO.Compression.FileSystem'):
    clr.AddReference(library)
from GH_IO.Serialization import GH_Archive
from Grasshopper.Kernel import GH_Document, GH_IconDisplayMode, IGH_Component
from Grasshopper.Kernel.Special import GH_Group, GH_ValueListMode, GH_BooleanToggle
from Grasshopper.GUI.Canvas import GH_Canvas
from System.Drawing import PointF, Point, Size, Rectangle, RectangleF, Bitmap, Color
from Grasshopper2.Doc import Document, DocumentIO, SolutionServer, FileContents, BackupMethod, ObjectDisplay
from Grasshopper2.UI import Editor
from Grasshopper2.UI.Flex import Projection
from Grasshopper2.Parameters import Connections
from Grasshopper2.Parameters.Special import ToggleObject, ValueListMode
from Grasshopper2.SpecialObjects import GroupObject
from Grasshopper2.Eto.Drawing import OpenColor
from Eto.Drawing import PointF as EPoint, SizeF as ESize, RectangleF as ERect, ImageFormat


def kind(obj):
    return str(obj.GetType().Name)


def rect(bounds):
    return [float(v) for v in (bounds.X, bounds.Y, bounds.Width, bounds.Height)]


def capture_progress(message):
    root = os.environ.get('NUCLEI_INTERFACE_ROOT')
    if root and os.environ.get('NUCLEI_CAPTURE_REQUEST'):
        System.IO.File.AppendAllText(os.path.join(root, 'progress.txt'), '\n' + message)


class Canvas(object):
    def __init__(self, path):
        self.gh2 = path.lower().endswith('.ghz')
        self.path = path
        if self.gh2:
            SolutionServer.EnableSolutions = False
            loader = Document.NewInertDocument()
            old = list(Document.AllDocuments)
            if not DocumentIO(loader,False,False,True,False).Open(path,System.Array[Document]([]),None):
                raise ValueError('GH2 could not open ' + path)
            self.doc = next(d for d in Document.AllDocuments if d not in old and d.File and str(d.File.Path)==path)
            self.editor = Editor.Instance
            self.editor.Documents.Push(self.doc,None)
            self.canvas = self.editor.Canvas
        else:
            capture_progress('GH1: disabling solutions')
            GH_Document.EnableSolutions = False
            capture_progress('GH1: creating document')
            self.doc = GH_Document()
            self.doc.Enabled = False
            capture_progress('GH1: reading archive')
            archive = GH_Archive()
            if not archive.ReadFromFile(path) or not archive.ExtractObject(self.doc,'Definition'):
                raise ValueError('GH1 could not open ' + path)
            capture_progress('GH1: creating canvas')
            self.canvas = GH_Canvas()
            self.canvas.Size = Size(1000,650)
            self.canvas.Document = self.doc
            self.canvas.CreateControl()
            projection = archive.GetRootNode.FindChunk('Definition').FindChunk('DefinitionProperties').FindChunk('Projection')
            if projection and projection.ItemExists('Zoom') and projection.ItemExists('Target'):
                self.canvas.Viewport.Zoom = projection.GetSingle('Zoom')
                self.canvas.Viewport.Target = projection.GetDrawingPoint('Target')
            capture_progress('GH1: refreshing native attributes')
        self.refresh()
        capture_progress('GH1: canvas ready')

    def close(self):
        if self.gh2:
            self.doc.Close()
        else:
            self.canvas.Document = None
            self.canvas.Dispose()
            self.doc.Dispose()

    def objects(self):
        if self.gh2:
            return [o for o in self.doc.Objects.PrimaryAndSecondary if o.ParentObject is None]
        return list(self.doc.Objects)

    def id(self, obj):
        return str(obj.InstanceId if self.gh2 else obj.InstanceGuid)

    def name(self, obj):
        return unicode(obj.Nomen.Name if self.gh2 else obj.Name)

    def label(self, obj):
        return unicode(obj.UserName if self.gh2 else obj.NickName)

    def rename(self, obj, label):
        if self.gh2:
            obj.UserName = label
        else:
            obj.NickName = label
            obj.Attributes.ExpireLayout()

    def groups(self):
        return [o for o in self.objects() if kind(o) in ('GroupObject','GH_Group')]

    def members(self, group):
        return [str(i) for i in (group.ContentIds if self.gh2 else group.ObjectIDs)]

    def add_group(self, title, members):
        group = GroupObject() if self.gh2 else GH_Group()
        if self.gh2:
            self.doc.Objects.Add(group,EPoint(0,0))
            group.UserName = title
            group.GroupColour = OpenColor.Family.Teal
        else:
            group.NickName = title
            group.Colour = Color.FromArgb(95,40,208,166)
            self.doc.AddObject(group,False)
        for item in members:
            identifier = System.Guid(item)
            if self.gh2: group.AddContent(identifier)
            else: group.AddObject(identifier)
        return group

    def ports(self, obj):
        if self.gh2 and hasattr(obj,'Parameters'):
            return list(obj.Parameters.Inputs), list(obj.Parameters.Outputs)
        if not self.gh2 and hasattr(obj,'Params'):
            return list(obj.Params.Input), list(obj.Params.Output)
        if self.gh2:
            return ([obj] if hasattr(obj,'Inputs') else [], [obj] if hasattr(obj,'Outputs') else [])
        return ([obj],[obj]) if hasattr(obj,'Sources') else ([],[])

    def sources(self, port):
        return [str(i) for i in port.Inputs] if self.gh2 else [self.id(p) for p in port.Sources]

    def grip(self, port, output):
        attr = port.Attributes
        if self.gh2:
            name = 'Outlet' if output else 'Inlet'
        else:
            name = 'OutputGrip' if output else 'InputGrip'
        return getattr(attr,name,attr.Pivot)

    def refresh(self):
        if self.gh2:
            # One tiny native paint recomputes attributes for the entire graph.
            bmp = self.canvas.DrawToBitmap(ERect(0,0,1,1),1,1,True,True,True)
            bmp.Dispose()
        else:
            for o in self.objects():
                if o.Attributes is None: o.CreateAttributes()
                o.Attributes.ExpireLayout()
            bmp = Bitmap(self.canvas.Width,self.canvas.Height)
            try: self.canvas.DrawToBitmap(bmp,Rectangle(0,0,bmp.Width,bmp.Height))
            finally: bmp.Dispose()
        Rhino.RhinoApp.Wait()

    def resize(self, obj, width, height):
        attr = obj.Attributes
        if self.gh2:
            iface = attr.GetType().GetInterface('Grasshopper2.Doc.Attributes.IResizableAttributes')
            if iface is None: return
            prop = iface.GetProperty('Size')
            size = prop.GetValue(attr,None)
            prop.SetValue(attr,ESize(size.Width+width-attr.Bounds.Width,size.Height+height-attr.Bounds.Height),None)
        else:
            b = attr.Bounds
            attr.Bounds = RectangleF(b.X,b.Y,width,height)
            attr.ExpireLayout()

    def move(self, obj, dx, dy):
        a = obj.Attributes
        if self.gh2:
            a.Move(System.Single(dx),System.Single(dy))
        else:
            a.Pivot = PointF(a.Pivot.X+dx,a.Pivot.Y+dy)
            a.ExpireLayout()

    def fit(self, bounds):
        x,y,w,h = bounds
        if self.gh2:
            frame = self.canvas.InnerBounds
            z = min(1.,(frame.Width-48)/w,(frame.Height-48)/h)
            self.canvas.Projection = Projection(EPoint(frame.X+frame.Width/2-(x+w/2)*z,frame.Y+frame.Height/2-(y+h/2)*z),z)
            parking = Document.NewInertDocument()
            self.editor.Documents.Push(parking,None)
            self.editor.Documents.Push(self.doc,None)
            parking.Close()
        else:
            z = min(1.,952./w,602./h)
            self.projection = (int(round(500-(x+w/2)*z)),int(round(325-(y+h/2)*z)),z)
            self.canvas.Viewport.Zoom = System.Single(z)
            self.canvas.Viewport.Target = Point(*self.projection[:2])

    def save(self, path, applied):
        if self.gh2:
            if not DocumentIO(self.doc,False,False,True,False).SaveCopy(path,FileContents.All,getattr(BackupMethod,'None'),None):
                raise IOError('GH2 save failed')
        else:
            archive = GH_Archive()
            if not archive.AppendObject(self.doc,'Definition'): raise IOError('GH1 archive failed')
            from preservation import save_gh1
            save_gh1(self.path, archive, path, self.projection, applied)

    def render(self, path, bounds, scale):
        x,y,w,h = bounds
        if self.gh2:
            bmp = self.canvas.DrawToBitmap(ERect(x,y,w,h),max(1,int(w*scale)),max(1,int(h*scale)),True,True,True)
            try: bmp.Save(path,ImageFormat.Png)
            finally: bmp.Dispose()
        else:
            width,height = max(1,int(w*scale)),max(1,int(h*scale))
            self.canvas.Size = Size(width,height)
            self.canvas.Viewport.Size = Size(width,height)
            self.canvas.Viewport.Zoom = System.Single(scale)
            self.canvas.Viewport.Target = Point(int(-x*scale),int(-y*scale))
            bmp = self.canvas.GenerateHiResImageTile(self.canvas.Viewport,Color.FromArgb(224,224,224))
            try:
                if bmp.Width!=width or bmp.Height!=height:
                    raise ValueError('GH1 rendered %sx%s instead of %sx%s' % (bmp.Width,bmp.Height,width,height))
                bmp.Save(path,System.Drawing.Imaging.ImageFormat.Png)
            finally: bmp.Dispose()
