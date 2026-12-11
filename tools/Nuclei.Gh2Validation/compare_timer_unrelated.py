"""Compare a locked direct timer's unrelated-solution and upstream-edit samples."""
import json
import sys
from pathlib import Path

root = Path(sys.argv[1])
result = {'status': 'blocked', 'scope': 'one task-owned archived locked-direct timer graph with added previews',
          'limitations': ['frame metadata is not evidence of nonblank viewport pixels',
                          'not a GPU numerical parity, unlocked/manual/indirect timer or cadence check',
                          'GH1 CPU trail fallback can update particle synchronization markers'], 'mismatches': []}
try:
    summary = json.loads((root / 'summary.json').read_text(encoding='utf-8-sig'))
    if summary['status'] != 'observed' or summary['case'] != 'locked-direct': raise ValueError('timer host probe incomplete')
    hosts = summary['result']['hosts']
    left = hosts['gh1']['unrelated_upstream']
    right = hosts['gh2_reopened']['unrelated_upstream']
    if any(sample.get('voxel_x_values') != [str(sample['new_x'])] for sample in (left, right)):
        raise ValueError('voxel X override is not exactly one value per host')
    if left['input_preview'].get('density_value_index') != 7:
        raise ValueError('GH1 density preview did not resolve Type 7')
    if left['history_trace'][0].get('input_group_counts') != [2] or right.get('input_group_counts') != [2]:
        raise ValueError('fixture did not resolve exactly one two-particle group in both hosts')
    if any(left['history_trace'][0].get(name) != right['trail_settings'].get(name) for name in ('TrailSize', 'TrailFreq')):
        raise ValueError('GH1/GH2 trail settings differ or are unavailable')
    for host, sample in (('gh1', left), ('gh2', right)):
        if sample['fault'] != 'None': raise ValueError(host + ' solver faulted')
        if sample['after_unrelated'] != sample['before_unrelated']:
            result['mismatches'].append({'host': host, 'reason': 'unrelated solution advanced solver',
                                         'before': sample['before_unrelated'], 'after': sample['after_unrelated']})
        if sample['new_x'] != sample['old_x'] + 1 or not sample['engine_recreated'] or sample['input_iteration'] != 1:
            result['mismatches'].append({'host': host, 'reason': 'upstream edit did not reset and step once',
                                         'old_x': sample['old_x'], 'new_x': sample['new_x'],
                                         'engine_recreated': sample['engine_recreated'], 'iteration': sample['input_iteration']})
        if sample['history_iteration'] != 10:
            result['mismatches'].append({'host': host, 'reason': 'trail history did not reach iteration 10'})
        for stage in ('input_preview', 'history_preview'):
            snapshot = sample[stage]
            if snapshot['sync_before_inspection'] != snapshot['sync_after_inspection']:
                result['mismatches'].append({'host': host, 'stage': stage, 'reason': 'preview inspection changed readback markers'})
            for kind in ('particle', 'density') + (('trail',) if stage == 'history_preview' else ()):
                frame = snapshot['frames'][kind]
                if not frame['present'] or not frame['valid'] or not frame.get('legacy_handle_nonzero'):
                    result['mismatches'].append({'host': host, 'stage': stage, 'reason': kind + ' GPU frame unavailable', 'actual': frame})
                if kind == 'trail' and frame.get('samples', 0) < 2:
                    result['mismatches'].append({'host': host, 'stage': stage, 'reason': 'trail history has fewer than two samples'})
    if left['before_unrelated'] != right['before_unrelated'] or left['old_x'] != right['old_x']:
        result['mismatches'].append({'reason': 'host starting state differs', 'gh1_iteration': left['before_unrelated'],
                                     'gh2_iteration': right['before_unrelated'], 'gh1_x': left['old_x'], 'gh2_x': right['old_x']})
    for stage in ('input_preview', 'history_preview'):
        if left[stage]['frames'] != right[stage]['frames']:
            result['mismatches'].append({'stage': stage, 'reason': 'preview metadata differs',
                                         'gh1': left[stage]['frames'], 'gh2': right[stage]['frames']})
    result['samples'] = {'gh1': left, 'gh2': right}
    result['status'] = 'mismatch' if result['mismatches'] else 'pass_sample'
except Exception as error:
    result['reason'] = str(error)
path = root / 'timer-unrelated-comparison.json'
path.write_text(json.dumps(result, indent=2, sort_keys=True), encoding='utf-8')
print(json.dumps(result, sort_keys=True))
sys.exit(0 if result['status'] == 'pass_sample' else 2)
