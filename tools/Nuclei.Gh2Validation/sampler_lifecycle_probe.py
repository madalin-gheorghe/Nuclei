"""Observe DocumentChanged during remove, close, reopen and pending Process."""
import os, json, time, traceback, clr, System, Rhino, scriptcontext
root=os.environ['NUCLEI_SAMPLER_GHIO_ROOT']; result={'status':'blocked','scope':'passive GH2 document lifecycle callbacks'}
state={'docs':[],'deadline':time.time()+30,'phase':'setup'}
def events(): return [str(x) for x in state['events']]
def finish(status,reason):
    result['status']=status; result['reason']=reason
    try:
        Rhino.RhinoApp.Idle -= idle
        for doc in state['docs']: doc.Close()
    except: result['status']='blocked'; result['cleanup_error']=traceback.format_exc()
    result['events_final']=events() if 'events' in state else []
    System.IO.File.WriteAllText(os.path.join(root,'sampler-lifecycle-result.json'),json.dumps(result,sort_keys=True))
    scriptcontext.sticky.pop('sampler_lifecycle',None)
    Rhino.RhinoApp.RunScript('_-Exit _Enter',False)
def idle(sender,event):
    try:
        if time.time()>state['deadline']: finish('blocked','idle deadline'); return
        active=int(state['type'].GetField('Active').GetValue(None))
        if state['phase']=='closed_pending':
            if active!=0 or not state['task'].IsCompleted: return
            result['task_status_after_close']=str(state['task'].Status)
            result['events_after_process_finished']=events()
            finish('observed','lifecycle events recorded'); return
        if active<1: return
        result['events_before_pending_close']=events(); result['active_before_close']=active
        start=time.time(); state['pending'].Close(); result['close_seconds']=time.time()-start; state['docs'].remove(state['pending'])
        result['events_after_pending_close']=events(); result['active_after_close']=int(state['type'].GetField('Active').GetValue(None))
        state['type'].GetField('DelayProcess').SetValue(None,False)
        state['phase']='closed_pending'
    except: finish('blocked',traceback.format_exc())
try:
    clr.AddReference('Grasshopper2')
    from Grasshopper2.Doc import Document, DocumentIO, FileContents, BackupMethod, SolutionMode
    from Eto.Drawing import PointF
    assembly=next(a for a in System.AppDomain.CurrentDomain.GetAssemblies() if a.GetName().Name=='SamplerLifecycleProbe')
    t=assembly.GetType('SamplerLifecycleProbe.ContextComponent',True); state['type']=t; state['events']=t.GetField('Events').GetValue(None)
    doc=Document.NewInertDocument(); state['docs'].append(doc); component=System.Activator.CreateInstance(t)
    if not doc.Objects.Add(component,PointF(100,100)): raise Exception('add failed')
    result['after_add']=events(); doc.Objects.Remove(component); result['after_remove']=events()
    if not doc.Objects.Add(component,PointF(100,100)): raise Exception('re-add failed')
    result['after_readd']=events(); path=os.path.join(root,'lifecycle.ghz')
    if not DocumentIO(doc,False,False,True,False).SaveCopy(path,FileContents.Small,getattr(BackupMethod,'None'),None): raise Exception('save failed')
    doc.Close(); state['docs'].remove(doc); result['after_close']=events()
    prior=list(Document.AllDocuments); loader=Document.NewInertDocument(); state['docs'].append(loader)
    if not DocumentIO(loader,False,False,True,False).Open(path,System.Array[Document]([]),None): raise Exception('open failed')
    found=[d for d in Document.AllDocuments if not any(System.Object.ReferenceEquals(d,x) for x in prior) and d.File is not None and str(d.File.Path)==path]
    if len(found)!=1: raise Exception('reopen ambiguous')
    state['docs'].append(found[0]); result['after_reopen']=events(); found[0].Close(); state['docs'].remove(found[0]); result['after_reopened_close']=events()
    pending=Document.NewInertDocument(); state['docs'].append(pending); state['pending']=pending
    part=System.Activator.CreateInstance(t)
    if not pending.Objects.Add(part,PointF(100,100)): raise Exception('pending add failed')
    t.GetField('DelayProcess').SetValue(None,True); Rhino.RhinoApp.Idle += idle; scriptcontext.sticky['sampler_lifecycle']=(state,idle,finish)
    state['task']=pending.Solution.Start(SolutionMode.Regular)
    if state['task'] is None: raise Exception('pending Start returned no task')
except: finish('blocked',traceback.format_exc())
