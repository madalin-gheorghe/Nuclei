"""Run independent archive wiring comparisons; 10 requires matching marker capture."""
import json, subprocess, sys
from pathlib import Path
root=Path(sys.argv[1]).resolve(); output=Path(sys.argv[2]).resolve(); output.mkdir(parents=True,exist_ok=True)
tools=Path(__file__).resolve().parent
checks=[('01','compare_slime_topology.py',None),
 ('02','compare_transport_topology.py','02_Minimizing Transport Networks Simple'),('03','compare_transport_topology.py','03_Minimizing Transport Networks Complex'),
 ('04','compare_growth_topology.py','04_Growth 1'),('05','compare_growth_topology.py','05_Growth 2'),('06','compare_multiple_populations_topology.py',None),
 ('07','compare_gradient_topology.py',None),('08','compare_city_topology.py','08_City Map'),('09','compare_city_topology.py','09_City Map + Multiple Populations'),
 ('10','compare_attractor1_topology.py',None),('11','compare_attractor2_topology.py',None),('12','compare_vector1_topology.py',None),
 ('13','compare_vector2_integrated_topology.py',None),('14','compare_3d_intro_topology.py',None),('15','compare_function_voxels_topology.py',None),
 ('16','compare_ants_intro_topology.py',None),('17','compare_ants_complex_topology.py',None),('18','compare_ants_3d_topology.py',None)]
summary={}
for number,script,case in checks:
    args=[sys.executable,str(tools/script),str(root)]
    if number=='10':
        if len(sys.argv)<4:
            summary[number]={'status':'blocked','reason':'matching candidate/source identity marker capture required'}; continue
        args.append(str(Path(sys.argv[3]).resolve()))
    elif case: args.append(case)
    proc=subprocess.run(args,capture_output=True,text=True)
    try: result=json.loads(proc.stdout)
    except Exception as exc: result={'status':'blocked','reason':'invalid comparator output: '+str(exc),'stderr':proc.stderr}
    if proc.returncode: result={'status':'blocked','reason':'comparator process failed','stderr':proc.stderr,'returncode':proc.returncode}
    (output/(number+'.json')).write_text(json.dumps(result,indent=2,sort_keys=True),encoding='utf-8')
    summary[number]={'status':result.get('status','blocked'),'reason':result.get('reason'),'actual_edges':result.get('actual_edges'),'expected_edges':result.get('expected_edges')}
(output/'matrix.json').write_text(json.dumps(summary,indent=2,sort_keys=True),encoding='utf-8')
print(json.dumps(summary,sort_keys=True))
