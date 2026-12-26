"""Exercise the user's migrated Slime Intro via real Rhino Idle, on a copy."""
import shutil
SolutionServer.EnableSolutions=False
original=os.path.join(repo,'development/gh2-layouts/scratch','Current_Definitions','01_Slime Intro.ghz')
copy=os.path.join(root,'user-slime-copy.ghz');shutil.copyfile(original,copy)
doc=reopen(copy);s=solver(doc)
limit=next(o for o in doc.Objects.PrimaryAndSecondary if o.GetType().Name=='Gh2Iterations')
limit_input=list(limit.Parameters.Inputs)[0]
Connections.DisconnectAllInputs(limit_input,None);integer(limit_input,5);limit.Expire()
ins=list(s.Parameters.Inputs)
result['saved_run']={'original':original,'copy':copy,'external_flag':bool(get(s,'gh1ExternalSolutions')),'states':[],'cap':5}
if not get(s,'gh1ExternalSolutions'):raise Exception('Fixture lost the migration flag')
result['_deferred']=True
check={'phase':0,'deadline':System.DateTime.UtcNow.AddSeconds(25),'held':None}
def finish(error=None):
    Rhino.RhinoApp.Idle-=check_idle
    result['status']='pass' if error is None else 'failed'
    if error:result['saved_run']['reason']=error
    result.pop('_deferred',None)
    System.IO.File.WriteAllText(os.path.join(root,'result.json'),json.dumps(result,indent=2))
    doc.Close();Rhino.RhinoApp.RunScript('_-Exit _Enter',False)
def check_idle(sender,args):
    try:
        if System.DateTime.UtcNow>check['deadline']:raise Exception('Run stalled at iteration '+str(get(s,'iteration')))
        if doc.Solution.State.CurrentlyRunning is not None:return
        i=int(get(s,'iteration'))
        if get(s,'gpuFaultMessage'):raise Exception(str(get(s,'gpuFaultMessage')))
        if check['phase']==0:
            if i>=5:
                if i!=5:raise Exception('Iteration limit overrun')
                result['saved_run']['states'].append(['Continuous Run reached cap',i]);check['held']=System.DateTime.UtcNow;check['phase']=1
        elif check['phase']==1:
            if i!=5:raise Exception('Iteration advanced beyond limit')
            if (System.DateTime.UtcNow-check['held']).TotalSeconds>=.3:finish()
    except Exception:finish(traceback.format_exc())
Rhino.RhinoApp.Idle+=check_idle
SolutionServer.EnableSolutions=True
s.Expire();doc.Solution.Start(SolutionMode.Regular)
