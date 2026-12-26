"""Disposable visible timing probe, controlled through a task-local JSON file."""
import shutil,hashlib,time
from Grasshopper2.UI import Editor
from Grasshopper2.Doc import DocumentState,ObjectDisplay
from Eto.Forms import Application,UITimer
from Eto.Drawing import SizeF
from System import Action
SolutionServer.EnableSolutions=False
original=os.path.join(repo,'development/gh2-layouts/scratch','05_Growth_2_Layout_Review','05_Growth 2.ghz')
if result['mode'].endswith('06'):original=os.path.join(repo,'development/gh2-layouts/scratch','Approved_Definitions','06_Multiple Populations.ghz')
source_hash=hashlib.sha256(open(original,'rb').read()).hexdigest()
copy=os.path.join(root,'pan-probe.ghz');shutil.copyfile(original,copy)
doc=reopen(copy);editor=Editor.Instance;editor.Documents.Push(doc,None)
doc.State=DocumentState.Active;doc.Display.Enabled=True;doc.Display.DrawMeshes=True
s=solver(doc);ins=list(s.Parameters.Inputs)
for i in (0,1):Connections.DisconnectAllInputs(ins[i],None)
boolean(ins[0],True);boolean(ins[1],False)
limit=System.Activator.CreateInstance(assembly.GetType('Nuclei4.GH2.Gh2Iterations',True))
doc.Objects.Add(limit,PointF(0,0));integer(list(limit.Parameters.Inputs)[0],100000)
Connections.Connect(list(limit.Parameters.Outputs)[0],ins[4],None)
canvas=editor.Canvas
api={}
for name,obj in [('canvas',canvas),('editor',editor),('solution',doc.Solution)]:
    api[name]={'type':str(obj.GetType().FullName),
        'properties':[str(p) for p in obj.GetType().GetProperties(flags|BindingFlags.Static)],
        'methods':[str(m) for m in obj.GetType().GetMethods(flags|BindingFlags.Static) if any(w in m.Name.lower() for w in ('pan','project','view','draw','move'))],
        'events':[str(e) for e in obj.GetType().GetEvents()]}
System.IO.File.WriteAllText(os.path.join(root,'api.json'),json.dumps(api,indent=2))
watch=System.Diagnostics.Stopwatch.StartNew()
samples=System.Collections.Concurrent.ConcurrentQueue[System.String]()
state={'phase':'ready','idle':0,'main':0,'command':None,'started':False,'closed':False,'heartbeat':-1}
pan_timer=UITimer();pan_timer.Interval=1./60
pan_state={'n':0}
def pan_tick(sender,args):
    pan_state['n']+=1
    delta=3 if (pan_state['n']//30)%2==0 else -3
    canvas.Projection=canvas.Projection.PerformPan(SizeF(delta,0))
    canvas.ScheduleRedraw()
pan_timer.Elapsed+=pan_tick
def now():return float(watch.Elapsed.TotalMilliseconds)
def sample_inner(sender):
    if state['closed']:return
    samples.Enqueue(json.dumps([now(),int(get(s,'iteration')),state['phase'],state['idle'],state['main'],float(canvas.FullFrameDuration.TotalMilliseconds),pan_state['n']]))
    second=int(now()/1000)
    if second!=state['heartbeat']:
        state['heartbeat']=second
        try:System.IO.File.WriteAllText(os.path.join(root,'heartbeat.json'),json.dumps({'seconds':second,'phase':state['phase'],'iteration':int(get(s,'iteration')),'gpu_fault':str(get(s,'gpuFaultMessage')),'pan_updates':pan_state['n']}))
        except System.IO.IOException:pass
    command=os.path.join(root,'command.json')
    if os.path.exists(command):
        text=System.IO.File.ReadAllText(command)
        if text!=state['command']:
            state['command']=text
            try:
                c=json.loads(text)
                Application.Instance.AsyncInvoke(Action(lambda:apply(c)))
            except:pass
def idle(sender,args):state['idle']+=1
def main(sender,args):state['main']+=1
sample_gate=System.Threading.SemaphoreSlim(1,1)
def sample(sender):
    if not sample_gate.Wait(0):return
    try:sample_inner(sender)
    except Exception:pass # Telemetry must never terminate the host.
    finally:sample_gate.Release()
def apply(c):
    try:
        state['phase']=c['phase']
        restart=False
        if c.get('start'):
            boolean(ins[0],False);boolean(ins[1],True);restart=True
        if 'pan' in c:
            if c['pan']:pan_timer.Start()
            else:pan_timer.Stop()
        if 'preview' in c:
            for o in doc.Objects.PrimaryAndSecondary:
                if o.GetType().Name=='Gh2VoxelPreviewComponent':o.Display=ObjectDisplay.Visible if c['preview'] else ObjectDisplay.Hidden;o.Expire()
            restart=True
        if restart:s.Expire();doc.Solution.Start(SolutionMode.Regular)
        if c.get('stop'):finish()
    except:
        System.IO.File.WriteAllText(os.path.join(root,'command-error.txt'),traceback.format_exc())
def started(sender,args):samples.Enqueue(json.dumps([now(),'solution-start',state['phase']]))
def stopped(sender,args):
    samples.Enqueue(json.dumps([now(),'solution-stop',state['phase']]))
    samples.Enqueue(json.dumps([now(),'frame',state['phase'],int(get(s,'iteration'))]))
def finish():
    state['closed']=True;timer.Dispose();pan_timer.Stop();sequence_timer.Stop()
    Rhino.RhinoApp.Idle-=idle;Rhino.RhinoApp.MainLoop-=main
    doc.Solution.SolutionStarted-=started;doc.Solution.SolutionStopped-=stopped
    boolean(ins[1],False)
    result['status']='pass';result['source_unchanged']=source_hash==hashlib.sha256(open(original,'rb').read()).hexdigest()
    result['samples']=[json.loads(str(v)) for v in samples.ToArray()]
    result['gpu_fault']=str(get(s,'gpuFaultMessage'));result.pop('_deferred',None)
    System.IO.File.WriteAllText(os.path.join(root,'result.json'),json.dumps(result,indent=2))
    doc.Close();Rhino.RhinoApp.RunScript('_-Exit _Enter',False)
Rhino.RhinoApp.Idle+=idle;Rhino.RhinoApp.MainLoop+=main
doc.Solution.SolutionStarted+=started;doc.Solution.SolutionStopped+=stopped
timer=System.Threading.Timer(System.Threading.TimerCallback(sample),None,0,10)
sequence_timer=UITimer();sequence_timer.Interval=.1
sequence={'start':None,'index':-1}
phases=[('warmup',False,True,20 if result['mode'].endswith('06') else 3),('baseline',False,True,8),('pan',True,True,8),('recovered',False,True,8),('hidden-baseline',False,False,8),('hidden-pan',True,False,8),('hidden-recovered',False,False,8)]
def sequence_tick(sender,args):
    if sequence['start'] is None or now()-sequence['start']>=phases[sequence['index']][3]*1000:
        sequence['index']+=1
        if sequence['index']>=len(phases):finish();return
        phase,pan,preview,duration=phases[sequence['index']]
        apply({'phase':phase,'pan':pan,'preview':preview,'start':sequence['index']==0})
        sequence['start']=now()
sequence_timer.Elapsed+=sequence_tick
result['_deferred']=True
SolutionServer.EnableSolutions=True;s.Expire();doc.Solution.Start(SolutionMode.Regular)
System.IO.File.WriteAllText(os.path.join(root,'ready.json'),json.dumps({'status':'ready','root':root}))
sequence_timer.Start()
