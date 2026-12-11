"""Compare only synthetic union output coverage, masks, and configured modes."""
import json
import sys
from pathlib import Path

root = Path(sys.argv[1])
result = {'status': 'blocked', 'scope': 'synthetic 16x16x1 voxel union; coverage, active masks and configured modes',
          'limitations': ['zero GH1 branches and empty GH2 twigs are reported, not equated as identical trees',
                          'identical input fields do not verify average/minimum/maximum arithmetic',
                          'not a saved-archive, variable-input, scalar-value, diagnostic-message or full workflow acceptance'],
          'cases': []}
try:
    summary = json.loads((root / 'summary.json').read_text(encoding='utf-8-sig'))
    if summary['status'] != 'captured_unverified': raise ValueError('host captures incomplete')
    gh1, gh2 = [json.loads((root / (host + '-union.json')).read_text(encoding='utf-8')) for host in ('gh1', 'gh2')]
    if any(h['status'] != 'captured' or len(h['cases']) != 9 for h in (gh1, gh2)): raise ValueError('incomplete host cases')
    for host, record, expected in (('gh1', gh1, root / 'gh1' / 'Libraries' / 'Nuclei4.gha'), ('gh2', gh2, root / 'gh2' / 'Nuclei4.dll')):
        assemblies = [a for a in record['assemblies'] if a['name'] == 'Nuclei4']
        if len(assemblies) != 1 or Path(assemblies[0]['location']).resolve() != expected.resolve():
            raise ValueError(host + ' loaded an unstaged shared assembly')
    if next(a['mvid'] for a in gh1['assemblies'] if a['name'] == 'Nuclei4') != next(a['mvid'] for a in gh2['assemblies'] if a['name'] == 'Nuclei4'):
        raise ValueError('shared assembly MVID differs')
    adapter = [a for a in gh2['assemblies'] if a['name'] == 'Nuclei4.GH2']
    if len(adapter) != 1 or Path(adapter[0]['location']).resolve() != (root / 'gh2' / 'Nuclei4.GH2.rhp').resolve():
        raise ValueError('GH2 adapter loaded from an unstaged location')
    left = {(x['input_case'], x['mode']): x for x in gh1['cases']}
    right = {(x['input_case'], x['mode']): x for x in gh2['cases']}
    expected_cases = {(shape, mode) for shape in ('connected', 'disconnected', 'empty_source') for mode in (0, 1, 2)}
    if set(left) != expected_cases or set(right) != expected_cases: raise ValueError('duplicate or missing cases')
    for shape, mode in sorted(expected_cases):
        a, b = left[shape, mode], right[shape, mode]
        if a['status'] != 'captured' or b['status'] != 'captured': raise ValueError('uncaptured case ' + shape)
        x, y = a['capture'], b['capture']
        expected_wires = [1, 0 if shape == 'disconnected' else 1]
        if x['input_connected'] != expected_wires or y['input_connected'] != expected_wires: raise ValueError('unexpected wiring in ' + shape)
        flags = {'min': mode == 1, 'max': mode == 2, 'average': mode == 0}
        if x['mode_flags'] != flags or y['mode_value'] != mode: raise ValueError('merge mode was not configured')
        if y['fault'] != 'None' or y['phase'] == 'Faulted': raise ValueError('GH2 union faulted')
        if x['output_count'] > 1 or y['output_count'] > 1: raise ValueError('unexpected multiple outputs')
        if shape == 'connected' and (x['output_count'] != 1 or y['output_count'] != 1): raise ValueError('connected baseline is empty')
        if any(v['kind'] != 'voxel_field' for v in x['output'] + y['output']): raise ValueError('unsupported union output type')
        entry = {'input_case': shape, 'mode': mode, 'gh1_output_count': x['output_count'], 'gh2_output_count': y['output_count'],
                 'gh1_input_trees': x['input_trees'], 'gh2_input_source_trees': y['input_trees'],
                 'gh1_errors': x['errors'], 'gh1_warnings': x['warnings']}
        entry['status'] = 'match_sample' if x['output_count'] == y['output_count'] and x['output'] == y['output'] else 'mismatch'
        result['cases'].append(entry)
    result['status'] = 'mismatch' if any(c['status'] == 'mismatch' for c in result['cases']) else 'pass_sample'
except Exception as error:
    result['reason'] = str(error)
path = root / 'union-comparison.json'
path.write_text(json.dumps(result, indent=2, sort_keys=True), encoding='utf-8')
print(json.dumps(result, sort_keys=True))
sys.exit(0 if result['status'] == 'pass_sample' else 2)
