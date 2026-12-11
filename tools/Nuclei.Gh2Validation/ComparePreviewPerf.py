"""Evaluate one solver-only run. Passing this is not the full viewport gate."""
import json
from PIL import Image, ImageChops
import math
import statistics
import sys
from pathlib import Path

root = Path(sys.argv[1])
result = {'status': 'blocked', 'scope': 'particle-preview-on CPU redraw submission and solver GPU timeline; full viewport/speed gate unverified', 'pairs': []}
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
        for host, case in (('gh1', left), ('gh2', right)):
            if not case.get('preview_validated', {}).get('renderer_drew') or not case['preview_validated'].get('gpu_frame_valid'):
                raise ValueError('GPU particle preview draw not verified: ' + host)
            if case.get('unsubscribe_error'): raise ValueError('viewport event cleanup failed')
            images = [Image.open(paths[host].parent / (host + '-preview-' + kind + '.png')).convert('RGB') for kind in ('off','on')]
            if any(image.size != (800, 800) for image in images): raise ValueError('unexpected image dimensions')
            if ImageChops.difference(*images).getbbox() is None: raise ValueError('preview validation image is blank: ' + host)
            prior = None
            for sample in case['samples']:
                if prior is not None and sample['draw_callbacks'] - prior < case['steps_per_batch']:
                    raise ValueError('insufficient viewport draw callbacks: ' + host)
                prior = sample['draw_callbacks']
        for key in ('size', 'mode', 'camera', 'direction'):
            if left['viewport'][key] != right['viewport'][key]: raise ValueError('viewport mismatch: ' + key)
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
    result['submission_status'] = 'pass' if all(statuses) else 'mismatch'
    result['status'] = 'partial'
    result['first_unrun'] = 'actual presentation/completed GPU viewport frame timing, density/trail and 3D configurations'
    result['limitations'] = ['GPU timestamps include host submission gaps and external scheduling',
                             'CPU values measure host solve/redraw submission and callbacks, not synchronized presentation or GPU frame completion',
                             'p95 with few batches is descriptive and should be investigated if elevated']
except Exception as error:
    result['reason'] = str(error)
path = root / 'preview-perf-comparison.json'
path.write_text(json.dumps(result, indent=2, sort_keys=True), encoding='utf-8')
print(json.dumps(result, sort_keys=True))
sys.exit(0 if result['status'] == 'partial' and result['submission_status'] == 'pass' else 2)
