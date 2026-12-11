"""GH1 embedded sampler GH_IO byte round-trip with a synthetic image."""
import os
with open(os.path.join(os.environ['NUCLEI_SAMPLER_GHIO_ROOT'], 'probe-entry.txt'), 'w') as entry:
    entry.write('entered probe; importing dependencies')
import clr, json, traceback
import System
from System.Reflection import BindingFlags

root=System.Environment.GetEnvironmentVariable('NUCLEI_SAMPLER_GHIO_ROOT')
result={'status':'blocked','scope':'GH1 sampler binary state and image round-trip'}
old=restored_doc=None; old_registered=restored_registered=False
def progress(stage):
    System.IO.File.WriteAllText(os.path.join(root,'progress.txt'),stage)
progress('script started')
try:
    import Grasshopper
    clr.AddReference('GH_IO')
    from GH_IO.Serialization import GH_Archive
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Special import GH_ImageSampler, GH_SamplingFilter
    from Grasshopper.Kernel.Parameters import Param_Point
    from Grasshopper.Kernel.Types import GH_Point
    from Rhino.Geometry import Point3d
    from System.Drawing import Bitmap, Color
    from System.Drawing.Imaging import ImageFormat
    progress('host imports completed; creating PNG')
    path=os.path.join(root,'sampler-ghio-fixture.png'); bitmap=Bitmap(2,2)
    for x,y,c in ((0,0,Color.Black),(1,0,Color.Red),(0,1,Color.Blue),(1,1,Color.White)): bitmap.SetPixel(x,y,c)
    bitmap.Save(path,ImageFormat.Png); bitmap.Dispose()
    progress('reading disposable archive'); archive=GH_Archive(); old=GH_Document()
    if not archive.ReadFromFile(os.path.join(root,'07_Gradient Map.gh')) or not archive.ExtractObject(old,'Definition'):
        raise Exception('source copy extraction failed')
    old.Enabled=False
    candidates=[o for o in old.Objects if str(o.GetType().FullName)=='Grasshopper.Kernel.Special.GH_ImageSampler']
    if len(candidates)!=1: raise Exception('source sampler ambiguous')
    sampler=candidates[0]
    for obj in list(old.Objects):
        if not System.Object.ReferenceEquals(obj,sampler): old.RemoveObject(obj,False)
    sampler.RemoveAllSources(); source=Param_Point(); old.AddObject(source,False); sampler.AddSource(source)
    progress('loading synthetic GH1 image'); sampler.ImageFilePath=path; sampler.ImageSaveInFile=True
    reload_method=sampler.GetType().GetMethod('ReloadImage',BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
    if reload_method is None: raise Exception('GH1 sampler ReloadImage unavailable')
    reload_method.Invoke(sampler,None)
    def metadata(obj):
        image=obj.Image
        if image is None or image.Width!=2 or image.Height!=2: raise Exception('embedded image missing or wrong size')
        domain=obj.SamplerDomain
        return {'embedded':bool(obj.ImageSaveInFile),'width':int(image.Width),'height':int(image.Height),
          'pixels':[[int(image.GetPixel(x,y).ToArgb()) for x in range(image.Width)] for y in range(image.Height)],
          'domain_u':[float(domain.U0),float(domain.U1)],'domain_v':[float(domain.V0),float(domain.V1)],
          'wrap':str(obj.SamplerWrapMode),'interpolate':bool(obj.SamplerInterpolate),'filter':str(obj.SamplerFilter)}
    result['before']=metadata(sampler)
    if not result['before']['embedded']: raise Exception('source sampler image not marked embedded')
    progress('serializing GH1 sampler'); state_archive=GH_Archive()
    if not state_archive.AppendObject(sampler,'Sampler'): raise Exception('GH1 sampler append failed')
    payload=state_archive.Serialize_Binary()
    if payload is None or len(payload)==0: raise Exception('empty serialized sampler')
    System.IO.File.WriteAllBytes(os.path.join(root,'sampler-state.bin'),payload)
    result['state_bytes']=len(payload)
    sha=System.Security.Cryptography.SHA256.Create()
    try: result['state_sha256']=''.join(format(int(x),'02X') for x in sha.ComputeHash(payload))
    finally: sha.Dispose()
    progress('deleting fixture before restore'); System.IO.File.Delete(path)
    result['fixture_file_removed']=not System.IO.File.Exists(path)
    if not result['fixture_file_removed']: raise Exception('fixture file still exists before restore')
    progress('restoring GH1 sampler'); restored_archive=GH_Archive()
    if not restored_archive.Deserialize_Binary(payload): raise Exception('state binary deserialize failed')
    restored=GH_ImageSampler()
    if not restored_archive.ExtractObject(restored,'Sampler'): raise Exception('sampler restore failed')
    progress('checking restored embedded image')
    result['after']=metadata(restored)
    if result['before']!=result['after']: raise Exception('sampler image/settings changed after GH_IO round-trip')
    restored_doc=GH_Document(); restored_doc.Enabled=False
    restored.RemoveAllSources(); restored_source=Param_Point()
    restored_doc.AddObject(restored_source,False); restored_doc.AddObject(restored,False); restored.AddSource(restored_source)
    progress('registering two disposable GH1 documents'); Grasshopper.Instances.DocumentServer.AddDocument(old); old_registered=True; old.Enabled=True
    Grasshopper.Instances.DocumentServer.AddDocument(restored_doc); restored_registered=True; restored_doc.Enabled=True
    result['samples']=[]
    for interpolation in (False,True):
        for filter_name in ('val','col'):
            sampler.SamplerInterpolate=interpolation; restored.SamplerInterpolate=interpolation
            sampler.SamplerFilter=getattr(GH_SamplingFilter,filter_name); restored.SamplerFilter=getattr(GH_SamplingFilter,filter_name)
            for u,v in ((-0.25,0.25),(0,0),(0.25,0.25),(0.5,0.5),(0.75,0.75),(1,1),(1.25,0.25)):
                progress('sampling interpolation={} filter={} uv={},{}'.format(interpolation,filter_name,u,v))
                point=Point3d(u,v,0); outputs=[]
                for doc,parameter,target in ((old,source,sampler),(restored_doc,restored_source,restored)):
                    parameter.PersistentData.Clear(); parameter.PersistentData.Append(GH_Point(point)); parameter.ExpireSolution(False)
                    target.ExpireSolution(False); doc.NewSolution(False)
                    effective=list(parameter.VolatileData.AllData(True))
                    if len(effective)!=1 or effective[0].Value!=point: raise Exception('effective sample input mismatch')
                    values=list(target.VolatileData.AllData(True))
                    if len(values)!=1: raise Exception('sampler output count differs')
                    value=values[0].Value
                    if not isinstance(value,(int,float)) and str(value.GetType().FullName)=='System.Drawing.Color':
                        converted={'rgba8':[int(value.R),int(value.G),int(value.B),int(value.A)]}
                    else: converted={'number':float(value)}
                    outputs.append({'paths':[str(x) for x in target.VolatileData.Paths],'value':converted})
                record={'uv':[u,v],'interpolate':interpolation,'filter':filter_name,'original':outputs[0],'restored':outputs[1]}
                result['samples'].append(record)
                if outputs[0]!=outputs[1]: raise Exception('sampler output differs after GH_IO restore')
    result['status']='pass'
    result['limitations']=['GH1-only synthetic image; GH2 component integration, threading and full 07 workflow untested.',
                           'Only Tile and [0,1] x [0,1] source domains covered.']
except: result['reason']=traceback.format_exc()
finally:
    progress('cleaning up GH1 documents')
    try:
        if restored_registered: Grasshopper.Instances.DocumentServer.RemoveDocument(restored_doc)
        if restored_doc is not None: restored_doc.Dispose()
        if old_registered: Grasshopper.Instances.DocumentServer.RemoveDocument(old)
        if old is not None: old.Dispose()
    except: result['cleanup_error']=traceback.format_exc(); result['status']='blocked'
    System.IO.File.WriteAllText(os.path.join(root,'sampler-ghio-result.json'),json.dumps(result,sort_keys=True,allow_nan=False))
    progress('result written')
