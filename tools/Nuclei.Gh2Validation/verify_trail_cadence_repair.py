"""Verify installed repair, native evidence and unchanged authored definitions."""
import hashlib,json,os
from pathlib import Path
repo=Path(__file__).resolve().parents[2]
base=repo/'development/gh2-validation/scratch'
e=base/'trail-cadence-20261203'
def read(p):return json.loads(p.read_text(encoding='utf-8-sig'))
def digest(p):return hashlib.sha256(p.read_bytes()).hexdigest().upper()
deployment=read(e/'deployment.json')
assert deployment['status']=='applied'
assert digest(Path(deployment['target']))==deployment['after']
assert digest(Path(deployment['backup']))==deployment['before']
installed=Path(deployment['target']).parent
for name,value in deployment['other_files'].items():assert digest(installed/name)==value,name
for name,value in read(e/'definition-hashes.json').items():assert digest(repo/name)==value.upper(),name
runs={
 'installed_lifecycle':'interface-panlifecycle-c75ed62ad648478e9e2542861b4285d5',
 'installed_colours':'interface-trailcolors06nocapture-63543d4cbacb414f9a3f4f909c7d0762',
 'installed_cold_start':'interface-processerror01-c02870176290433c9a629434e0653549',
 'candidate_timing':'interface-panprobe06-da93e46e4efd411ea7bd500f75c4dfa6'}
native={}
for name,run in runs.items():
    native[name]=read(base/run/'result.json')
    assert native[name]['status']=='pass',(name,native[name].get('reason'))
    assert read(base/run/'candidate.json')[0]['Hash']==deployment['after'],name
assert native['installed_colours']['colours_match_saved_inputs']
assert len(set(native['installed_colours']['expected_group_argb']))==2
assert native['installed_lifecycle']['source_unchanged']
assert native['candidate_timing']['source_unchanged']
timing=read(base/runs['candidate_timing']/'timing-summary.json')['phases']
assert all(v['iterations_per_second']<=30.5 for v in timing.values())
assert all(v['frame_gap_ms_min']>=25 for v in timing.values())
summary={'status':'pass','adapter_sha256':deployment['after'],'target_updates_per_second':30,
         'runs':runs,'authored_definitions_unchanged':len(read(e/'definition-hashes.json')),
         'other_installed_files_unchanged':len(deployment['other_files']),
         'saved_population_colours_match':True,
         'timing':{p:timing[p] for p in ('baseline','pan','recovered')},
         'limits':['Controlled native projection panning, not held-mouse interaction.',
                   '30 is a target, not a guaranteed viewport or simulation rate.',
                   'This example measured about23-25 updates/sec; late updates do not catch up.',
                   'Candidate colour capture passed and was visually inspected; its capture host required timeout cleanup. Installed no-capture check exited normally.']}
(e/'verification-summary.json').write_text(json.dumps(summary,indent=2))
print('PASS: installed repair, native colours/lifecycle/cold start, 30-update ceiling, dependencies and66 authored definitions.')
