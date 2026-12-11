"""Summarize measured solution timing under a bounded native pan workload."""
import json,sys,statistics
from pathlib import Path
run=Path(sys.argv[1]);r=json.loads((run/'result.json').read_text())
assert r['status']=='pass' and r['source_unchanged'] and r['gpu_fault'] in ('None','')
out={'run':str(run),'status':'pass','phases':{}}
for phase in ('baseline','pan','recovered','hidden-baseline','hidden-pan','hidden-recovered'):
    raw=[v for v in r['samples'] if isinstance(v[1],int) and v[2]==phase]
    assert len(raw)>1,phase
    rows=[v for v in raw if v[0]>=raw[0][0]+1000]
    a,b=rows[0],rows[-1];seconds=(b[0]-a[0])/1000
    changed=[];previous=None
    for v in rows:
        if v[1]!=previous:changed.append(v[0]);previous=v[1]
    gaps=[y-x for x,y in zip(changed,changed[1:])]
    phases={'seconds':seconds,'iterations':b[1]-a[1],'iterations_per_second':(b[1]-a[1])/seconds,
            'idle_per_second':(b[3]-a[3])/seconds,'mainloop_per_second':(b[4]-a[4])/seconds,
            'pan_updates_per_second':(b[6]-a[6])/seconds,
            'canvas_frame_ms_median':statistics.median(v[5] for v in rows),
            'progress_gap_ms_median':statistics.median(gaps) if gaps else None,
            'progress_gap_ms_p95':sorted(gaps)[int((len(gaps)-1)*.95)] if gaps else None}
    events=[v for v in r['samples'] if v[1] in ('solution-start','solution-stop') and v[2]==phase and a[0]<=v[0]<=b[0]]
    durations=[];waits=[];start=stop=None
    for t,kind,_ in events:
        if kind=='solution-start':
            if stop is not None:waits.append(t-stop)
            start=t
        elif kind=='solution-stop':
            if start is not None:durations.append(t-start)
            stop=t
    phases['solution_ms_median']=statistics.median(durations) if durations else None
    phases['between_solutions_ms_median']=statistics.median(waits) if waits else None
    frames=[v for v in r['samples'] if v[1]=='frame' and v[2]==phase and a[0]<=v[0]<=b[0]]
    frame_gaps=[y[0]-x[0] for x,y in zip(frames,frames[1:]) if y[3]>x[3]]
    if frame_gaps:
        phases['frame_gap_ms_min']=min(frame_gaps)
        phases['frame_gap_ms_median']=statistics.median(frame_gaps)
        phases['frame_gap_ms_p95']=sorted(frame_gaps)[int((len(frame_gaps)-1)*.95)]
        phases['frame_gap_ms_stddev']=statistics.pstdev(frame_gaps)
    out['phases'][phase]=phases
(run/'timing-summary.json').write_text(json.dumps(out,indent=2))
for phase,v in out['phases'].items():
    print(phase,':',round(v['iterations_per_second'],1),'iter/s;',round(v['progress_gap_ms_p95'],1),'ms p95 gap;',round(v['between_solutions_ms_median'],1),'ms scheduling gap')
