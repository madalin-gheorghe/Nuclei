"""Verify definition 03 layout fields and the explicitly authorized Run addition."""
import copy
import hashlib
import json
import sys
import zipfile
from pathlib import Path

repo = Path(__file__).resolve().parents[2]
e = Path(sys.argv[2]) if len(sys.argv)>2 else repo / 'development/gh2-validation/scratch/layout-03-review-20261202'
plan = json.loads((e / 'layout-plan.json').read_text())
result = json.loads((Path(sys.argv[1]) / 'result.json').read_text())
assert result['status'] == 'pass'

def load(name):
    return json.loads((e / name).read_text(encoding='utf-8-sig'))

def items(node):
    return {i['name']: i['value'] for i in node['items']}

def child(node, name):
    return next(n for n in node['nodes'] if n['name'] == name)

def objects(root):
    return {items(child(b, 'obj'))['id']: b for b in child(root, 'Objects')['nodes']}

before = objects(load('archive-before.json'))
after = objects(load('archive-after.json'))
run_id = result['new_run']['id']
new_ids = {run_id} | {g['id'] for g in result['new_groups']}
assert set(before) - set(after) == set(plan['remove_groups'])
assert set(after) - set(before) == new_ids

def norm(node, oid):
    values = {i['name']: (i['type'], i['value']) for i in node['items']}
    if oid in plan['labels']:
        values.pop('kind', None)  # Saved descriptive header follows UserName.
    if node['name'] == 'CustomValues':
        skip = {'Attr.Bounds', 'Attr.Pivot', 'HostingWidth'}
        if oid in plan.get('sizes', {}):skip.add('Attr.Size')
        if oid in plan['value_lists']:
            skip.add('VerticalUnits')
        return {values['Key#' + str(i)][1]: (values['Typ#' + str(i)], values['Val#' + str(i)])
                for i in range(values.get('Count', ('', 0))[1])
                if values['Key#' + str(i)][1] not in skip}
    if node['name'] == 'obj':
        if 'visible_preview_ids' in plan:
            values.pop('Display', None)
        if oid in plan.get('auxiliary_ids', []):
            values.pop('Relevance', None)
        if oid in plan['labels']:
            values.pop('UserName', None)
        if oid in plan['colours']:
            values.pop('GroupColour', None)
        if oid in plan['value_lists']:
            values.pop('Mode', None)
        if oid in plan.get('group_additions', {}):
            values.pop('Content', None)
    return {'items': values, 'nodes': {c['name']: norm(c, oid) for c in node['nodes']}}

# Check the new wire separately, then remove it solely from comparison data.
normalized_after = copy.deepcopy(after)
solver_obj = child(normalized_after[plan['solver']], 'obj')
run_port = child(child(child(solver_obj, 'Parameters'), 'in'), 'i#1')
assert items(child(run_port, 'Inputs'))['Ids'] == [run_id]
for item in child(run_port, 'Inputs')['items']:
    if item['name'] == 'Ids':
        item['value'] = []
fail = [oid for oid in set(before) & set(after) if norm(before[oid], oid) != norm(normalized_after[oid], oid)]
if fail:
    (e / 'unexpected-diff.json').write_text(json.dumps({oid: {'before': norm(before[oid], oid), 'after': norm(normalized_after[oid], oid)} for oid in fail}, indent=2))
assert not fail, 'Unexpected changes: ' + str(fail)
for oid, name in plan['labels'].items():
    assert items(child(after[oid], 'obj')).get('UserName','') == name
for oid, colour in plan['colours'].items():
    assert items(child(after[oid], 'obj'))['GroupColour'] == colour
if 'visible_preview_ids' in plan:
    for oid,blob in after.items():
        assert items(child(blob,'obj')).get('Display',1)==(1 if oid in plan['visible_preview_ids'] else 0),(oid,'preview')
    for oid in plan.get('auxiliary_ids',[]):assert items(child(after[oid],'obj')).get('Relevance',0)==1
for oid in plan['value_lists']:
    assert items(child(after[oid], 'obj'))['Mode'] == 1
for oid, members in plan.get('group_additions', {}).items():
    assert items(child(after[oid], 'obj'))['Content'] == items(child(before[oid], 'obj'))['Content'] + members
run = child(after[run_id], 'obj')
assert items(run)['UserName'] == 'Run' and items(run)['ToggleState'] is False
assert items(child(run, 'Outputs'))['Ids'] == [items(run_port)['id']]
all_ids = set()
def collect(node):
    if 'id' in items(node):
        all_ids.add(items(node)['id'])
    for n in node['nodes']:
        collect(n)
collect(load('archive-before.json'))
for oid in plan['remove_groups']:
    # A wrapper may reference only other verified-empty groups removed in this
    # same operation. It must not reference any surviving object or port.
    assert not (set(items(child(before[oid], 'obj')).get('Content', [])) & (all_ids-set(plan['remove_groups'])))
for g in result['new_groups']:
    v = items(child(after[g['id']], 'obj'))
    assert set(v['Content']) == set(g['members']) and v['UserName'] == g['name'] and v['GroupColour'] == g['colour']
preserved = []
with zipfile.ZipFile(e / '02-before.ghz') as bz, zipfile.ZipFile(plan['destination']) as az:
    for name in bz.namelist():
        if name not in ('Document.root', 'canvas.png', 'version'):
            assert bz.read(name) == az.read(name), 'Changed asset: ' + name
            preserved.append(name)
for name, digest in load('protected-hashes.json').items():
    assert hashlib.sha256((repo / name).read_bytes()).hexdigest() == digest, 'Protected source changed: ' + name
summary = {'status': 'pass', 'before_primary_objects': len(before), 'after_primary_objects': len(after),
           'retained_identities_ordered_connections_values_ranges_states_assets_preserved': True,
           'intentional_exception': 'One false Run toggle and its Solver.Run wire',
           'removed_empty_groups': result['removed_groups'], 'new_groups': result['new_groups'],
           'group_membership_additions': plan.get('group_additions', {}),
           'preserved_assets': preserved, 'protected_sources_unchanged': True,
           'exact_horizontal_checks': result['exact_horizontal_checks'],
           'sha256': hashlib.sha256(Path(plan['destination']).read_bytes()).hexdigest().upper()}
(e / 'preservation-result.json').write_text(json.dumps(summary, indent=2))
print('PASS:', len(before), 'to', len(after), 'objects; retained logic/data/assets and protected sources preserved.')
