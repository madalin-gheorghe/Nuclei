"""Refine FD3 residual saved input items; never infer host Point Charge values."""
import collections,hashlib,json,sys
from pathlib import Path
r=Path('development/gh2-validation/scratch/fd3-mode-aggregate-20261202')
prior=Path('development/gh2-validation/scratch/independent-fd3-remaining-20261202/saved-outstanding-report.json')
read=lambda p:json.loads(p.read_text(encoding='utf-8-sig'))
base=read(prior);aggregate=read(r/'summary.json')
out={'status':'blocked','candidate':base.get('candidate'),'scope':'residual saved-input checks; zero saved items are not dynamic tree equivalence','grouped':[],'records':[],'evidence':{'prior':str(prior.resolve()),'source_hashes':{},'multibranch':base.get('supplementary',{}).get('multi_branch_evidence')},'limitations':['Connected empty trees may evaluate differently; this does not prove connected dynamic tree behavior','Empty GH2 Max delegates to settings; actual per-archive effective values remain unmeasured','GH1 Point Charge saved inputs are not inferred']}
try:
 if base.get('status')!='partial' or aggregate.get('candidate')!=base['candidate'] or len(base['cases'])!=18:raise ValueError('prior/aggregate identity differs')
 for name in ('src/v4/Nuclei4.GH2/SlimeWorkflowComponents.cs','src/v4/Nuclei4.Gpu.Abstractions/SolverGpuSettings.cs','src/v4/Nuclei4/Solver_GPU.cs'):
  p=Path(name);out['evidence']['source_hashes'][str(p.resolve())]=hashlib.sha256(p.read_bytes()).hexdigest()
 for case_summary in base['cases']:
  name=case_summary['name'];c=read(r/('case-'+name+'.json'));a=read(r/(name+'-persistent-comparison.json'))
  for item in case_summary['remaining_items']:
   x=dict(item);obj=item['source_type']
   if obj=='Nuclei4.Voxels_OR':
    m=next(u for u in a['unverified'] if (u.get('mapping') or {}).get('source_id')==item['source_instance'] and u.get('source_index')==item['source_index'])['mapping']
    gh1=[o for o in c['gh1_persistent_snapshot']['objects'] if o['id']==m['source_id']]
    if len(gh1)!=1:raise ValueError('ambiguous GH1 object')
    left=gh1[0]['inputs'][item['source_index']];dest=[]
    for phase in ('gh2_converted_persistent_snapshot','gh2_reopened_persistent_snapshot'):
     objects=[o for o in c[phase]['objects'] if o['id']==m['target_id']]
     if len(objects)!=1:raise ValueError('ambiguous GH2 object')
     dest.append(objects[0]['inputs'][item['target_index']])
    def shape(port):
     tree=port['tree']
     if tree['state']!='captured' or not port['sources']:raise ValueError('missing tree or connection')
     return tree['branches']
    l=shape(left);a1=shape(dest[0]);a2=shape(dest[1])
    if l!=[] or a1!=[{'path':[0],'items':[]}] or a2!=a1:raise ValueError('union expected empty trees differ')
    x['resolution']='no_authored_persistent_items_on_connected_port';x['remaining_scope']='GH1 zero branches versus GH2 empty twig; live values and matching remain unverified'
   elif obj=='Nuclei4.SolverGPU':
    x['resolution']='max_empty_delegates_to_shared_settings_parser_by_source';x['remaining_scope']='effective token/order and resulting per-archive max not captured; synthetic ordered two-token fixture passed only'
   elif obj=='FieldComponents.CreatePointCharge':
    x['resolution']='unverified';x['remaining_scope']='GH1 host-owned saved input tree unavailable; no value inference'
   else:raise ValueError('unexpected item '+obj)
   out['records'].append(x)
 g=collections.defaultdict(list)
 for x in out['records']:g[(x['component_guid'],x['source_type'],x['port'],x['reason'],x['resolution'])].append(x)
 out['grouped']=[{'component_guid':k[0],'source_type':k[1],'port':k[2],'reason':k[3],'resolution':k[4],'count':len(v),'cases':[x['case'] for x in v]} for k,v in sorted(g.items())]
 if len(out['records'])!=45:raise ValueError('expected 45 residual items')
 out['status']='partial'
except Exception as e:out['reason']=str(e)
Path(sys.argv[1]).write_text(json.dumps(out,indent=2,sort_keys=True));print(out['status'],out.get('reason'),len(out['records']))
sys.exit(0 if out['status']=='partial' else 2)
