"""Compare implicit-reset preview evidence; does not certify viewport pixels."""
import json
import sys
from pathlib import Path

root = Path(sys.argv[1])
result = {'status': 'blocked', 'scope': 'two-particle planar implicit-reset preview frame metadata; no viewport image acceptance',
          'limitations': ['valid frames do not prove nonblank rendered pixels', 'no-readback checks use solver synchronization markers, not GPU copy tracing',
                          'descriptor validity is inferred from frame IsValid; backend/interop and effective native handle are not inspected',
                          'GH1 can synchronize particles when it falls back to CPU before GPU trail history exists',
                          'does not cover 3D, GPU numerical parity, older GHZ or real timer cadence'], 'mismatches': []}
try:
    summary = json.loads((root / 'summary.json').read_text(encoding='utf-8-sig'))
    if summary['status'] != 'captured_unverified': raise ValueError('host probe not captured')
    data = json.loads((root / 'implicit-preview.json').read_text(encoding='utf-8'))
    if data['status'] != 'observed' or set(data['hosts']) != {'gh1', 'migrated', 'native'}: raise ValueError('missing host data')
    for name, path in (('Nuclei4', root / 'gh1' / 'Libraries' / 'Nuclei4.gha'),
                       ('Nuclei4.Gpu.D3D11', root / 'gh1' / 'Libraries' / 'Nuclei4.Gpu.D3D11.dll'),
                       ('Nuclei4.GH2', root / 'gh2' / 'Nuclei4.GH2.rhp')):
        assembly = [a for a in data['assemblies'] if a['name'] == name]
        if len(assembly) != 1 or Path(assembly[0]['location']).resolve() != path.resolve():
            raise ValueError('loaded assembly identity unavailable or unstaged: ' + name)
    hosts = data['hosts']
    if not hosts['migrated']['legacy_flag'] or hosts['native']['legacy_flag']: raise ValueError('legacy/native flags not established')
    expected = {'gh1': {'initial_implicit': 1, 'initial_history': 10, 'explicit_reset': 0, 'after_reset_step': 1, 'input_implicit': 1, 'input_history': 10},
                'migrated': {'initial_implicit': 1, 'initial_history': 10, 'explicit_reset': 0, 'after_reset_step': 1, 'input_implicit': 1, 'input_history': 10},
                'native': {'initial_implicit': 0, 'initial_history': 10, 'explicit_reset': 0, 'after_reset_step': 1, 'input_implicit': 0, 'input_history': 10}}
    for host, stages in expected.items():
        samples = hosts[host]['samples']
        if set(samples) != set(stages): raise ValueError('missing stage for ' + host)
        for stage, iteration in stages.items():
            actual = samples[stage]
            if actual['fault'] != 'None': raise ValueError('GPU fault in ' + host + '/' + stage)
            if actual['iteration'] != iteration:
                result['mismatches'].append({'host': host, 'stage': stage, 'reason': 'unexpected iteration', 'expected': iteration, 'actual': actual['iteration']})
            if actual['readback_iterations_before'] != actual['readback_iterations_after']:
                result['mismatches'].append({'host': host, 'stage': stage, 'reason': 'preview inspection caused solver synchronization'})
            if host != 'gh1' and actual['readback_iterations_after'] != [0, 0]:
                result['mismatches'].append({'host': host, 'stage': stage, 'reason': 'preview-only solver synchronization marker advanced', 'actual': actual['readback_iterations_after']})
    fields = ('particle_frame', 'particle_count', 'density_frame', 'trail_frame', 'trail_particle_count', 'trail_sample_count')
    for stage in ('initial_implicit', 'initial_history', 'after_reset_step', 'input_implicit', 'input_history'):
        a = hosts['gh1']['samples'][stage]; b = hosts['migrated']['samples'][stage]
        for host, sample in (('gh1', a), ('migrated', b)):
            for kind in ('particle', 'density') + (('trail',) if stage.endswith('_history') else ()):
                frame = sample[kind + '_frame']
                if not (frame['present'] and frame['object_valid'] and frame['descriptor_valid_inferred'] is True
                        and frame['legacy_shared_handle_nonzero']):
                    result['mismatches'].append({'host': host, 'stage': stage, 'reason': kind + ' frame invalid or legacy shared handle absent', 'actual': frame})
            if not sample['particle_frame_valid'] or sample['particle_count'] != 2 or not sample['density_frame_valid']:
                result['mismatches'].append({'host': host, 'stage': stage, 'reason': 'particle/density GPU frame absent or wrong particle count'})
            if stage.endswith('_history') and (not sample['trail_frame_valid'] or sample['trail_particle_count'] != 2 or sample['trail_sample_count'] < 2):
                result['mismatches'].append({'host': host, 'stage': stage, 'reason': 'nonempty trail history unavailable', 'actual': sample['trail_sample_count']})
        differences = {name: [a[name], b[name]] for name in fields if a[name] != b[name]}
        if differences: result['mismatches'].append({'stage': stage, 'reason': 'GH1/GH2 preview metadata differ', 'differences': differences})
    result['status'] = 'mismatch' if result['mismatches'] else 'pass_sample'
    result['samples'] = hosts
except Exception as error:
    result['reason'] = str(error)
path = root / 'implicit-preview-comparison.json'
path.write_text(json.dumps(result, indent=2, sort_keys=True), encoding='utf-8')
print(json.dumps(result, sort_keys=True))
sys.exit(0 if result['status'] == 'pass_sample' else 2)
