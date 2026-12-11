"""Observe GH2 TimerObject with three shared disposable targets in Rhino.

No source definition is opened or modified. Timing/CPU are observations, not
performance claims or GH1 equivalence. The idle callback owns bounded phases.
"""
import clr
import json
import os
import traceback
import System
import Rhino
from System.Reflection import BindingFlags

root = System.Environment.GetEnvironmentVariable('NUCLEI_NATIVE_TIMER_ROOT')
active_seconds = float(System.Environment.GetEnvironmentVariable('NUCLEI_NATIVE_TIMER_SECONDS') or '4')
delay_ms = int(System.Environment.GetEnvironmentVariable('NUCLEI_NATIVE_TIMER_DELAY_MS') or '250')
result = {'status':'blocked', 'scope':'native GH2 shared timer exploratory host sample',
          'limits':'timings and CPU are observations only; no GH1 parity or performance claim',
          'events':[], 'phases':{}, 'environment':{}}
state = {'doc':None, 'loader':None, 'timer':None, 'solver':None, 'targets':[],
         'phase':'setup', 'phase_start':None, 'last':None, 'handlers':[], 'idle':False,
         'watch':System.Diagnostics.Stopwatch.StartNew(), 'closed_event_count':None}
flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic


def progress(message): System.IO.File.WriteAllText(os.path.join(root,'progress.txt'), message)
def event(label):
    result['events'].append({'phase':state['phase'], 'event':label,
                             'elapsed_ms':float(state['watch'].Elapsed.TotalMilliseconds)})
def solution_started(sender, args): event('solution_started')
def solution_completed(sender, args): event('solution_completed')
def solution_cancelled(sender, args): event('solution_cancelled')
def solution_faulted(sender, args): event('solution_faulted')
def first_expired(sender, args): event('target_1_expired')
def second_expired(sender, args): event('target_2_expired')
def solver_expired(sender, args): event('solver_expired')


def attach(doc, targets, solver):
    doc.Solution.SolutionStarted += solution_started; doc.Solution.SolutionCompleted += solution_completed
    doc.Solution.SolutionCancelled += solution_cancelled; doc.Solution.SolutionFaulted += solution_faulted
    targets[0].Expired += first_expired; targets[1].Expired += second_expired; solver.Expired += solver_expired
    # Keep delegates and document alive until close observation completes.
    state['handlers'].append((doc, targets, solver))


def field(obj, name):
    member = obj.GetType().GetField(name, flags)
    if member is None: raise Exception('missing solver field ' + name)
    return member.GetValue(obj)


def timer_metadata(timer):
    return {'delay_ms':float(timer.Delay.TotalMilliseconds), 'running':bool(timer.Running),
            'manual':bool(timer.Manual), 'target_ids':[str(x) for x in timer.TargetIds],
            'resolved_targets':[{'id':str(x.InstanceId),'type':x.GetType().FullName} for x in timer.Targets]}


def counts():
    out = dict((name, 0) for name in
               ('solution_started','solution_completed','solution_cancelled','solution_faulted',
                'target_1_expired','target_2_expired','solver_expired'))
    for entry in list(result['events']):
        label = entry['event']
        if label in out: out[label] += 1
    return out


def begin_phase(name):
    state['phase']=name; state['phase_start']=state['watch'].Elapsed.TotalMilliseconds
    result['phases'][name]={'start_ms':float(state['phase_start']), 'start_counts':counts(),
                            'cpu_start_ms':float(System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime.TotalMilliseconds)}
    progress(name)


def end_phase():
    p=result['phases'][state['phase']]; p['end_ms']=float(state['watch'].Elapsed.TotalMilliseconds)
    p['end_counts']=counts(); p['cpu_end_ms']=float(System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime.TotalMilliseconds)
    if state['solver'] is not None:
        p['iteration']=int(field(state['solver'],'iteration')); p['gpu_fault']=str(field(state['solver'],'gpuFaultMessage'))
    if state['timer'] is not None: p['timer']=timer_metadata(state['timer'])


def elapsed(seconds): return state['watch'].Elapsed.TotalMilliseconds-state['phase_start'] >= seconds*1000


def save_and_close():
    from Grasshopper2.Doc import DocumentIO, FileContents, BackupMethod
    doc=state['doc']; path=os.path.join(root,'native-shared-timer.ghz')
    state['saved_ids']={'timer':str(state['timer'].InstanceId), 'solver':str(state['solver'].InstanceId),
                        'targets':[str(x.InstanceId) for x in state['targets']]}
    result['saved_before_close']=timer_metadata(state['timer'])
    if not DocumentIO(doc,False,False,True,False).SaveCopy(path,FileContents.Small,getattr(BackupMethod,'None'),None):
        raise Exception('saving disposable timer graph failed')
    state['saved_path']=path
    # Test closure while a live timer is armed; never save this state again.
    state['timer'].Manual=False; state['timer'].Running=True
    doc.Close(); state['doc']=None; state['solver']=None; state['timer']=None
    state['closed_event_count']=len(result['events'])


def reopen():
    from Grasshopper2.Doc import Document, DocumentIO
    prior=list(Document.AllDocuments); loader=Document.NewInertDocument(); state['loader']=loader
    io=DocumentIO(loader,False,False,True,False)
    if not io.Open(state['saved_path'],System.Array[Document]([]),None):
        raise Exception('reopening disposable timer graph failed')
    # Independent diagnostic only: a failure here must not conceal the original
    # reopened-object check. Never attach the extra constructed timer to a document.
    try:
        clr.AddReference('GrasshopperIO')
        from Grasshopper2.Parameters.Special import TimerObject
        from GrasshopperIO import Name
        root_node=io.DocumentRoot
        if root_node is None: raise Exception('DocumentRoot missing despite RetainRoot')
        objects_node=root_node.FindNode(Name('Objects'))
        if objects_node is None: raise Exception('Objects node missing')
        candidates=[]
        for index in range(32):
            blob=objects_node.FindNode(Name('blob', index))
            if blob is None: continue
            obj=blob.FindNode(Name('obj'))
            if obj is None: continue
            item=obj.FindItem(Name('TargetIds'))
            if item is not None: candidates.append((index,obj,item))
        if len(candidates)!=1: raise Exception('timer reader candidate count: '+str(len(candidates)))
        index,obj,item=candidates[0]
        reader_ids=[str(value) for value in item.GetGuidArray]
        result['reader_diagnostic']={'blob_index':index,'archive_target_ids':reader_ids}
        reconstructed=TimerObject(obj)
        result['reader_diagnostic']['unattached_timer_target_ids']=[str(value) for value in reconstructed.TargetIds]
        result['reader_diagnostic']['unattached_delay_ms']=float(reconstructed.Delay.TotalMilliseconds)
        result['reader_diagnostic']['unattached_running']=bool(reconstructed.Running)
    except:
        result.setdefault('reader_diagnostic',{})['error']=traceback.format_exc()
    found=[d for d in Document.AllDocuments if not any(System.Object.ReferenceEquals(d,x) for x in prior)
           and d.File is not None and str(d.File.Path)==state['saved_path']]
    if len(found)!=1: raise Exception('reopened graph ambiguous')
    doc=found[0]; state['doc']=doc; objects=list(doc.Objects.PrimaryAndSecondary)
    def by_id(value):
        matches=[o for o in objects if str(o.InstanceId)==value]
        if len(matches)!=1: raise Exception('saved object identity missing or ambiguous')
        return matches[0]
    timer=by_id(state['saved_ids']['timer']); solver=by_id(state['saved_ids']['solver'])
    targets=[by_id(i) for i in state['saved_ids']['targets']]
    state['timer']=timer; state['solver']=solver; state['targets']=targets
    result['reopened']=timer_metadata(timer); attach(doc,targets,solver)
    if result['reopened']['delay_ms'] != result['saved_before_close']['delay_ms'] or result['reopened']['manual'] != result['saved_before_close']['manual']:
        raise Exception('timer delay or manual state changed after reopen')


def finish():
    try:
        if state['idle']: Rhino.RhinoApp.Idle -= on_idle; state['idle']=False
        if state['timer'] is not None: state['timer'].Running=False
        if state['doc'] is not None: state['doc'].Close(); state['doc']=None
        if state['loader'] is not None: state['loader'].Close(); state['loader']=None
    except:
        result['cleanup_error']=traceback.format_exc(); result['status']='blocked'
    path=os.path.join(root,'native-timer-result.json'); System.IO.File.WriteAllText(path+'.tmp',json.dumps(result,sort_keys=True))
    System.IO.File.Move(path+'.tmp',path)
    progress('result written; requesting task-owned Rhino exit')
    Rhino.RhinoApp.RunScript('_-Exit _Enter',False)


def on_idle(sender,args):
    try:
        phase=state['phase']
        if phase=='active' and elapsed(active_seconds):
            end_phase(); state['timer'].Running=False; begin_phase('stop_settle')
        elif phase=='stop_settle' and elapsed(0.75):
            end_phase(); begin_phase('stopped_quiet')
        elif phase=='stopped_quiet' and elapsed(0.75):
            end_phase(); save_and_close(); begin_phase('closed_quiet')
        elif phase=='closed_quiet' and elapsed(1.0):
            end_phase(); result['closed_events_after_close']=len(result['events'])-state['closed_event_count']
            reopen(); begin_phase('reopen_settle')
        elif phase=='reopen_settle' and elapsed(1.0):
            end_phase(); result['reopened_after_settle']=timer_metadata(state['timer'])
            expected=set(result['saved_before_close']['target_ids'])
            actual=set(result['reopened_after_settle']['target_ids'])
            if actual != expected:
                raise Exception('timer target IDs changed after reopen and idle settle')
            state['timer'].Manual=False; state['timer'].Running=True; begin_phase('reopened_active')
        elif phase=='reopened_active' and elapsed(active_seconds):
            end_phase(); state['timer'].Running=False; state['timer'].Manual=True; state['timer'].Running=True; begin_phase('manual_observation')
        elif phase=='manual_observation' and elapsed(1.0):
            end_phase(); result['status']='observed'; finish()
    except:
        result['reason']=traceback.format_exc(); finish()


try:
    clr.AddReference('Grasshopper2')
    from Grasshopper2.Doc import Document, SolutionMode
    from Grasshopper2.Parameters import Connections
    from Grasshopper2.Parameters.Special import TimerObject
    from Rhino.Geometry import Point3d
    from Eto.Drawing import PointF
    from System.Threading import CancellationTokenSource
    progress('constructing native GH2 timer graph')
    result['environment']={'processor_count':int(System.Environment.ProcessorCount),
                           'processor_identifier':System.Environment.GetEnvironmentVariable('PROCESSOR_IDENTIFIER'),
                           'rhino_version':str(Rhino.RhinoApp.Version), 'delay_ms':delay_ms}
    assembly=next(a for a in System.AppDomain.CurrentDomain.GetAssemblies() if a.GetName().Name=='Nuclei4.GH2')
    parts=[System.Activator.CreateInstance(assembly.GetType('Nuclei4.GH2.'+name)) for name in
           ('ConstructVoxels','SlimeParticleGroup','SolverGpu','Gh2Iterations','Gh2Iterations')]
    doc=Document.NewInertDocument(); state['doc']=doc
    for i,part in enumerate(parts):
        if not doc.Objects.Add(part,PointF(i*180,200)): raise Exception('adding fixture object failed')
    voxel,group,solver,target1,target2=parts; state['solver']=solver; state['targets']=[target1,target2]
    vi,gi,si=[list(o.Parameters.Inputs) for o in (voxel,group,solver)]
    vo,go=[list(o.Parameters.Outputs) for o in (voxel,group)]
    vi[1].Set(System.Array[System.Int32]([16])); vi[2].Set(System.Array[System.Int32]([16]))
    gi[1].Set(System.Array[Point3d]([Point3d(4.5,4.5,0.5),Point3d(10.5,10.5,0.5)]))
    for source,target in ((vo[0],gi[0]),(vo[0],si[0]),(go[0],si[1])):
        if not Connections.Connect(source,target,None): raise Exception('fixture connection failed')
    si[2].Set(System.Array[System.Boolean]([False])); si[3].Set(System.Array[System.Boolean]([True])); si[4].Set(System.Array[System.Boolean]([True]))
    sol=doc.Solution.StartWait(CancellationTokenSource(),SolutionMode.Regular)
    if str(sol.Phase)!='Completed' or field(solver,'snapshot') is None or field(solver,'gpuFaultMessage') is not None:
        raise Exception('fixture reset failed')
    si[4].Set(System.Array[System.Boolean]([False])); si[4].Expire(); solver.Expire()
    timer=TimerObject(); state['timer']=timer
    if not doc.Objects.Add(timer,PointF(300,600)): raise Exception('adding TimerObject failed')
    timer.Delay=System.TimeSpan.FromMilliseconds(delay_ms); timer.Manual=False; timer.Running=False
    for item in (solver,target1,target2):
        if not timer.AddTarget(item.InstanceId): raise Exception('TimerObject.AddTarget rejected ' + str(item.InstanceId))
    result['initial_timer']=timer_metadata(timer)
    expected={str(x.InstanceId) for x in (solver,target1,target2)}
    if set(result['initial_timer']['target_ids']) != expected or len(result['initial_timer']['resolved_targets']) != 3:
        raise Exception('shared timer targets did not resolve')
    attach(doc,[target1,target2],solver)
    timer.Running=True; begin_phase('active'); Rhino.RhinoApp.Idle += on_idle; state['idle']=True
except:
    result['reason']=traceback.format_exc(); finish()
