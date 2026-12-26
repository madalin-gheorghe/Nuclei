"""Consolidate FD3 saved-input partials with independent menu/timer evidence."""
import collections,hashlib,json,sys
from pathlib import Path
root=Path('development/gh2-validation/scratch/fd3-mode-aggregate-20261202')
mode_path=Path('development/gh2-validation/scratch/archive-mode-audit-4a0c081e6fc84ab5bdbd7c8b2be0efa6/summary.json')
multi_path=Path('development/gh2-validation/scratch/isolated-archive-group-46284ad31dfe470f961c4df05490d9ec/case-01_Slime Intro.json')
read=lambda p:json.loads(p.read_text(encoding='utf-8-sig'))
summary=read(root/'summary.json'); modes=read(mode_path); multi=read(multi_path)
candidate='FD3E82096DD23C9C4766CBB615F137B4BBDD0D9672F81D61F57742033AE90F3C'
guids={'Nuclei4.SolverGPU':'e794ab27-6d27-4107-929f-b88e16209976','Nuclei4.Voxels_OR':'0e3c0d1c-1057-4f08-9368-a0078a3d9d35','Nuclei4.Voxel_Attractor_Point':'a0ac8ea3-c26e-4852-8e48-e507d0cc6132','Nuclei4.Voxel_Attractor_Curve':'59741edd-30fb-42a7-93cb-26f7dee3e03b','FieldComponents.CreatePointCharge':'cffdbaf3-8d33-4b38-9cad-c264af9fc3f4'}
out={'status':'blocked','candidate':candidate,'cases':[],'grouped':[],'supplementary':{},'limits':['Mappings may be inferred by position; this report cannot independently prove identity','Host/plugin saved inputs, assets, modifiers and dynamic behavior remain outside the Nuclei-only audit','Menu checks prove saved values, not whole workflow equivalence']}
try:
 if summary.get('candidate')!=candidate or modes.get('candidate')!=candidate or modes.get('status')!='pass_modes_only':raise ValueError('candidate or menu audit differs')
 if len(summary['originals'])!=18 or len(modes['originals'])!=18:raise ValueError('18 source hashes required')
 mode_index={(x['case'],x['source_id']):x for x in modes['modes'] if x['status']=='match'}
 timers=collections.defaultdict(list)
 for x in modes['timers']:timers[x['case']].append(x)
 grouped=collections.defaultdict(list)
 for item in summary['originals']:
  path=Path(item['path']);name=path.stem
  if hashlib.sha256(path.read_bytes()).hexdigest().upper()!=item['sha256'].upper():raise ValueError('original hash differs: '+name)
  report=read(root/(name+'-persistent-comparison.json'));case=read(root/('case-'+name+'.json'))
  if report.get('candidate')!=candidate or report.get('case')!=name or report.get('topology_status')!='pass' or report.get('mismatches'):raise ValueError('invalid per-case report: '+name)
  matches=timers[name]
  if len(matches)!=1 or matches[0]['locked'] is not True or matches[0]['targets_solver'] is not True:raise ValueError('timer expectation unavailable: '+name)
  unresolved=[]; resolved=[]
  for u in report['unverified']:
   obj=u.get('object') or u.get('source_object');port=u.get('target_name') or u.get('source_name') or '(uncaptured host inputs)';reason=u['reason'];guid=guids.get(obj)
   if not guid:raise ValueError('unmapped component: '+str(obj))
   source_id=(u.get('mapping') or {}).get('source_id'); resolution='unverified'
   if port in ('Merge Mode','Distance Mode'):
    match=mode_index.get((name,source_id))
    if match is None:raise ValueError('missing independent menu check: '+name+' '+str(source_id))
    resolution='independent_serialized_menu_match'
   elif obj=='Nuclei4.SolverGPU' and port in ('Run','Step','Pause','Maximum Iterations'):
    target_id=u['mapping']['target_id'];values=[]
    for phase in ('gh2_converted_persistent_snapshot','gh2_reopened_persistent_snapshot'):
     objects=[x for x in case[phase]['objects'] if x['id']==target_id]
     if len(objects)!=1:raise ValueError('solver snapshot missing')
     ports=[x for x in objects[0]['inputs'] if x['name']==port]
     if len(ports)!=1 or ports[0]['sources']:raise ValueError('control port missing or connected')
     tree=ports[0]['tree']; expected=[] if port=='Maximum Iterations' else [{'path':[0],'items':[{'kind':'boolean','value':port=='Step'}]}]
     if tree.get('state')!='captured' or tree.get('branches')!=expected:raise ValueError('unexpected saved control '+name+' '+port)
     values.append(tree)
    resolution='locked_target_timer_saved_control_match' if port!='Maximum Iterations' else 'unset_control_captured_not_resolved_limit'
   record={'case':name,'source_instance':source_id,'source_type':obj,'component_guid':guid,'port':port,'source_index':u.get('source_index'),'target_index':u.get('target_index'),'reason':reason,'resolution':resolution}
   grouped[(guid,obj,port,reason,resolution)].append(record)
   (unresolved if resolution in ('unverified','unset_control_captured_not_resolved_limit') else resolved).append(record)
  out['cases'].append({'name':name,'source_sha256':item['sha256'],'raw_unverified':len(report['unverified']),'independently_resolved':len(resolved),'remaining':len(unresolved),'remaining_items':unresolved})
 out['grouped']=[{'component_guid':k[0],'source_type':k[1],'port':k[2],'reason':k[3],'resolution':k[4],'count':len(v),'cases':[x['case'] for x in v]} for k,v in sorted(grouped.items())]
 if read(multi_path.parent/'summary.json').get('candidate')!=candidate:raise ValueError('multi-branch candidate differs')
 if multi.get('status')!='pass' or multi.get('gh1_group_sizes')!=[1,2] or multi.get('gh2_group_sizes')!=[1,2] or multi.get('gh1_tokens')!=multi.get('gh2_tokens') or multi.get('gh1_max')!=multi.get('gh2_max') or multi.get('gh1_step')!=1 or multi.get('gh2_step_observation',{}).get('iteration')!=1:raise ValueError('multi-branch evidence invalid')
 out['supplementary']={'menu_evidence':str(mode_path.resolve()),'menu_matches':len(mode_index),'locked_target_timers':sum(len(v) for v in timers.values()),'solver_saved_control_check':'all 18 locked-target cases converted/reopened Run=false Step=true Pause=false Max empty, unconnected','max_note':'empty Max is not an independent check of effective iteration limit','multi_branch_evidence':str(multi_path.resolve()),'multi_branch_scope':'one synthetic two-branch fixture; source paths {0}/{2}, group sizes [1,2], two ordered settings, max 4, both hosts one step; not all branch layouts'}
 out['status']='partial'
except Exception as e:out['reason']=str(e)
path=Path(sys.argv[1]);path.write_text(json.dumps(out,indent=2,sort_keys=True));print(out['status'],out.get('reason'),len(out['cases']))
sys.exit(0 if out['status']=='partial' else 2)
