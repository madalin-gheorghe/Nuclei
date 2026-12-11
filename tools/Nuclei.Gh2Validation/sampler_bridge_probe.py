"""Compare explicit prototype against actual 07 GH1 sampler, including GHZ reopen."""
import os, clr, json, traceback, System
root=os.environ['NUCLEI_SAMPLER_GHIO_ROOT']
with open(os.path.join(root,'probe-entry.txt'),'w') as f: f.write('entered')
def progress(s): System.IO.File.WriteAllText(os.path.join(root,'progress.txt'),s)
result={'status':'blocked','scope':'explicit prototype actual 07 embedded sampler and GHZ reopen'}
old=doc=loader=reopened=None; registered=False
try:
    import Grasshopper
    clr.AddReference('Grasshopper2'); clr.AddReference('GH_IO')
    from GH_IO.Serialization import GH_Archive
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Parameters import Param_Point
    from Grasshopper.Kernel.Types import GH_Point
    from Rhino.Geometry import Point3d
    from Grasshopper2.Doc import Document, DocumentIO, FileContents, BackupMethod, SolutionMode
    from Eto.Drawing import PointF
    from System.Threading import CancellationTokenSource
    progress('extracting 07 sampler')
    archive=GH_Archive(); old=GH_Document()
    if not archive.ReadFromFile(os.path.join(root,'07_Gradient Map.gh')) or not archive.ExtractObject(old,'Definition'): raise Exception('source extraction failed')
    old.Enabled=False
    hits=[o for o in old.Objects if str(o.GetType().FullName)=='Grasshopper.Kernel.Special.GH_ImageSampler']
    if len(hits)!=1: raise Exception('sampler ambiguous')
    sampler=hits[0]; domain=sampler.SamplerDomain
    result['settings']={'embedded':bool(sampler.ImageSaveInFile),'path':sampler.ImageFilePath,'auto_update':bool(sampler.ImageAutoUpdate),
        'wrap':str(sampler.SamplerWrapMode),'interpolate':bool(sampler.SamplerInterpolate),'filter':str(sampler.SamplerFilter),
        'domain':[float(domain.U0),float(domain.U1),float(domain.V0),float(domain.V1)],
        'image_size':[sampler.Image.Width,sampler.Image.Height] if sampler.Image is not None else None}
    if (not sampler.ImageSaveInFile or sampler.ImageFilePath or sampler.ImageAutoUpdate or str(sampler.SamplerWrapMode)!='Tile' or
        sampler.SamplerInterpolate or str(sampler.SamplerFilter)!='val' or sampler.Image is None): raise Exception('actual sampler outside supported scope')
    payload_archive=GH_Archive()
    if not payload_archive.AppendObject(sampler,'Sampler'): raise Exception('sampler serialization failed')
    payload=payload_archive.Serialize_Binary()
    if payload is None or len(payload)==0: raise Exception('empty sampler payload')
    sha=System.Security.Cryptography.SHA256.Create()
    try: result['payload_sha256']=''.join(format(int(x),'02X') for x in sha.ComputeHash(payload)); result['payload_bytes']=len(payload)
    finally: sha.Dispose()
    for obj in list(old.Objects):
        if not System.Object.ReferenceEquals(obj,sampler): old.RemoveObject(obj,False)
    sampler.RemoveAllSources(); source=Param_Point(); old.AddObject(source,False); sampler.AddSource(source)
    Grasshopper.Instances.DocumentServer.AddDocument(old); registered=True; old.Enabled=True
    points=[Point3d(domain.U0+u*(domain.U1-domain.U0),domain.V0+v*(domain.V1-domain.V0),0) for u,v in ((0,0),(0.25,0.75),(0.5,0.5),(1,1),(-0.2,0.3),(1.2,0.4))]
    for p in points: source.PersistentData.Append(GH_Point(p))
    progress('solving GH1 fixture'); source.ExpireSolution(False); sampler.ExpireSolution(False); old.NewSolution(False)
    effective=list(source.VolatileData.AllData(False)); values=list(sampler.VolatileData.AllData(False))
    if len(effective)!=len(points) or any(x is None or x.Value!=p for x,p in zip(effective,points)) or len(values)!=len(points) or any(x is None for x in values): raise Exception('GH1 resolved trees differ')
    expected=[float(x.Value) for x in values]; paths=[str(x) for x in sampler.VolatileData.Paths]
    result['gh1']={'inputs':[[p.X,p.Y,p.Z] for p in points],'paths':paths,'values':expected}
    assembly=next(a for a in System.AppDomain.CurrentDomain.GetAssemblies() if a.GetName().Name=='SamplerBridgePrototype')
    t=assembly.GetType('SamplerBridgePrototype.ExplicitSampler',True); component=System.Activator.CreateInstance(t); component.SetPayload(payload)
    doc=Document.NewInertDocument()
    if not doc.Objects.Add(component,PointF(100,100)): raise Exception('component add failed')
    cid=str(component.InstanceId); port=list(component.Parameters.Inputs)[0]; port.Set(System.Array[Point3d](points))
    def compare(target,comp,label):
        progress('solving GH2 '+label)
        solution=target.Solution.StartWait(CancellationTokenSource(),SolutionMode.Regular)
        if str(solution.Phase)!='Completed': raise Exception(label+' solution incomplete')
        input_tree=list(comp.Parameters.Inputs)[0].State.Data.Tree(); resolved=list(input_tree.NonNullPears)
        if len(resolved)!=len(points) or any(x.Item!=p for x,p in zip(resolved,points)): raise Exception(label+' effective input mismatch')
        output=list(comp.Parameters.Outputs)[0].State.Data.Tree(); pears=list(output.NonNullPears)
        actual=[float(x.Item) for x in pears]; actual_paths=[str(x) for x in output.Paths]
        if actual_paths!=paths or len(actual)!=len(expected) or any(abs(a-b)>1e-12 for a,b in zip(actual,expected)): raise Exception(label+' output mismatch')
        return {'paths':actual_paths,'values':actual}
    result['before']=compare(doc,component,'before save')
    progress('saving GHZ'); path=os.path.join(root,'sampler-bridge.ghz')
    if not DocumentIO(doc,False,False,True,False).SaveCopy(path,FileContents.Small,getattr(BackupMethod,'None'),None): raise Exception('SaveCopy failed')
    doc.Close(); doc=None; prior=list(Document.AllDocuments); loader=Document.NewInertDocument()
    progress('reopening GHZ')
    if not DocumentIO(loader,False,False,True,False).Open(path,System.Array[Document]([]),None): raise Exception('reopen failed')
    fresh=[d for d in Document.AllDocuments if not any(System.Object.ReferenceEquals(d,x) for x in prior) and d.File is not None and str(d.File.Path)==path]
    if len(fresh)!=1: raise Exception('reopened document ambiguous')
    reopened=fresh[0]; hits=[o for o in reopened.Objects.PrimaryAndSecondary if str(o.InstanceId)==cid and str(o.GetType().FullName)=='SamplerBridgePrototype.ExplicitSampler']
    if len(hits)!=1: raise Exception('reopened component ambiguous')
    result['after']=compare(reopened,hits[0],'after reopen')
    result['status']='pass'; result['limitations']=['Explicit replacement only; host automatic conversion is unchanged.', 'One branch and six points; unsupported settings, async execution and full 07 workflow untested.']
except: result['reason']=traceback.format_exc()
finally:
    try:
        if reopened is not None: reopened.Close()
        if loader is not None: loader.Close()
        if doc is not None: doc.Close()
        if registered: Grasshopper.Instances.DocumentServer.RemoveDocument(old)
        if old is not None: old.Dispose()
    except: result['status']='blocked'; result['cleanup_error']=traceback.format_exc()
    System.IO.File.WriteAllText(os.path.join(root,'sampler-bridge-result.json'),json.dumps(result,sort_keys=True,allow_nan=False))
