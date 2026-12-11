"""Score converted implicit-reset cancellation and retry; no viewport claim."""
import json
import sys
from pathlib import Path

root = Path(sys.argv[1])
result = {'status': 'blocked', 'scope': 'one synthetic converted solver cancellation while waiting for GPU gate, followed by retry',
          'limitations': ['valid frame metadata is not proof of viewport pixels',
                          'pre-cancel test does not prove arbitrary mid-dispatch cancellation',
                          'holding the gate does not prove the solver reached its wait before cancellation',
                          'native comparison is one idle independent document'], 'mismatches': []}
try:
    summary = json.loads((root / 'summary.json').read_text(encoding='utf-8-sig'))
    if summary['status'] != 'captured_unverified': raise ValueError('host probe incomplete')
    data = json.loads((root / 'implicit-cancel-preview.json').read_text(encoding='utf-8'))
    if data['status'] != 'observed' or 'migrated_cancel' not in data['hosts']: raise ValueError('cancellation sample missing')
    for name, path in (('Nuclei4', root / 'gh1' / 'Libraries' / 'Nuclei4.gha'),
                       ('Nuclei4.Gpu.D3D11', root / 'gh1' / 'Libraries' / 'Nuclei4.Gpu.D3D11.dll'),
                       ('Nuclei4.GH2', root / 'gh2' / 'Nuclei4.GH2.rhp')):
        assembly = [a for a in data['assemblies'] if a['name'] == name]
        if len(assembly) != 1 or Path(assembly[0]['location']).resolve() != path.resolve():
            raise ValueError('loaded assembly unavailable or unstaged: ' + name)
    if not data['hosts']['migrated']['legacy_flag'] or data['hosts']['native']['legacy_flag']:
        raise ValueError('converted and native flags not established')
    sample = data['hosts']['migrated_cancel']
    before, cancel, retry = sample['before'], sample['after_cancel'], sample['retry']
    if cancel['phase'].lower() not in ('cancelled', 'canceled'):
        result['mismatches'].append({'reason': 'queued solution did not cancel', 'actual': cancel['phase']})
    if cancel['iteration'] != before['iteration'] or cancel['source_x'] != before['source_x'] or not cancel['same_engine']:
        result['mismatches'].append({'reason': 'cancelled reset modified prior session', 'before': before, 'after': cancel})
    if cancel['gate_count'] != 1 or cancel['fault'] != 'None':
        result['mismatches'].append({'reason': 'cancel did not release GPU gate or latched a fault', 'actual': cancel})
    if retry['phase'] != 'Completed' or retry['fault'] != 'None' or retry['iteration'] != 1 or retry['source_x'] != before['source_x'] + 1 or not retry['engine_recreated']:
        result['mismatches'].append({'reason': 'retry did not reset to changed input and step once', 'actual': retry})
    if cancel['independent_iteration'] != before['independent_iteration'] or retry['independent_iteration'] != before['independent_iteration']:
        result['mismatches'].append({'reason': 'independent native solver advanced'})
    preview = retry['preview']
    if preview['readback_iterations_before'] != preview['readback_iterations_after'] or preview['readback_iterations_after'] != [0, 0]:
        result['mismatches'].append({'reason': 'preview caused or requested solver synchronization', 'actual': preview})
    if not preview['particle_frame_valid'] or preview['particle_count'] != 2 or not preview['density_frame_valid']:
        result['mismatches'].append({'reason': 'retry did not provide particle/density GPU frames', 'actual': preview})
    result['sample'] = sample
    result['status'] = 'mismatch' if result['mismatches'] else 'pass_sample'
except Exception as error:
    result['reason'] = str(error)
path = root / 'implicit-cancel-comparison.json'
path.write_text(json.dumps(result, indent=2, sort_keys=True), encoding='utf-8')
print(json.dumps(result, sort_keys=True))
sys.exit(0 if result['status'] == 'pass_sample' else 2)
