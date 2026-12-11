"""Check a single warning-policy timer capture; no runtime behavior is inferred."""
import json, sys
from pathlib import Path

try:
    root=Path(sys.argv[1]); data=json.loads((root/'timer-idle.json').read_text(encoding='utf-8-sig'))
    summary=json.loads((root/'summary.json').read_text(encoding='utf-8-sig'))
    if data.get('status')!='observed' or summary.get('status')!='observed': raise ValueError('host capture was not observed')
    mode=data['case']
    if mode not in ('locked-direct','unlocked-direct','no-timer','native-gh2','shared-active','indirect-active','multiple-mixed','manual-direct','locked-shared'): raise ValueError('unsupported case')
    hosts=data['hosts']; initial=hosts['gh2']; reopened=hosts['gh2_reopened']
    failures=[]; blocked=[]
    def require(condition,message):
        if not condition: failures.append(message)
    def warnings(observation):
        if observation.get('messages_error') or 'messages' not in observation: raise ValueError('warning messages unavailable')
        return [m for m in observation['messages'] if m.get('level','').lower()=='warning' and
                'GH1 timer scheduling was not migrated' in (m.get('text','')+' '+m.get('info',''))]
    timers=data.get('configured_timers'); solver_id=data.get('gh1_solver_id')
    if timers is None or not solver_id: raise ValueError('configured timer identity missing')
    if mode in ('no-timer','native-gh2'): require(len(timers)==0,'unexpected timer')
    if mode in ('locked-direct','unlocked-direct','manual-direct','shared-active','locked-shared'):
        require(len(timers)==1,'expected one timer')
    if mode in ('indirect-active','multiple-mixed'): require(len(timers)==2,'expected two timers')
    if mode in ('shared-active','locked-shared') and len(timers)==1:
        require(solver_id in timers[0]['targets'] and len(timers[0]['targets'])>=2,'shared targets missing')
    if mode in ('locked-direct','locked-shared') and timers: require(timers[0]['locked'],'expected locked timer')
    if mode in ('unlocked-direct','shared-active','indirect-active') and timers:
        require(not timers[0]['locked'] and not timers[0]['manual'],'expected active timer')
    if mode=='indirect-active' and len(timers)==2:
        require(solver_id not in timers[0]['targets'] and solver_id in timers[0]['recursive_targets'],'indirect target not established')
    if mode=='multiple-mixed' and len(timers)==2:
        require(timers[0]['locked'] and not timers[1]['locked'] and solver_id in timers[1]['targets'],'mixed timer state missing')
    if mode=='manual-direct' and len(timers)==1: require(timers[0]['manual'] and not timers[0]['locked'],'manual mode missing')
    # Even locked/manual GH1 timers can be unlocked or manually triggered later;
    # warn whenever a timer targeting the solver was not migrated.
    expected_warning=mode not in ('no-timer','native-gh2')
    for label,record in (('converted',initial),('reopened',reopened)):
        require(bool(warnings(record['initial']))==expected_warning,label+' warning expectation differs')
        require(record['final']['iteration']==record['initial']['iteration'],label+' unexpectedly advanced during idle')
        require(not record['initial']['run_after_solution'],label+' scheduled unrequested continuous run')
    require(reopened['persistent_controls_match'] is True,'controls changed after reopen')
    if mode!='native-gh2':
        controls=initial['converted_controls_before_override']
        require(controls['run']['sources']==[] and controls['run']['items']==['False'],'migrated Run is not false')
        require(controls['step']['sources']==[] and controls['step']['items']==['True'],'migrated Step is not true')
    checks=reopened['controls']
    require(checks['external_solution_run_step_false']['iteration']==checks['run_false_stop']['iteration'],'paused external solution advanced')
    require(checks['step_true']['iteration']==checks['external_solution_run_step_false']['iteration']+1,'explicit Step did not advance once')
    require(checks['reset_true']['iteration']==0,'explicit Reset did not reset')
    require(checks['run_true']['run_after_solution'] is True,'explicit Run did not schedule continuation')
    result={'status':'mismatch' if failures else 'pass','case':mode,'failures':failures,
            'scope':'warning and paused-policy direct-timer sample; exact timer cadence intentionally unaccepted',
            'limitations':['Checks warning and paused controls only; GH1 timer cadence, manual triggers and shared-target coordination are not preserved.',
                           'Disabled GH1 documents and global timer blocking are not tested.',
                           'Warning text and durable flag are proposed contract; source implementation required.']}
except Exception as exc:
    result={'status':'blocked','reason':str(exc)}
print(json.dumps(result,sort_keys=True))
