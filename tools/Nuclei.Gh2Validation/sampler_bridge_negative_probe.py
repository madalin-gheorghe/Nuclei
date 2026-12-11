"""Check explicit sampler rejects unsupported/corrupt states in disposable GH2 docs."""
import os, clr, json, traceback, System
root=os.environ['NUCLEI_SAMPLER_GHIO_ROOT']; result={'status':'blocked','scope':'explicit sampler unsupported state controls','cases':[]}
old=doc=None
try:
    import Grasshopper
    clr.AddReference('Grasshopper2'); clr.AddReference('GH_IO')
    from GH_IO.Serialization import GH_Archive
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Special import GH_SamplingFilter
    from Grasshopper2.Doc import Document, SolutionMode
    from Rhino.Geometry import Point3d
    from Eto.Drawing import PointF
    from System.Drawing.Drawing2D import WrapMode
    from System.Threading import CancellationTokenSource
    archive=GH_Archive(); old=GH_Document()
    if not archive.ReadFromFile(os.path.join(root,'07_Gradient Map.gh')) or not archive.ExtractObject(old,'Definition'): raise Exception('source extraction failed')
    hits=[o for o in old.Objects if str(o.GetType().FullName)=='Grasshopper.Kernel.Special.GH_ImageSampler']
    if len(hits)!=1: raise Exception('sampler ambiguous')
    sampler=hits[0]; assembly=next(a for a in System.AppDomain.CurrentDomain.GetAssemblies() if a.GetName().Name=='SamplerBridgePrototype')
    t=assembly.GetType('SamplerBridgePrototype.ExplicitSampler',True)
    for label in ('interpolation','wrap','filter','corrupt'):
        sampler.SamplerInterpolate=(label=='interpolation'); sampler.SamplerWrapMode=WrapMode.Clamp if label=='wrap' else WrapMode.Tile
        sampler.SamplerFilter=GH_SamplingFilter.col if label=='filter' else GH_SamplingFilter.val
        a=GH_Archive()
        if not a.AppendObject(sampler,'Sampler'): raise Exception('sampler state append failed')
        payload=System.Array[System.Byte]([1,2,3]) if label=='corrupt' else a.Serialize_Binary()
        component=System.Activator.CreateInstance(t); component.SetPayload(payload); doc=Document.NewInertDocument()
        if not doc.Objects.Add(component,PointF(100,100)): raise Exception('component add failed')
        list(component.Parameters.Inputs)[0].Set(System.Array[Point3d]([Point3d(0.5,0.5,0)]))
        solution=doc.Solution.StartWait(CancellationTokenSource(),SolutionMode.Regular)
        data=list(component.Parameters.Outputs)[0].State.Data
        tree=None if data is None else data.Tree(); values=[] if tree is None else list(tree.NonNullPears)
        state=component.State; component_data=state.Data
        messages=[] if component_data is None else [str(x) for x in component_data.Messages]
        fault=state.FaultException
        record={'name':label,'phase':str(solution.Phase),'output_count':len(values),'messages':messages,'fault':None if fault is None else str(fault)}
        result['cases'].append(record)
        if len(values)!=0 or (not messages and fault is None): raise Exception('unsupported state did not fail closed with diagnostic: '+label)
        doc.Close(); doc=None
    result['status']='pass'; result['limitations']=['Four negative controls only; no automatic migration or safety claim.']
except: result['reason']=traceback.format_exc()
finally:
    try:
        if doc is not None: doc.Close()
        if old is not None: old.Dispose()
    except: result['status']='blocked'; result['cleanup_error']=traceback.format_exc()
    System.IO.File.WriteAllText(os.path.join(root,'sampler-bridge-negative-result.json'),json.dumps(result,sort_keys=True,allow_nan=False))
