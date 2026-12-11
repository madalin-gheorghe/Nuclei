"""Validate paired inputs and summarize submission/solver timing only."""
import json, math, statistics, sys
from pathlib import Path
from PIL import Image, ImageChops
root = Path(sys.argv[1])
result = {'status': 'blocked', 'scenarios': {}, 'camera_absolute_tolerance': 1e-9, 'limitations': ['No completed presentation timing.', 'GPU timestamps include submission gaps and scheduling.', 'No GPU completion measurement for viewport drawing.']}
def coordinates(value):
    parts = value.split(',')
    if len(parts) != 3: raise ValueError('invalid camera vector')
    values = tuple(float(x) for x in parts)
    if not all(math.isfinite(x) for x in values): raise ValueError('nonfinite camera vector')
    return values
def close_vector(left, right):
    return all(abs(x-y) <= 1e-9 for x, y in zip(coordinates(left), coordinates(right)))
def matching_metadata(left, right):
    return bool(left) and left == right
def within_limit(ratio):
    return math.isfinite(ratio) and 0 < ratio <= 1.05
try:
    if not within_limit(1.05) or within_limit(1.051): raise ValueError('timing regression mutation check failed')
    result['timing_mutation_check'] = 'pass (1.051 rejected; 1.05 accepted)'
    failures = []
    if not close_vector('64,64,2.03125', '64,64,2.0312500000000036') or close_vector('64,64,2.03125', '64,64,2.03135'):
        raise ValueError('camera tolerance mutation check failed')
    result['camera_mutation_check'] = 'pass (0.0001 unit difference rejected)'
    summary = json.loads((root / 'summary.json').read_text(encoding='utf-8-sig'))
    if not matching_metadata({'VolumeSampleCount':128}, {'VolumeSampleCount':128}) or matching_metadata({'VolumeSampleCount':128}, {'VolumeSampleCount':256}): raise ValueError('metadata mutation check failed')
    result['metadata_mutation_check'] = 'pass (128 versus 256 rejected)'
    if summary['status'] != 'captured_unverified' or len(summary['cases']) != 6: raise ValueError('incomplete six-host batch')
    for scenario in ('density-3d',):
        entries = []
        for pair in range(1, 4):
            cases = [x for x in summary['cases'] if x['pair'] == pair and x['scenario'] == scenario]
            if len(cases) != 2 or {x['host'] for x in cases} != {'gh1', 'gh2'}: raise ValueError('missing or duplicate host')
            data = {x['host']: json.loads(Path(x['path']).read_text()) for x in cases}
            a, b = data['gh1'], data['gh2']
            for host, c in (('gh1', a), ('gh2', b)):
                if c['status'] != 'captured' or c.get('cleanup_error') or c.get('unsubscribe_error'): raise ValueError('capture or cleanup failed')
                if not c['preview_validated']['gpu_frame_valid']: raise ValueError('GPU preview frame missing')
                if scenario == 'trail-3d' and c['preview_validated'].get('trail_history_count', 0) < 2: raise ValueError('trail history insufficient')
                if c['preview_kind'] != scenario.split('-')[0] or any(c['output_demand'].values()): raise ValueError('preview kind or readback demand mismatch')
                if len(c['samples']) != c['batches']: raise ValueError('incomplete timing samples')
                scenario_root = Path(next(x['path'] for x in cases if x['host'] == host)).parent
                images = [Image.open(scenario_root / (host + '-preview-' + label + '.png')).convert('RGB') for label in ('off', 'on')]
                if any(im.size != (800, 800) for im in images) or ImageChops.difference(*images).getbbox() is None: raise ValueError('visible preview validation failed')
                for previous, current in zip(c['samples'], c['samples'][1:]):
                    if current['draw_callbacks'] - previous['draw_callbacks'] < c['steps_per_batch']: raise ValueError('insufficient draw callbacks')
            if [(x['first_iteration'], x['last_iteration']) for x in a['samples']] != [(x['first_iteration'], x['last_iteration']) for x in b['samples']]: raise ValueError('timed iteration ranges differ')
            for key in ('size', 'requested_particles', 'warmups', 'batches', 'steps_per_batch', 'output_demand', 'input_fingerprint'):
                if a[key] != b[key]: raise ValueError('matched input mismatch: ' + scenario + ' ' + key)
            if not matching_metadata(a['renderer_frame_metadata'], b['renderer_frame_metadata']): raise ValueError('density GPU frame settings differ')
            for key in ('size', 'mode'):
                if a['viewport'][key] != b['viewport'][key]: raise ValueError('viewport mismatch: ' + key)
            for key in ('camera', 'direction'):
                if not close_vector(a['viewport'][key], b['viewport'][key]): raise ValueError('viewport mismatch: ' + key)
            for name in ('Nuclei4', 'Nuclei4.Gpu.D3D11'):
                left = [x for x in a['assemblies'] if x['name'] == name]
                right = [x for x in b['assemblies'] if x['name'] == name]
                if len(left) != 1 or len(right) != 1 or left[0]['mvid'] != right[0]['mvid']: raise ValueError('assembly identity mismatch: ' + name)
                if Path(left[0]['location']).resolve() != (root / 'gh1' / 'Libraries' / ('Nuclei4.gha' if name == 'Nuclei4' else name + '.dll')).resolve(): raise ValueError('GH1 identity path mismatch')
                if Path(right[0]['location']).resolve() != (root / 'gh2' / (name + '.dll')).resolve(): raise ValueError('GH2 identity path mismatch')
            adapter = [x for x in b['assemblies'] if x['name'] == 'Nuclei4.GH2']
            if len(adapter) != 1 or Path(adapter[0]['location']).resolve() != (root / 'gh2' / 'Nuclei4.GH2.rhp').resolve(): raise ValueError('adapter identity path mismatch')
            timings = {}
            for key in ('cpu_ms_per_step', 'gpu_timeline_ms_per_step'):
                values = [[s[key] for s in c['samples']] for c in (a,b)]
                if any(not math.isfinite(x) or x <= 0 for group in values for x in group): raise ValueError('invalid timing')
                left, right = map(statistics.median, values)
                timings[key] = {'gh1_median': left, 'gh2_median': right, 'ratio': right / left}
            controls = {}
            for c in (a, b):
                if len(c['solver_only']['samples']) != c['batches'] or any(x['foreground_draws'] != 0 for x in c['solver_only']['samples']): raise ValueError('solver-only samples incomplete or drew frames')
                if 'warmup_fallback_count' not in c or c['warmup_fallback_count'] < 0 or 'fallback_count' not in c or c['fallback_count'] < 0: raise ValueError('warmup or measured fallback count missing')
                if c['fallback_count'] != 0: raise ValueError('explicit redraw fallback occurred; solution-driven timing is not comparable')
            for key in ('cpu_ms_per_step', 'gpu_timeline_ms_per_step'):
                values = [[s[key] for s in c['solver_only']['samples']] for c in (a,b)]
                if any(not math.isfinite(x) or x <= 0 for group in values for x in group): raise ValueError('invalid solver-only timing')
                left, right = map(statistics.median, values)
                controls[key] = {'gh1_median':left, 'gh2_median':right, 'ratio':right / left}
            for key, timing in timings.items():
                if not within_limit(timing['ratio']): failures.append({'pair':pair,'metric':key,'ratio':timing['ratio']})
            entries.append({'pair': pair, 'timings': timings, 'solver_only': controls, 'warmup_fallbacks':{'gh1':a['warmup_fallback_count'],'gh2':b['warmup_fallback_count']}, 'measured_fallbacks':{'gh1':a['fallback_count'],'gh2':b['fallback_count']}, 'matching_frame_metadata':a['renderer_frame_metadata']})
        result['scenarios'][scenario] = entries
    result['timing_threshold'] = 1.05
    result['timing_failures'] = failures
    result['submission_status'] = 'fail' if failures else 'pass'
    result['status'] = 'partial'
except Exception as error:
    result['reason'] = str(error)
(root / 'batched-comparison-solution-draw.json').write_text(json.dumps(result, indent=2, sort_keys=True))
print(json.dumps(result, sort_keys=True))
sys.exit(0 if result['status'] == 'partial' and result['submission_status'] == 'pass' else 2)
