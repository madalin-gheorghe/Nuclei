"""Observe asynchronous GH2 Start in a disposable inert document."""
import os, json, time, traceback, clr, System, Rhino, scriptcontext
root=os.environ['NUCLEI_SAMPLER_GHIO_ROOT']
result={'status':'blocked','scope':'asynchronous GH2 Process context in inert document'}
state={'doc':None,'deadline':time.time()+30,'last_phase':None}
def finish(status, reason):
    result['status']=status; result['reason']=reason
    try:
        Rhino.RhinoApp.Idle -= idle
        if state['doc'] is not None: state['doc'].Close()
    except: result['status']='blocked'; result['cleanup_error']=traceback.format_exc()
    System.IO.File.WriteAllText(os.path.join(root,'sampler-thread-async-result.json'),json.dumps(result,sort_keys=True))
    scriptcontext.sticky.pop('sampler_thread_async',None)
    Rhino.RhinoApp.RunScript('_-Exit _Enter',False)
def idle(sender,event):
    try:
        task=state['task']
        if task.IsFaulted: finish('blocked','task faulted: '+str(task.Exception)); return
        if task.IsCanceled: finish('blocked','task cancelled'); return
        if task.IsCompleted:
            phase=str(task.Result.Phase); state['last_phase']=phase
            result['solution_phase']=phase
            result['process_contexts']=[str(x) for x in state['contexts']]
            if phase!='Completed': finish('blocked','solution phase '+phase); return
            if len(result['process_contexts'])!=3: finish('blocked','expected exactly three Process calls'); return
            finish('observed','three passive components completed'); return
        if time.time()>state['deadline']: finish('blocked','idle deadline; task status='+str(task.Status))
    except: finish('blocked',traceback.format_exc())
try:
    clr.AddReference('Grasshopper2')
    from Grasshopper2.Doc import Document, SolutionMode
    from Eto.Drawing import PointF
    assembly=next(a for a in System.AppDomain.CurrentDomain.GetAssemblies() if a.GetName().Name=='SamplerThreadProbe')
    t=assembly.GetType('SamplerThreadProbe.ContextComponent',True)
    state['contexts']=t.GetField('Contexts').GetValue(None); state['doc']=Document.NewInertDocument()
    for i in range(3):
        component=System.Activator.CreateInstance(t)
        if not state['doc'].Objects.Add(component,PointF(i*180,100)): raise Exception('component add failed')
    current=System.Threading.Thread.CurrentThread
    result['caller_thread']={'id':int(current.ManagedThreadId),'apartment':str(current.GetApartmentState()),'pool':bool(current.IsThreadPoolThread)}
    result['limitations']=['Inert document and three passive components only; no GH1 evaluation or threading safety assertion.']
    Rhino.RhinoApp.Idle += idle
    scriptcontext.sticky['sampler_thread_async']=(state,idle,finish)
    state['task']=state['doc'].Solution.Start(SolutionMode.Regular)
    if state['task'] is None: raise Exception('Start returned no task')
except: finish('blocked',traceback.format_exc())
