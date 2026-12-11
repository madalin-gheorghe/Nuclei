"""Audit with conservative capture-specific pivot adjustments, never using wires to map objects."""
import ast, importlib, json, math, re, sys
from pathlib import Path
import compare_persistent_inputs_all as persistent

casepath=Path(sys.argv[1]); mode=sys.argv[2]; case=json.loads(casepath.read_text(encoding='utf-8-sig'))
prefix=case['name'][:2]; tools={'02':'compare_transport_topology','03':'compare_transport_topology',
 '04':'compare_growth_topology','05':'compare_growth_topology','07':'compare_gradient_topology','10':'compare_attractor1_fd3_topology',
 '11':'compare_attractor2_topology','12':'compare_vector1_topology','13':'compare_vector2_topology',
 '14':'compare_3d_intro_topology','16':'compare_ants_intro_topology','17':'compare_ants_complex_topology','18':'compare_ants_3d_topology'}
result={'status':'blocked','scope':'capture-specific type/signature/position identity inference, ordered wiring and saved input audit',
        'adaptations':[],'limitations':['Object identities are inferred from type, signature and position, not independently marked.',
                                      'No wiring information is used to select object identities.']}
try:
    module=importlib.import_module(tools[prefix])
    marker_case=None; marker_root=None
    if prefix=='10':
        if len(sys.argv)<4: raise ValueError('same-candidate identity marker required')
        marker_root=Path(sys.argv[3]); normal=persistent._read(casepath.parent/'summary.json'); marked=persistent._read(marker_root/'summary.json')
        if normal.get('candidate')!=marked.get('candidate') or persistent._hash(normal,case['name'])!=persistent._hash(marked,case['name']): raise ValueError('marker candidate or source hash differs')
        marker_case=persistent._find_snapshot_case(marker_root,case['name'])
    if prefix=='13':
        module.TYPES['FieldComponents.CreatePointCharge']=('Nuclei4.GH2.Gh2LegacyPointCharge',None,None)
        module.SPECIAL_POSITIONS.pop('FieldComponents.CreatePointCharge',None)
    for attempt in range(80):
        report=module.compare(case,marker_case) if prefix=='10' else module.compare(case)
        if report['status']!='blocked': break
        reason=str(report.get('reason') or '')
        m=re.search(r'(?:ambiguous or missing converted |missing or ambiguous target for )(.+?) at (\[[^\]]+\])',reason)
        if not m: raise ValueError('unsupported identity blocker: '+reason)
        source_type=m.group(1); point=ast.literal_eval(m.group(2))
        sources=[o for o in case['gh1_inventory'] if o['type']==source_type and o['pivot'] is not None and math.dist(o['pivot'],point)<0.01]
        if len(sources)!=1: raise ValueError('source identity ambiguous')
        source=sources[0]
        if prefix=='07': target_short=module.TYPE.get(source_type.split('.')[-1]); target_type=None
        else:
            rule=module.TYPES.get(source_type)
            if rule is None: raise ValueError('type mapping absent: '+source_type)
            target_type=rule[0]; target_short=None
        special=getattr(module,'SPECIAL_POSITIONS',{})
        if case['name'] in special and isinstance(special[case['name']],dict): special=special[case['name']]
        matches=[target for old,target in special.get(source_type,[]) if math.dist(old,point)<2]
        anchor=matches[0] if len(matches)==1 else point
        if prefix=='07': anchor=module.DISPLACED.get(tuple(round(x) for x in point),point)
        def nearby(centre):
            found=[]
            for obj in case['gh2_inventory']:
                if obj['pivot'] is None: continue
                if target_type and obj['type']!=target_type: continue
                if target_short and obj['type'].split('.')[-1]!=target_short: continue
                if math.dist(obj['pivot'],centre)>48: continue
                if obj['type'].endswith('GH1InteropComponent') and source.get('ports'):
                    if obj.get('ports') is None or any([p['name'] for p in source['ports'][a]] != [p['name'] for p in obj['ports'][b]] for a,b in (('Input','Inputs'),('Output','Outputs'))): continue
                found.append((math.dist(obj['pivot'],centre),obj))
            return found
        candidates=nearby(anchor)
        # If a previously displaced anchor is now empty, independently try the
        # original GH1 position; never fall back after an ambiguous match.
        if not candidates and math.dist(anchor,point)>0.01:
            anchor=point; candidates=nearby(anchor)
        candidates.sort(key=lambda x:x[0])
        if not candidates or (len(candidates)>1 and candidates[1][0]-candidates[0][0]<15): raise ValueError('target position/signature ambiguous for '+source_type+' at '+str(point))
        target=candidates[0][1]; new=tuple(target['pivot']); old=tuple(point)
        if prefix=='07': module.DISPLACED[tuple(round(x) for x in point)]=new
        else:
            entries=list(special.get(source_type,[]));entries=[pair for pair in entries if math.dist(pair[0],point)>=2];entries.append((old,new));special[source_type]=entries
        result['adaptations'].append({'source_type':source_type,'source_pivot':point,'old_anchor':anchor,'target_type':target['type'],'target_pivot':target['pivot'],'target_id':target['id'],'candidate_count':len(candidates)})
    else: raise ValueError('adjustment limit reached')
    result['topology']=report
    if report['status']!='pass': raise ValueError('adjusted topology did not pass: '+str(report.get('status')))
    if mode=='persistent':
        if prefix=='13':
            import compare_persistent_inputs_fd3_adjusted13 as integrated
            result['persistent']=integrated.compare(casepath.parent,case['name'])
        else:
            if prefix=='10': persistent.TOOLS['10']='compare_attractor1_fd3_topology'
            result['persistent']=persistent.compare(casepath.parent,case['name'],marker_root)
        result['status']=result['persistent']['status']
    else: result['status']='pass'
except Exception as exc: result['reason']=str(exc)
print(json.dumps(result,sort_keys=True))
