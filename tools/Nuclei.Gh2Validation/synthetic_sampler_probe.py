"""Synthetic GH1/GH2 sampler diagnostic on a disposable reduced document."""
import clr, json, os, traceback
import System
from System.Reflection import BindingFlags

root=System.Environment.GetEnvironmentVariable('NUCLEI_SAMPLER_SYNTHETIC_ROOT')
result={'status':'blocked','scope':'synthetic GH1/GH2 sampler mapping; observational only'}
old=new=None; registered=False
try:
    import Grasshopper
    clr.AddReference('Grasshopper2'); clr.AddReference('GH_IO')
    from GH_IO.Serialization import GH_Archive
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Parameters import Param_Point
    from Grasshopper.Kernel.Special import GH_SamplingFilter
    from Grasshopper.Kernel.Types import GH_Point
    from Grasshopper2.Doc import DocumentIO, SolutionMode
    from Grasshopper2.Doc.Migration import MigrationLevel
    from Grasshopper2.Interop import IGH_Document
    from Grasshopper2.Parameters.Special import ImageSamplerObject
    from Rhino.Geometry import Point3d
    from System.Drawing import Bitmap, Color
    from System.Drawing.Imaging import ImageFormat
    from System.Threading import CancellationTokenSource
    image_path=os.path.join(root,'sampler-fixture.png')
    bitmap=Bitmap(2,2)
    for x,y,c in ((0,0,Color.Black),(1,0,Color.Red),(0,1,Color.Blue),(1,1,Color.White)):
        bitmap.SetPixel(x,y,c)
    bitmap.Save(image_path,ImageFormat.Png); bitmap.Dispose()
    archive=GH_Archive(); old=GH_Document()
    if not archive.ReadFromFile(os.path.join(root,'07_Gradient Map.gh')) or not archive.ExtractObject(old,'Definition'):
        raise Exception('archive extraction failed')
    old.Enabled=False
    samplers=[o for o in old.Objects if str(o.GetType().FullName)=='Grasshopper.Kernel.Special.GH_ImageSampler']
    if len(samplers)!=1: raise Exception('GH1 sampler ambiguous')
    sampler=samplers[0]
    for obj in list(old.Objects):
        if not System.Object.ReferenceEquals(obj,sampler): old.RemoveObject(obj,False)
    sampler.RemoveAllSources(); source=Param_Point(); old.AddObject(source,False); sampler.AddSource(source)
    sampler.ImageFilePath=image_path; sampler.ImageSaveInFile=True
    reload_method=sampler.GetType().GetMethod('ReloadImage',BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
    if reload_method is None: raise Exception('GH1 sampler ReloadImage unavailable')
    reload_method.Invoke(sampler,None)
    image=sampler.Image
    if image is None or image.Width!=2 or image.Height!=2: raise Exception('synthetic GH1 image not loaded')
    domain=sampler.SamplerDomain
    result['gh1_settings']={'domain_u':[float(domain.U0),float(domain.U1)],'domain_v':[float(domain.V0),float(domain.V1)],
        'wrap':str(sampler.SamplerWrapMode),'interpolate':bool(sampler.SamplerInterpolate),'filter':str(sampler.SamplerFilter)}
    flags=BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic
    method=clr.GetClrType(DocumentIO).GetMethod('Convert1',flags)
    new=method.Invoke(None,System.Array[object]([IGH_Document(old),MigrationLevel.Total]))
    if new is None: raise Exception('conversion failed')
    objects=list(new.Objects.PrimaryAndSecondary)
    matches=[o for o in objects if str(o.GetType().FullName)=='Grasshopper2.Parameters.Special.ImageSamplerObject']
    if len(matches)!=1: raise Exception('GH2 sampler ambiguous')
    sampler2=matches[0]; source_ids=list(sampler2.Inputs)
    if len(source_ids)!=1: raise Exception('GH2 sampler source count differs')
    sources=[o for o in objects if str(o.InstanceId)==str(source_ids[0])]
    if len(sources)!=1: raise Exception('GH2 source identity ambiguous')
    source2=sources[0]
    sampler2.ImageUri=System.Uri(image_path).AbsoluteUri
    if (float(sampler2.DomainX.T0)!=float(domain.U0) or float(sampler2.DomainX.T1)!=float(domain.U1) or
        float(sampler2.DomainY.T0)!=float(domain.V0) or float(sampler2.DomainY.T1)!=float(domain.V1)):
        raise Exception('converted GH2 sampler domains differ')
    sampler2.BoundaryX=ImageSamplerObject.BoundaryBehaviour.Wrap
    sampler2.BoundaryY=ImageSamplerObject.BoundaryBehaviour.Wrap
    sampler2.FilterType=getattr(ImageSamplerObject.ImageFilter,'None')
    result['gh2_settings']={'domain_x':str(sampler2.DomainX),'domain_y':str(sampler2.DomainY),
        'boundary_x':str(sampler2.BoundaryX),'boundary_y':str(sampler2.BoundaryY),'filter':str(sampler2.FilterType)}
    await_method=sampler2.GetType().GetMethod('AwaitFilteredSource',BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
    if await_method is None: raise Exception('GH2 source await method unavailable')
    Grasshopper.Instances.DocumentServer.AddDocument(old); registered=True; old.Enabled=True
    result['samples']=[]
    coords=[(-0.25,0.25),(0,0),(0.25,0.25),(0.5,0.5),(0.75,0.75),(1,1),(1.25,0.25)]
    for interpolate in (False,True):
        sampler.SamplerInterpolate=interpolate
        for filter_name in ('val','col'):
          sampler.SamplerFilter=getattr(GH_SamplingFilter,filter_name)
          for mode in ('LuminancePerceived','LuminanceRelative','LinearRGB'):
            sampler2.Output=getattr(ImageSamplerObject.SampleOutput,mode)
            await_method.Invoke(sampler2,System.Array[object]([CancellationTokenSource().Token]))
            for u,v in coords:
                if bool(sampler.SamplerInterpolate)!=interpolate or str(sampler.SamplerFilter)!=filter_name or str(sampler.SamplerWrapMode)!='Tile':
                    raise Exception('GH1 sampler settings differ')
                if str(sampler2.Output)!=mode or str(sampler2.BoundaryX)!='Wrap' or str(sampler2.BoundaryY)!='Wrap' or str(sampler2.FilterType)!='None':
                    raise Exception('GH2 sampler settings differ')
                current_domain=sampler.SamplerDomain
                if ([float(current_domain.U0),float(current_domain.U1)]!=result['gh1_settings']['domain_u'] or
                    [float(current_domain.V0),float(current_domain.V1)]!=result['gh1_settings']['domain_v']):
                    raise Exception('GH1 sampler domain changed')
                p=Point3d(u,v,0); source.PersistentData.Clear(); source.PersistentData.Append(GH_Point(p))
                source.ExpireSolution(False); sampler.ExpireSolution(False); old.NewSolution(False)
                resolved=list(source.VolatileData.AllData(True))
                if len(resolved)!=1 or resolved[0].Value!=p: raise Exception('GH1 coordinate mismatch')
                gh1=list(sampler.VolatileData.AllData(True))
                source2.Set(System.Array[Point3d]([p])); source2.Expire(); sampler2.Expire()
                solution=new.Solution.StartWait(CancellationTokenSource(),SolutionMode.Regular)
                if str(solution.Phase)!='Completed': raise Exception('GH2 sampler solution incomplete')
                effective=list(source2.State.Data.Tree().NonNullPears)
                if len(effective)!=1 or effective[0].Item!=p: raise Exception('GH2 coordinate mismatch')
                tree=sampler2.State.Data.Tree(); pears=[] if tree is None else list(tree.NonNullPears)
                if len(gh1)!=1 or len(pears)!=1: raise Exception('sampler output count differs from one')
                def val(x):
                    if x is None: return None
                    if hasattr(x,'Value'): x=x.Value
                    if isinstance(x,(int,float)): return float(x)
                    kind=str(x.GetType().FullName)
                    if kind=='System.Drawing.Color':
                        rgba=[int(x.R),int(x.G),int(x.B),int(x.A)]
                        rgb=rgba[:3]
                        return {'type':kind,'rgba8':rgba,'max_rgb':max(rgb)/255.0,
                                'hsl_lightness':(max(rgb)+min(rgb))/510.0}
                    if kind=='Grasshopper2.Types.Colour.Colour':
                        return {'type':kind,'space':str(x.Space),'alpha':float(x.Alpha),
                                'channels':[float(x[i]) for i in range(int(x.ChannelCount))]}
                    try: return float(x)
                    except: return {'type':kind,'unsupported':True}
                result['samples'].append({'uv':[u,v],'gh1_interpolate':interpolate,'gh1_filter':filter_name,'gh2_mode':mode,
                    'gh1_paths':[str(x) for x in sampler.VolatileData.Paths], 'gh1_values':[val(x) for x in gh1],
                    'gh2_paths':[] if tree is None else [str(x) for x in tree.Paths], 'gh2_values':[val(x.Item) for x in pears]})
    result['gh1_val_color_comparison']=[]
    for interpolate in (False,True):
        for u,v in coords:
            subset=[x for x in result['samples'] if x['gh1_interpolate']==interpolate and x['uv']==[u,v] and x['gh2_mode']=='LinearRGB']
            numeric=next((x['gh1_values'][0] for x in subset if x['gh1_filter']=='val'),None)
            color=next((x['gh1_values'][0] for x in subset if x['gh1_filter']=='col'),None)
            if not isinstance(numeric,(int,float)) or not isinstance(color,dict) or 'rgba8' not in color:
                raise Exception('GH1 val/color capture unavailable')
            result['gh1_val_color_comparison'].append({'uv':[u,v],'interpolate':interpolate,'val':numeric,
                'rgba8':color['rgba8'],'delta_max_rgb':numeric-color['max_rgb'],
                'delta_hsl_lightness':numeric-color['hsl_lightness']})
    result['status']='observed'
    result['limitations']=['GH2 luminance modes are candidate comparisons, not assumed equal to GH1 val.',
                           'File URI is a disposable test asset; no embedded portability or reopen assertion.',
                           'GH2 filter is no prefilter; this does not assert interpolation equivalence.']
except: result['reason']=traceback.format_exc()
finally:
    try:
        if new is not None: new.Close()
        if registered: Grasshopper.Instances.DocumentServer.RemoveDocument(old)
        if old is not None: old.Dispose()
    except: result['cleanup_error']=traceback.format_exc(); result['status']='blocked'
    System.IO.File.WriteAllText(os.path.join(root,'sampler-synthetic-result.json'),json.dumps(result,sort_keys=True,allow_nan=False))
