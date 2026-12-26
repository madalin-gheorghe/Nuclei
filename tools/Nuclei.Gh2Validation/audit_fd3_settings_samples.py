"""Independently verify and aggregate FD3 settings-only host captures."""
import hashlib,json,sys
from pathlib import Path
base=Path('development/gh2-validation/scratch');candidate='FD3E82096DD23C9C4766CBB615F137B4BBDD0D9672F81D61F57742033AE90F3C'
runs=['82ec20ce193b4aa2a59776c8c400e2fc','a77a29c0346c4e3bb770ceb8f5a66a22','ad8adf8784374a769b17f90bbda32e31','f8b2eb614fb64cc2a208cb22f818a43d','fea20b09049147d9b8cb7a33ebca91be','351fe6649eb64b398bf42e5e4fdb3e7f']
read=lambda p:json.loads(p.read_text(encoding='utf-8-sig'))
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest().upper()
out={'status':'blocked','candidate':candidate,'cases':[],'limits':['Settings-producing subgraphs only, solver disabled; no full graph or runtime stop-at-limit test','Source and target settings strings must match exactly; no cross-host GPU trajectory claim','Original-to-converted wiring relies on separate topology checks']}
try:
 expected=read(base/'fd3-mode-aggregate-20261202/summary.json'); originals={Path(x['path']).stem:x['sha256'] for x in expected['originals']}
 if expected['candidate']!=candidate or len(originals)!=18:raise ValueError('baseline identity invalid')
 seen=set()
 for run in runs:
  root=(base/('isolated-archive-group-'+run)).resolve();s=read(root/'summary.json')
  if s['candidate']!=candidate or s['status']!='converted_unverified':raise ValueError('run candidate/status differs')
  gh1=root/'gh1/Libraries/Nuclei4.Gpu.Abstractions.dll';gh2=root/'gh2/Nuclei4.Gpu.Abstractions.dll'
  if sha(gh1)!=sha(gh2):raise ValueError('shared parser assembly differs')
  for entry in s['case_results']:
   name=entry['name'];path=Path(entry['path']).resolve()
   if name in seen or name not in originals or path.parent!=root or entry['status']!='converted_unverified':raise ValueError('case identity invalid')
   source=[x for x in s['originals'] if Path(x['path']).stem==name]
   if len(source)!=1 or source[0]['sha256']!=originals[name] or sha(Path(source[0]['path']))!=originals[name]:raise ValueError('source hash differs')
   c=read(path);v=c['settings_only']
   if c['name']!=name or v['status']!='pass_settings_sample' or v['gh2_max_override']!='empty_unconnected':raise ValueError('settings capture incomplete')
   if Path(v['parser_assembly']).resolve() not in (gh1.resolve(),gh2.resolve()):raise ValueError('parser not staged')
   def sources(side):
    arr=v[side+'_sources'];items=[]
    for src in arr:
     if not isinstance(src['values'],list) or any(type(x) is not str for x in src['values']):raise ValueError('invalid text source')
     items.extend(src['values'])
    if items!=v[side+'_values']:raise ValueError('source item order mismatch')
    return [x['id'] for x in arr],items
   ids1,left=sources('gh1');ids2,right=sources('gh2')
   old=[o for o in c['gh1_inventory'] if o['type']=='Nuclei4.SolverGPU'];new=[o for o in c['gh2_inventory'] if o['type']=='Nuclei4.GH2.SolverGpu']
   if len(old)!=1 or len(new)!=1:raise ValueError('solver ambiguous')
   p1=old[0]['ports']['Input'][3]['id'];p2=new[0]['ports']['Inputs'][7]['id']
   if ids1!=c['gh1_ordered_inputs'].get(p1) or ids2!=c['gh2_ordered_inputs'].get(p2):raise ValueError('source order differs from inventory')
   if left!=right:raise ValueError('host settings differ')
   tokens=[x for x in left if x.split() and x.split()[0]=='SolverSettings']
   limit=100000
   for token in tokens:
    parts=token.split()
    if len(parts)!=2:raise ValueError('unsupported solver token')
    limit=int(parts[1])
   limit=max(0,limit)
   if limit!=v['resolved_max']:raise ValueError('resolved max disagrees with token')
   out['cases'].append({'name':name,'source_sha256':originals[name],'run':str(root),'case_path':str(path),'settings':left,'solver_tokens':tokens,'resolved_max':limit,'parser_sha256':sha(gh1),'status':'pass_settings_sample'})
   seen.add(name)
 if seen!=set(originals):raise ValueError('18 cases not covered')
 out['cases'].sort(key=lambda x:x['name']);out['status']='pass_settings_samples'
except Exception as e:out['reason']=str(e)
Path(sys.argv[1]).write_text(json.dumps(out,indent=2,sort_keys=True));print(out['status'],out.get('reason'),len(out['cases']))
sys.exit(0 if out['status']=='pass_settings_samples' else 2)
