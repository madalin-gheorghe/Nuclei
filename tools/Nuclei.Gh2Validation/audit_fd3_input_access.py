"""Inventory access metadata from hash-checked FD3 saved-input audits; no equivalence claim."""
import collections, hashlib, json, sys
from pathlib import Path
root=Path(sys.argv[1]); summary=json.loads((root/'summary.json').read_text(encoding='utf-8-sig'))
result={'status':'blocked','candidate':summary.get('candidate'),'scope':'mapped Nuclei input access metadata only', 'limitations':['GH1 list and GH2 Twig/Tree behavioral equivalence is not inferred','GH1 modifier state and host component saved inputs require separate capture','identity mapping follows the independent topology audit and may be positional'], 'cases':[], 'counts':{}, 'records':[]}
try:
 originals=summary['originals']
 if len(originals)!=18 or len({Path(o['path']).name for o in originals})!=18: raise ValueError('expected 18 unique originals')
 counts=collections.Counter()
 for o in originals:
  path=Path(o['path']); actual=hashlib.sha256(path.read_bytes()).hexdigest().upper()
  if actual!=o['sha256'].upper(): raise ValueError('source hash mismatch: '+str(path))
  case=path.stem; report=json.loads((root/(case+'-persistent-comparison.json')).read_text(encoding='utf-8-sig'))
  if report.get('case')!=case or report.get('candidate')!=result['candidate'] or report.get('topology_status')!='pass' or report.get('mismatches'): raise ValueError('invalid mapped report: '+case)
  for p in report['ports']:
   a,b=p.get('source_access'),p.get('target_access')
   if a not in ('item','list','tree') or b not in ('Item','Twig','Tree'): raise ValueError('unknown access enum')
   counts[(a,b)]+=1
   result['records'].append({'case':case,'source_id':p['mapping']['source_id'],'target_id':p['mapping']['target_id'],'source_object':p['source_object'],'source_index':p['source_index'],'source_name':p['source_name'],'connected':p['connected'],'gh1':a,'gh2':b})
  result['cases'].append({'name':case,'source_sha256':actual,'ports':len(report['ports']),'persistent_status':report['status']})
 result['counts']={a+' -> '+b:n for (a,b),n in sorted(counts.items())}
 result['status']='partial_access_inventory'
except Exception as e: result['reason']=str(e)
print(json.dumps(result,sort_keys=True,indent=2))
