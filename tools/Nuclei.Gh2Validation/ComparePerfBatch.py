"""Evaluate one solver-only run. Passing this is not the full viewport gate."""
import json
import math
import statistics
import sys
from pathlib import Path

root = Path(sys.argv[1])
result = {'status': 'blocked', 'scope': 'solver-only comparison, not full viewport/speed acceptance', 'pairs': []}
try:
    summary = json.loads((root / 'summary.json').read_text(encoding='utf-8-sig'))
    if summary['status'] != 'captured_unverified' or len(summary['cases']) != 6:
        raise ValueError('runner did not capture all three host pairs')
    statuses = []
    for pair in range(1, 4):
        paths = {c['host']: Path(c['path']) for c in summary['cases'] if c['pair'] == pair}
        if set(paths) != {'gh1', 'gh2'}: raise ValueError('missing or duplicate host in pair ' + str(pair))
        left, right = [json.loads(paths[x].read_text(encoding='utf-8')) for x in ('gh1', 'gh2')]
        if any(c['status'] != 'captured' or c.get('cleanup_error') for c in (left, right)):
            raise ValueError('failed capture or cleanup in pair ' + str(pair))
        for key in ('size', 'requested_particles', 'warmups', 'batches', 'steps_per_batch', 'output_demand'):
            if left[key] != right[key]: raise ValueError('host configuration mismatch: ' + key)
        a, b = left['input_fingerprint'], right['input_fingerprint']
        different = sorted(k for k in set(a) | set(b) if a.get(k) != b.get(k))
        if different:
            result['first_mismatch'] = {'pair': pair, 'input_fields': different}
            raise ValueError('reset input fingerprints differ in pair ' + str(pair))
        for assembly in ('Nuclei4', 'Nuclei4.Gpu.D3D11'):
            x = [v for v in left['assemblies'] if v['name'] == assembly]
            y = [v for v in right['assemblies'] if v['name'] == assembly]
            if len(x) != 1 or len(y) != 1 or x[0]['mvid'] != y[0]['mvid']:
                raise ValueError('shared assembly identity missing or mismatched: ' + assembly)
            gh1_file = 'Nuclei4.gha' if assembly == 'Nuclei4' else assembly + '.dll'
            if Path(x[0]['location']).resolve() != (root / 'gh1' / 'Libraries' / gh1_file).resolve():
                raise ValueError('GH1 loaded from an unstaged location: ' + assembly)
            if Path(y[0]['location']).resolve() != (root / 'gh2' / (assembly + '.dll')).resolve():
                raise ValueError('GH2 loaded from an unstaged location: ' + assembly)
        adapter = [v for v in right['assemblies'] if v['name'] == 'Nuclei4.GH2']
        if len(adapter) != 1 or Path(adapter[0]['location']).resolve() != (root / 'gh2' / 'Nuclei4.GH2.rhp').resolve():
            raise ValueError('GH2 adapter loaded from an unstaged location')
        if any(len(x['samples']) != x['batches'] for x in (left, right)):
            raise ValueError('incomplete samples')
        entry = {'pair': pair, 'input_fingerprints_match': True, 'actual_particles': a['ParticleCount'], 'timings': {}}
        for kind in ('cpu_ms_per_step', 'gpu_timeline_ms_per_step'):
            x, y = [[s[kind] for s in host['samples']] for host in (left, right)]
            if any(not math.isfinite(v) or v <= 0 for v in x + y): raise ValueError('invalid timing')
            def percentile95(values): return sorted(values)[math.ceil(.95 * len(values)) - 1]
            ratio = statistics.median(y) / statistics.median(x)
            entry['timings'][kind] = {'gh1_median': statistics.median(x), 'gh2_median': statistics.median(y),
                                      'gh1_p95': percentile95(x), 'gh2_p95': percentile95(y), 'ratio': ratio}
            statuses.append(ratio <= 1.05)
        result['pairs'].append(entry)
    result['solver_status'] = 'pass' if all(statuses) else 'mismatch'
    result['status'] = 'partial'
    result['first_unrun'] = 'preview-on and viewport frame timing; this solver-only result cannot pass the full gate'
    result['limitations'] = ['GPU timestamps include host submission gaps and external scheduling',
                             'CPU values measure host solution submission, not synchronized GPU frame time',
                             'p95 with few batches is descriptive and should be investigated if elevated']
except Exception as error:
    result['reason'] = str(error)
path = root / 'perf-comparison.json'
path.write_text(json.dumps(result, indent=2, sort_keys=True), encoding='utf-8')
print(json.dumps(result, sort_keys=True))
sys.exit(0 if result['status'] == 'partial' and result['solver_status'] == 'pass' else 2)
