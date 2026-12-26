"""Exercise continuous Run without assuming one iteration per UI Idle event."""
import shutil,hashlib
from Eto.Forms import UITimer
SolutionServer.EnableSolutions=False
original=os.path.join(repo,'development/gh2-layouts/scratch','05_Growth_2_Layout_Review','05_Growth 2.ghz')
digest=hashlib.sha256(open(original,'rb').read()).hexdigest()
copy=os.path.join(root,'lifecycle-copy.ghz');shutil.copyfile(original,copy)
doc=reopen(copy);s=solver(doc);ins=list(s.Parameters.Inputs)
for i in (0,1):Connections.DisconnectAllInputs(ins[i],None)
limit=System.Activator.CreateInstance(assembly.GetType('Nuclei4.GH2.Gh2Iterations',True))
doc.Objects.Add(limit,PointF(0,0));lp=list(limit.Parameters.Inputs)[0];integer(lp,100000)
Connections.Connect(list(limit.Parameters.Outputs)[0],ins[4],None)
boolean(ins[0],True);boolean(ins[1],False)
state={'phase':'reset','deadline':System.DateTime.UtcNow.AddSeconds(35),'closed':False}
result['states']=[];result['_deferred']=True
timer=UITimer();timer.Interval=.01
def start():s.Expire();doc.Solution.Start(SolutionMode.Regular)
def finish(error=None):
    timer.Stop();timer.Elapsed-=tick
    result['status']='pass' if error is None else 'failed'
    if error:result['reason']=error
    result['source_unchanged']=digest==hashlib.sha256(open(original,'rb').read()).hexdigest()
    result.pop('_deferred',None)
    System.IO.File.WriteAllText(os.path.join(root,'result.json'),json.dumps(result,indent=2))
    if not state['closed']:doc.Close()
    Rhino.RhinoApp.RunScript('_-Exit _Enter',False)
def tick(sender,args):
    try:
        if System.DateTime.UtcNow>state['deadline']:raise Exception('Timed out at '+state['phase'])
        if s.State.FaultException is not None:raise Exception(str(s.State.FaultException))
        if get(s,'gpuFaultMessage'):raise Exception(str(get(s,'gpuFaultMessage')))
        i=int(get(s,'iteration'));phase=state['phase'];now=System.DateTime.UtcNow
        if phase=='run' and i>=5:
            boolean(ins[1],False);state['phase']='pausing';start();return
        if not state['closed'] and doc.Solution.State.CurrentlyRunning is not None:return
        if phase=='reset':
            if i!=0 or get(s,'engine') is None:raise Exception('Initial reset failed')
            result['states'].append(['Reset',i]);boolean(ins[0],False);boolean(ins[1],True)
            state['phase']='run';start()
        elif phase=='pausing':
            state['held']=i;state['engine']=get(s,'engine');state['field']=get(s,'outputField');state['at']=now;state['phase']='hold'
        elif phase=='hold':
            if i!=state['held'] or not System.Object.ReferenceEquals(state['engine'],get(s,'engine')) or not System.Object.ReferenceEquals(state['field'],get(s,'outputField')):raise Exception('Pause changed simulation state')
            if (now-state['at']).TotalSeconds<.3:return
            result['states'].append(['Run off holds',i]);boolean(ins[0],True);boolean(ins[1],True);state['phase']='reset-again';start()
        elif phase=='reset-again':
            if i!=0 or get(s,'engine') is None or System.Object.ReferenceEquals(state['engine'],get(s,'engine')):raise Exception('Reset after Run did not recreate iteration0')
            result['states'].append(['Reset with Run on',i]);integer(lp,3);limit.Expire();boolean(ins[0],False);state['phase']='limit';start()
        elif phase=='limit':
            if i>3:raise Exception('Iteration cap exceeded')
            if i<3:return
            state['at']=now;state['phase']='limit-hold'
        elif phase=='limit-hold':
            if i!=3:raise Exception('Iteration cap did not hold')
            if (now-state['at']).TotalSeconds<.3:return
            result['states'].append(['Limit holds',i]);integer(lp,100000);limit.Expire();state['phase']='close-running';start()
        elif phase=='close-running' and i>=5:
            doc.Close();state['closed']=True;state['at']=now;state['closed_iteration']=int(get(s,'iteration'));state['phase']='closed'
        elif phase=='closed':
            if s.Document is not None or get(s,'engine') is not None or get(s,'pendingContinuation') is not None:raise Exception('Detach retained a session or continuation')
            if (now-state['at']).TotalSeconds<.3:return
            if int(get(s,'iteration'))!=state['closed_iteration']:raise Exception('Detached solver continued')
            result['states'].append(['Closed while running; session disposed',int(get(s,'iteration'))]);finish()
    except:finish(traceback.format_exc())
timer.Elapsed+=tick
SolutionServer.EnableSolutions=True;start();timer.Start()
