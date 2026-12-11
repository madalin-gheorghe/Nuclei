"""Bounded asynchronous actual-image sampler prototype lifecycle observation."""
import os, json, time, traceback, clr, System, Rhino, scriptcontext
root=os.environ['NUCLEI_SAMPLER_GHIO_ROOT']
result={'status':'blocked','scope':'explicit actual-image sampler async repeated solutions','iterations':[]}
state={'doc':None,'loader':None,'deadline':time.time()+75,'task':None,'count':0}
def memory():
    process=System.Diagnostics.Process.GetCurrentProcess(); process.Refresh()
    return {'private_bytes':int(process.PrivateMemorySize64),'working_set':int(process.WorkingSet64),'managed_bytes':int(System.GC.GetTotalMemory(False))}
def finish(status,reason):
    result['status']=status; result['reason']=reason
    try:
        Rhino.RhinoApp.Idle -= idle
        if state['doc'] is not None: state['doc'].Close()
        if state['loader'] is not None: state['loader'].Close()
        result['memory_after_close']=memory()
    except: result['status']='blocked'; result['cleanup_error']=traceback.format_exc()
    System.IO.File.WriteAllText(os.path.join(root,'sampler-bridge-async-result.json'),json.dumps(result,sort_keys=True,allow_nan=False))
    scriptcontext.sticky.pop('sampler_bridge_async',None)
    Rhino.RhinoApp.RunScript('_-Exit _Enter',False)
def idle(sender,event):
    try:
        task=state['task']
        if time.time()>state['deadline']: finish('blocked','idle deadline'); return
        if task.IsFaulted: finish('blocked','task faulted: '+str(task.Exception)); return
        if task.IsCanceled: finish('blocked','task cancelled'); return
        if not task.IsCompleted: return
        phase=str(task.Result.Phase)
        if phase!='Completed': finish('blocked','phase '+phase); return
        component=state['component']; input_tree=list(component.Parameters.Inputs)[0].State.Data.Tree()
        resolved=[[float(x.Item.X),float(x.Item.Y),float(x.Item.Z)] for x in input_tree.NonNullPears]
        if resolved!=state['expected']['inputs']: raise Exception('async effective input mismatch')
        tree=list(component.Parameters.Outputs)[0].State.Data.Tree()
        values=[float(x.Item) for x in tree.NonNullPears]; paths=[str(x) for x in tree.Paths]
        expected=state['expected']
        if paths!=expected['paths'] or len(values)!=len(expected['values']) or any(abs(a-b)>1e-12 for a,b in zip(values,expected['values'])): raise Exception('async output mismatch')
        result['iterations'].append({'phase':phase,'paths':paths,'values':values})
        state['count']+=1
        if state['count']>=12:
            result['process_contexts']=[str(x) for x in state['contexts']]
            result['peak_calls']=int(state['type'].GetField('PeakCalls').GetValue(None))
            result['active_calls_after_solve']=int(state['type'].GetField('ActiveCalls').GetValue(None))
            result['memory_after_solve']=memory()
            if len(result['process_contexts'])!=72 or result['active_calls_after_solve']!=0: raise Exception('unexpected Process call count or active calls')
            finish('observed','twelve asynchronous solutions completed'); return
        component.Expire(); state['task']=state['doc'].Solution.Start(state['mode'])
        if state['task'] is None: raise Exception('Start returned no task')
    except: finish('blocked',traceback.format_exc())
try:
    clr.AddReference('Grasshopper2')
    from Grasshopper2.Doc import Document, DocumentIO, SolutionMode
    baseline=json.loads(System.IO.File.ReadAllText(os.path.join(root,'sampler-bridge-baseline.json')))
    if baseline['status']!='pass' or baseline['settings']['path'] is not None: raise Exception('baseline lacks portable passing evidence')
    state['expected']=baseline['gh1']; path=os.path.join(root,'sampler-bridge.ghz')
    prior=list(Document.AllDocuments); state['loader']=Document.NewInertDocument()
    if not DocumentIO(state['loader'],False,False,True,False).Open(path,System.Array[Document]([]),None): raise Exception('open failed')
    found=[d for d in Document.AllDocuments if not any(System.Object.ReferenceEquals(d,x) for x in prior) and d.File is not None and str(d.File.Path)==path]
    if len(found)!=1: raise Exception('document ambiguous')
    state['doc']=found[0]; hits=[o for o in found[0].Objects.PrimaryAndSecondary if str(o.GetType().FullName)=='SamplerBridgePrototype.ExplicitSampler']
    if len(hits)!=1: raise Exception('component ambiguous')
    state['component']=hits[0]; state['mode']=SolutionMode.Regular
    state['type']=hits[0].GetType(); state['contexts']=state['type'].GetField('ProcessContexts').GetValue(None)
    result['baseline_payload_sha256']=baseline['payload_sha256']
    result['memory_before_solve']=memory()
    result['limitations']=['Twelve repeated solutions only; raw memory observations are not leak/performance acceptance.', 'Explicit component only; automatic conversion and full 07 workflow not tested.']
    Rhino.RhinoApp.Idle += idle; scriptcontext.sticky['sampler_bridge_async']=(state,idle,finish)
    state['component'].Expire()
    state['task']=state['doc'].Solution.Start(SolutionMode.Regular)
    if state['task'] is None: raise Exception('Start returned no task')
except: finish('blocked',traceback.format_exc())
