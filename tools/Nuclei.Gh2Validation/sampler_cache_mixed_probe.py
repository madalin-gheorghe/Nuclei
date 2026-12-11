"""Compare distinct GH1 sampler payloads across in-flight cached GH2 work."""
import os, json, time, traceback, clr, System, Rhino, scriptcontext
root=os.environ['NUCLEI_SAMPLER_GHIO_ROOT']; result={'status':'blocked','scope':'cached sampler forced mixed acquisition'}
state={'doc':None,'loader':None,'deadline':time.time()+45,'phase':'old_running'}
def finish(status,reason):
    result['status']=status; result['reason']=reason
    try:
        Rhino.RhinoApp.Idle -= idle
        if state['doc'] is not None: state['doc'].Close()
        if state['loader'] is not None: state['loader'].Close()
        result['cache_final']={'created':int(state['type'].GetField('CacheCreated').GetValue(None)),'disposed':int(state['type'].GetField('CacheDisposed').GetValue(None))}
        if result['cache_final']['created']!=result['cache_final']['disposed']: raise Exception('cache retained after close')
    except: result['status']='blocked'; result['cleanup_error']=traceback.format_exc()
    System.IO.File.WriteAllText(os.path.join(root,'sampler-cache-mixed-result.json'),json.dumps(result,sort_keys=True,allow_nan=False))
    scriptcontext.sticky.pop('sampler_cache_replacement',None); Rhino.RhinoApp.RunScript('_-Exit _Enter',False)
def verify(label,expected):
    tree=list(state['component'].Parameters.Outputs)[0].State.Data.Tree()
    values=[float(x.Item) for x in tree.NonNullPears]; paths=[str(x) for x in tree.Paths]
    result[label]={'paths':paths,'values':values}
    if paths!=expected['paths'] or len(values)!=len(expected['values']) or any(abs(a-b)>1e-12 for a,b in zip(values,expected['values'])): raise Exception(label+' output mismatch')
def idle(sender,event):
    try:
        if time.time()>state['deadline']: finish('blocked','idle deadline'); return
        task=state['task']; t=state['type']; phase=state['phase']
        if phase=='old_running':
            clones=int(t.GetField('ClonesInUse').GetValue(None))
            if clones<3 or int(t.GetField('BeforeCloneSequence').GetValue(None))<6: return
            result['clones_when_replaced']=clones; state['component'].SetPayload(state['new_payload'])
            result['cache_after_replacement']={'created':int(t.GetField('CacheCreated').GetValue(None)),'disposed':int(t.GetField('CacheDisposed').GetValue(None))}
            if result['cache_after_replacement']!={'created':1,'disposed':1}: raise Exception('old cache not retired')
            state['phase']='await_old'; return
        if task.IsFaulted or task.IsCanceled: raise Exception('task failed: '+str(task.Status))
        if not task.IsCompleted: return
        if str(task.Result.Phase)!='Completed': raise Exception('solution did not complete')
        if phase=='await_old':
            tree=list(state['component'].Parameters.Outputs)[0].State.Data.Tree()
            values=[float(x.Item) for x in tree.NonNullPears]; paths=[str(x) for x in tree.Paths]
            old=state['old_expected']['values']; new=state['new_expected']['values']
            if paths!=state['old_expected']['paths'] or len(values)!=len(old): raise Exception('mixed output shape mismatch')
            classes=[]
            for value,a,b in zip(values,old,new):
                is_old=abs(value-a)<=1e-12; is_new=abs(value-b)<=1e-12
                if not is_old and not is_new: raise Exception('unexpected value in mixed solution')
                classes.append('both' if is_old and is_new else ('old' if is_old else 'new'))
            result['inflight']={'paths':paths,'values':values,'classifications':classes}
            if 'old' not in classes or 'new' not in classes: raise Exception('did not observe both versions; scheduling may differ')
            t.GetField('DelayAfterCloneMs').SetValue(None,System.Int32(0))
            t.GetField('DelayFirstCloneCalls').SetValue(None,System.Int32(0))
            state['component'].Expire(); state['task']=state['doc'].Solution.Start(state['mode']); state['phase']='await_new'
            if state['task'] is None: raise Exception('new solution not started')
            return
        if phase=='await_new':
            verify('new_after_replacement',state['new_expected']); finish('observed','one solution mixed old and new payload outputs'); return
    except: finish('blocked',traceback.format_exc())
try:
    import Grasshopper
    clr.AddReference('Grasshopper2'); clr.AddReference('GH_IO')
    from GH_IO.Serialization import GH_Archive
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Types import GH_Point, UVInterval
    from Grasshopper.Kernel.Parameters import Param_Point
    from Grasshopper2.Doc import Document, DocumentIO, SolutionMode
    from Rhino.Geometry import Point3d, Interval
    baseline=json.loads(System.IO.File.ReadAllText(os.path.join(root,'sampler-bridge-baseline.json')))
    if baseline['status']!='pass': raise Exception('baseline did not pass')
    state['old_expected']=baseline['gh1']; points=[Point3d(*p) for p in baseline['gh1']['inputs']]
    archive=GH_Archive(); old=GH_Document()
    if not archive.ReadFromFile(os.path.join(root,'07_Gradient Map.gh')) or not archive.ExtractObject(old,'Definition'): raise Exception('source extraction failed')
    old.Enabled=False; hits=[o for o in old.Objects if str(o.GetType().FullName)=='Grasshopper.Kernel.Special.GH_ImageSampler']
    if len(hits)!=1: raise Exception('sampler ambiguous')
    sampler=hits[0]; sampler.SamplerDomain=UVInterval(Interval(-1,1),Interval(0,1))
    if [float(sampler.SamplerDomain.U0),float(sampler.SamplerDomain.U1)]!=[-1.0,1.0]: raise Exception('new domain did not take')
    packed=GH_Archive()
    if not packed.AppendObject(sampler,'Sampler'): raise Exception('new payload append failed')
    state['new_payload']=packed.Serialize_Binary()
    for obj in list(old.Objects):
        if not System.Object.ReferenceEquals(obj,sampler): old.RemoveObject(obj,False)
    sampler.RemoveAllSources(); source=Param_Point(); old.AddObject(source,False); sampler.AddSource(source)
    for p in points: source.PersistentData.Append(GH_Point(p))
    Grasshopper.Instances.DocumentServer.AddDocument(old); old.Enabled=True
    try:
        source.ExpireSolution(False); sampler.ExpireSolution(False); old.NewSolution(False)
        inputs=list(source.VolatileData.AllData(False)); outputs=list(sampler.VolatileData.AllData(False))
        if len(inputs)!=len(points) or any(x is None or x.Value!=p for x,p in zip(inputs,points)) or len(outputs)!=len(points) or any(x is None for x in outputs): raise Exception('new GH1 fixture mismatch')
        state['new_expected']={'paths':[str(x) for x in sampler.VolatileData.Paths],'values':[float(x.Value) for x in outputs]}
    finally: Grasshopper.Instances.DocumentServer.RemoveDocument(old); old.Dispose()
    if state['new_expected']['values']==state['old_expected']['values']: raise Exception('replacement is not distinguishable')
    result['new_gh1']=state['new_expected']
    path=os.path.join(root,'sampler-bridge.ghz'); prior=list(Document.AllDocuments); state['loader']=Document.NewInertDocument()
    if not DocumentIO(state['loader'],False,False,True,False).Open(path,System.Array[Document]([]),None): raise Exception('open failed')
    found=[d for d in Document.AllDocuments if not any(System.Object.ReferenceEquals(d,x) for x in prior) and d.File is not None and str(d.File.Path)==path]
    if len(found)!=1: raise Exception('document ambiguous')
    state['doc']=found[0]; hits=[o for o in found[0].Objects.PrimaryAndSecondary if str(o.GetType().FullName)=='SamplerBridgePrototype.ExplicitSampler']
    if len(hits)!=1: raise Exception('component ambiguous')
    state['component']=hits[0]; state['type']=hits[0].GetType(); state['mode']=SolutionMode.Regular
    state['type'].GetField('DelayFirstCloneCalls').SetValue(None,System.Int32(3))
    state['type'].GetField('DelayBeforeCloneMs').SetValue(None,System.Int32(2000))
    state['type'].GetField('DelayAfterCloneMs').SetValue(None,System.Int32(5000))
    Rhino.RhinoApp.Idle += idle; scriptcontext.sticky['sampler_cache_replacement']=(state,idle,finish)
    state['component'].Expire(); state['task']=state['doc'].Solution.Start(state['mode'])
    if state['task'] is None: raise Exception('old solution not started')
except: finish('blocked',traceback.format_exc())
