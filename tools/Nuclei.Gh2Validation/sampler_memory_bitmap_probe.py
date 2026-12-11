"""Compare public GH_MemoryBitmap sampling with GH1 sampler on a disposable fixture."""
import clr, json, os, traceback, System
from System.Reflection import BindingFlags
root=os.environ['NUCLEI_SAMPLER_GHIO_ROOT']
with open(os.path.join(root,'probe-entry.txt'),'w') as entry: entry.write('entered')
def progress(stage):
    System.IO.File.WriteAllText(os.path.join(root,'progress.txt'),stage)
result={'status':'blocked','scope':'GH1 sampler vs GH_MemoryBitmap direct synthetic samples','cases':[]}
selected_wrap=os.environ.get('NUCLEI_SAMPLER_BITMAP_WRAP','All')
selected_interpolation=os.environ.get('NUCLEI_SAMPLER_BITMAP_INTERPOLATION','All')
selected_point=int(os.environ.get('NUCLEI_SAMPLER_BITMAP_POINT_INDEX','-1'))
result['selection']={'wrap':selected_wrap,'interpolation':selected_interpolation,'point_index':selected_point}
doc=None; registered=False
try:
    import Grasshopper
    clr.AddReference('GH_IO')
    from GH_IO.Serialization import GH_Archive
    from Grasshopper.Kernel import GH_Document, GH_MemoryBitmap
    from Grasshopper.Kernel.Parameters import Param_Point
    from Grasshopper.Kernel.Special import GH_SamplingFilter
    from Grasshopper.Kernel.Types import GH_Point, UVInterval
    from Rhino.Geometry import Point3d, Interval
    from System.Drawing import Bitmap, Color
    from System.Drawing.Drawing2D import WrapMode
    from System.Drawing.Imaging import ImageFormat
    progress('extracting fixture'); archive=GH_Archive(); doc=GH_Document()
    if not archive.ReadFromFile(os.path.join(root,'07_Gradient Map.gh')) or not archive.ExtractObject(doc,'Definition'): raise Exception('source extraction failed')
    doc.Enabled=False
    matches=[o for o in doc.Objects if str(o.GetType().FullName)=='Grasshopper.Kernel.Special.GH_ImageSampler']
    if len(matches)!=1: raise Exception('sampler ambiguous')
    sampler=matches[0]
    for obj in list(doc.Objects):
        if not System.Object.ReferenceEquals(obj,sampler): doc.RemoveObject(obj,False)
    sampler.RemoveAllSources(); source=Param_Point(); doc.AddObject(source,False); sampler.AddSource(source)
    Grasshopper.Instances.DocumentServer.AddDocument(doc); registered=True; doc.Enabled=True
    reload_method=sampler.GetType().GetMethod('ReloadImage',BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
    if reload_method is None: raise Exception('fixture reload unavailable')
    filters=('col','R','G','B','A','hue','sat','val')
    coords=[(-0.4,0.2),(0.0,0.0),(0.25,0.75),(0.5,0.5),(1.0,1.0),(1.4,0.3)]
    if selected_point>=0: coords=[coords[selected_point]]
    for size in (2,3):
        path=os.path.join(root,'bitmap-fixture-{}.png'.format(size)); image=Bitmap(size,size)
        for y in range(size):
            for x in range(size): image.SetPixel(x,y,Color.FromArgb(80+30*x+20*y,20+55*x,30+60*y,10+30*(x+y)))
        image.Save(path,ImageFormat.Png); image.Dispose()
        progress('loading image size={}'.format(size)); sampler.ImageFilePath=path; sampler.ImageSaveInFile=True; reload_method.Invoke(sampler,None)
        if sampler.Image is None or sampler.Image.Width!=size or sampler.Image.Height!=size: raise Exception('fixture image not loaded')
        for bounds in ((0.0,1.0,0.0,1.0),(-2.0,2.0,1.0,4.0)):
          sampler.SamplerDomain=UVInterval(Interval(bounds[0],bounds[1]),Interval(bounds[2],bounds[3]))
          domain=sampler.SamplerDomain
          if [domain.U0,domain.U1,domain.V0,domain.V1]!=list(bounds): raise Exception('effective domain differs')
          points=[Point3d(bounds[0]+u*(bounds[1]-bounds[0]),bounds[2]+v*(bounds[3]-bounds[2]),0) for u,v in coords]
          for wrap_name in ('Tile','TileFlipX','TileFlipY','TileFlipXY','Clamp'):
            if selected_wrap!='All' and selected_wrap!=wrap_name: continue
            sampler.SamplerWrapMode=getattr(WrapMode,wrap_name)
            for interpolation in (False,True):
              if selected_interpolation!='All' and (selected_interpolation=='On')!=interpolation: continue
              sampler.SamplerInterpolate=interpolation
              for name in filters:
                sampler.SamplerFilter=getattr(GH_SamplingFilter,name)
                if str(sampler.SamplerWrapMode)!=wrap_name or bool(sampler.SamplerInterpolate)!=interpolation or str(sampler.SamplerFilter)!=name: raise Exception('effective settings differ')
                source.PersistentData.Clear()
                for p in points: source.PersistentData.Append(GH_Point(p))
                label='size={} domain={} wrap={} interpolate={} filter={} point_index={}'.format(size,bounds,wrap_name,interpolation,name,selected_point)
                progress('solving '+label)
                source.ExpireSolution(False); sampler.ExpireSolution(False); doc.NewSolution(False)
                effective=list(source.VolatileData.AllData(True)); output=list(sampler.VolatileData.AllData(True))
                if len(effective)!=len(points) or any(x.Value!=p for x,p in zip(effective,points)) or len(output)!=len(points): raise Exception('GH1 resolved input/output count mismatch')
                progress('direct bitmap '+label)
                copy=Bitmap(sampler.Image); memory=GH_MemoryBitmap(copy,sampler.SamplerWrapMode)
                direct=[]
                try:
                    for p in points:
                        x=(p.X-domain.U.Min)/domain.U.Length*(size-1); y=(size-1)-(p.Y-domain.V.Min)/domain.V.Length*(size-1)
                        color=clr.Reference[Color](Color.Transparent)
                        ok=memory.Sample(float(x),float(y),color) if interpolation else memory.Sample(System.Convert.ToInt32(x),System.Convert.ToInt32(y),color)
                        c=color.Value if ok else Color.Transparent
                        if name=='col': value={'argb':int(c.ToArgb())}
                        elif name in ('R','G','B','A'): value=float(getattr(c,name))/255.0
                        elif name=='hue': value=float(c.GetHue())/360.0
                        elif name=='sat': value=float(c.GetSaturation())
                        else: value=float(c.GetBrightness())
                        direct.append(value)
                finally: memory.Release(False); copy.Dispose()
                observed=[{'argb':int(v.Value.ToArgb())} if name=='col' else float(v.Value) for v in output]
                case={'size':size,'domain':list(bounds),'wrap':wrap_name,'interpolate':interpolation,'filter':name,'gh1':observed,'direct':direct,'paths':[str(x) for x in sampler.VolatileData.Paths]}
                result['cases'].append(case)
                for a,b in zip(observed,direct):
                    if (a!=b if name=='col' else abs(a-b)>1e-12): raise Exception('direct sample differs: '+str(case))
                progress('passed {} cases; {}'.format(len(result['cases']),label))
                System.IO.File.WriteAllText(os.path.join(root,'partial-cases.json'),json.dumps(result,sort_keys=True,allow_nan=False))
    progress('checking invalid point')
    source.PersistentData.Clear(); source.PersistentData.Append(GH_Point(Point3d.Unset))
    source.ExpireSolution(False); sampler.ExpireSolution(False); doc.NewSolution(False)
    invalid_input=list(source.VolatileData.AllData(False)); invalid_output=list(sampler.VolatileData.AllData(False))
    result['invalid_point']={'input_count':len(invalid_input),'input_valid':[bool(x.IsValid) for x in invalid_input],
                             'output_count':len(invalid_output),'output_null':[x is None for x in invalid_output]}
    if len(invalid_input)!=1 or invalid_input[0].IsValid or len(invalid_output)!=1 or invalid_output[0] is not None:
        raise Exception('invalid point/null output behavior unverified')
    result['status']='pass'
    result['limitations']=['One branch only; empty/multiple branches and non-point sources untested.',
                           'No GH2 component integration, serialization, parallelism or external image change behavior tested.']
except: result['reason']=traceback.format_exc()
finally:
    try:
        if registered: Grasshopper.Instances.DocumentServer.RemoveDocument(doc)
        if doc is not None: doc.Dispose()
    except: result['status']='blocked'; result['cleanup_error']=traceback.format_exc()
    System.IO.File.WriteAllText(os.path.join(root,'sampler-memory-bitmap-result.json'),json.dumps(result,sort_keys=True,allow_nan=False))
