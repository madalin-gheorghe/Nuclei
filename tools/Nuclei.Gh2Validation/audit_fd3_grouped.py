"""Offline independent topology and saved-input audits of grouped captures."""
import json, subprocess, sys
from pathlib import Path
batch=Path(sys.argv[1]).resolve();out=Path(sys.argv[2]).resolve()
if out.exists(): raise SystemExit('output already exists')
out.mkdir(parents=True)
tools=Path(__file__).resolve().parent
scripts={'02':('compare_transport_topology.py',True),'03':('compare_transport_topology.py',True),
 '04':('compare_growth_topology.py',True),'05':('compare_growth_topology.py',True),
 '06':('compare_multiple_populations_topology.py',False),'07':('compare_gradient_topology.py',False),
 '08':('compare_city_topology.py',True),'09':('compare_city_topology.py',True),
 '11':('compare_attractor2_topology.py',False),'12':('compare_vector1_topology.py',False),
 '13':('compare_vector2_integrated_topology.py',False),'14':('compare_3d_intro_topology.py',False),
 '16':('compare_ants_intro_topology.py',False),'17':('compare_ants_complex_topology.py',False),
 '18':('compare_ants_3d_topology.py',False)}
data=json.loads((batch/'summary.json').read_text(encoding='utf-8-sig'));matrix={}
for entry in data['cases']:
    name=entry['case']; number=name[:2]; root=Path(entry['group_summary']).parent
    result={'case':name,'capture':str(root)}
    if number=='10':
        result['topology']={'status':'blocked','reason':'same-candidate identity marker required'}
        result['persistent']={'status':'blocked','reason':'same-candidate identity marker required'}
    else:
        script,needs_name=scripts[number]
        args=[str(root)]+([name] if needs_name else [])
        jobs=[('topology',script,args),('persistent','compare_persistent_inputs_integrated13.py' if number=='13' else 'compare_persistent_inputs_all.py',[str(root),name])]
        for label,script,args in jobs:
            process=subprocess.run([sys.executable,str(tools/script)]+args,capture_output=True,text=True)
            try: value=json.loads(process.stdout)
            except Exception as exc: value={'status':'blocked','reason':str(exc),'stderr':process.stderr}
            if process.returncode: value={'status':'blocked','reason':'comparator process failed','stderr':process.stderr}
            (out/(number+'-'+label+'.json')).write_text(json.dumps(value,indent=2,sort_keys=True),encoding='utf-8')
            result[label]={'status':value.get('status'),'reason':value.get('reason'),'mismatches':len(value.get('mismatches') or []),'unverified':len(value.get('unverified') or [])}
    matrix[number]=result
(out/'matrix.json').write_text(json.dumps(matrix,indent=2,sort_keys=True),encoding='utf-8')
print(json.dumps(matrix,sort_keys=True))
