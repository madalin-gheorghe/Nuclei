"""Reuse independently verified archive topology to audit Nuclei saved inputs.

Usage: python compare_persistent_inputs_all.py RUN_DIR CASE_NAME [MARKER_RUN_DIR]
The run must contain untouched GH1, converted GH2 and reopened GH2 snapshots.
Case 10 additionally needs its same-candidate, same-original marker run.
Host/plugin objects, assets, runtime, added GH2 defaults and access semantics
remain outside this comparison. Unknown data and unmapped objects fail closed.
"""
import copy
import importlib
import json
import math
import subprocess
import sys
from pathlib import Path

import compare_persistent_inputs as core

TOOLS = {
    '02': 'compare_transport_topology', '03': 'compare_transport_topology',
    '04': 'compare_growth_topology', '05': 'compare_growth_topology',
    '06': 'compare_multiple_populations_topology', '07': 'compare_gradient_topology',
    '08': 'compare_city_topology', '09': 'compare_city_topology',
    '10': 'compare_attractor1_topology', '11': 'compare_attractor2_topology',
    '12': 'compare_vector1_topology', '13': 'compare_vector2_topology',
    '14': 'compare_3d_intro_topology', '15': 'compare_function_voxels_topology',
    '16': 'compare_ants_intro_topology', '17': 'compare_ants_complex_topology',
    '18': 'compare_ants_3d_topology',
}


def _read(path):
    return json.loads(Path(path).read_text(encoding='utf-8-sig'))


def _hash(summary, name):
    found = [x['sha256'] for x in summary['originals'] if Path(x['path']).name == name + '.gh']
    if len(found) != 1: raise ValueError('missing or ambiguous original hash')
    return found[0]


def _verify_tree(tree):
    # Unsupported trees are handed to the common comparator as partial.
    if not isinstance(tree, dict): raise ValueError('tree record missing')
    if tree.get('state') != 'captured': return
    branches = tree.get('branches')
    if not isinstance(branches, list): raise ValueError('invalid branches')
    seen = set()
    for branch in branches:
        path, items = branch.get('path'), branch.get('items')
        if not isinstance(path, list) or any(type(x) is not int for x in path) or not isinstance(items, list):
            raise ValueError('invalid tree path or items')
        if tuple(path) in seen: raise ValueError('duplicate tree path')
        seen.add(tuple(path))
        for item in items:
            if not isinstance(item, dict): raise ValueError('invalid item')
            kind = item.get('kind')
            if kind not in ('null', 'boolean', 'integer', 'number', 'text', 'colour_argb', 'colour_rgb_float', 'unsupported'):
                raise ValueError('unknown persistent item kind ' + str(kind))
            if kind == 'boolean' and type(item.get('value')) is not bool: raise ValueError('invalid boolean')
            if kind == 'integer':
                value = item.get('value')
                if type(value) is not str or str(int(value)) != value: raise ValueError('invalid integer')
            if kind == 'number':
                value = item.get('value')
                if type(value) is not str or not math.isfinite(float(value)): raise ValueError('invalid number')
            if kind == 'text' and type(item.get('value')) is not str: raise ValueError('invalid text')
            if kind == 'null' and set(item) != {'kind'}: raise ValueError('invalid null')
            if kind in ('colour_argb', 'colour_rgb_float'):
                core._normalise_value(item)


def _marker_positions(marker_case):
    markers = marker_case.get('identity_markers', [])
    identities = marker_case.get('gh2_value_object_identity', [])
    if len(markers) != 2 or len(identities) != 2 or {x.get('type_value') for x in markers} != {42, 43}:
        raise ValueError('missing independent 10 marker identities')
    result = {}
    for marker in markers:
        matches = [x for x in identities if len(x['inputs']) > 1 and x['inputs'][1]['values'] == [str(marker['type_value'])]]
        if len(matches) != 1: raise ValueError('ambiguous 10 marker')
        objs = [o for o in marker_case['gh2_inventory'] if o['id'] == matches[0]['id'] and o['type'] == 'Nuclei4.GH2.Gh2DefineVoxelValues']
        if len(objs) != 1 or objs[0].get('pivot') is None: raise ValueError('missing marked target pivot')
        result[marker['gh1_id']] = objs[0]['pivot']
    return result


def _find_snapshot_case(run, name):
    data = _read(run / 'archive-pilot.json')
    cases = [x for x in data['cases'] if x['name'] == name]
    if len(cases) != 1: raise ValueError('case missing or ambiguous')
    return cases[0]


def _topology(run, case, marker_case):
    prefix = case['name'][:2]
    if prefix == '01':
        text = subprocess.check_output([sys.executable, str(Path(__file__).with_name('compare_slime_topology.py')), str(run)], text=True)
        report = json.loads(text)
        module = importlib.import_module('compare_function_voxels_topology')
    else:
        if prefix not in TOOLS: raise ValueError('no independent topology checker for case')
        module = importlib.import_module(TOOLS[prefix])
        if prefix == '13':
            old = [x for x in case['gh1_inventory'] if x['type'] == 'FieldComponents.CreatePointCharge']
            new = [x for x in case['gh2_inventory'] if x['type'] == 'Nuclei4.GH2.Gh2LegacyPointCharge']
            if len(old) != 1 or len(new) != 1: raise ValueError('integrated Point Charge identity is ambiguous')
            for a, b in (('Input', 'Inputs'), ('Output', 'Outputs')):
                if [x['name'] for x in old[0]['ports'][a]] != [x['name'] for x in new[0]['ports'][b]]:
                    raise ValueError('integrated Point Charge port signature differs')
            module.TYPES['FieldComponents.CreatePointCharge'] = ('Nuclei4.GH2.Gh2LegacyPointCharge', None, None)
            module.SPECIAL_POSITIONS.pop('FieldComponents.CreatePointCharge', None)
            module.SPECIAL_POSITIONS.setdefault('Grasshopper.Kernel.Parameters.Param_Point', [((602.560,398.622),(572,397)),((1254.730,452.970),(1224,468))])
        report = module.compare(case, marker_case) if prefix == '10' else module.compare(case)
    if report.get('status') != 'pass': raise ValueError('independent ordered topology did not pass: ' + str(report.get('reason') or report.get('status')))
    if not isinstance(report.get('mapped_objects'), list): raise ValueError('topology object mapping unavailable')
    return module, report


def _type_rule(module, source_type):
    if hasattr(module, 'TYPES'):
        rule = module.TYPES.get(source_type)
        if rule is None: raise ValueError('Nuclei input mapping unavailable: ' + source_type)
        return rule[0], rule[1]
    # 07 topology checker specifies Nuclei mappings by source short type.
    if module.__name__ == 'compare_gradient_topology':
        short = source_type.split('.')[-1]
        target = module.TYPE.get(short)
        if target is None: raise ValueError('07 Nuclei mapping unavailable: ' + source_type)
        return 'Nuclei4.GH2.' + target, module.PORT_MAP.get(short, (None, None))[0]
    raise ValueError('checker has no explicit input mapping')


def _mapped_target(case, source, target_type, report, marker_positions):
    source_inventory = [o for o in case['gh1_inventory'] if o['id'] == source['id'] and o['type'] == source['type']]
    if len(source_inventory) != 1: raise ValueError('source snapshot identity not in topology capture')
    source_obj = source_inventory[0]
    rows = report['mapped_objects']
    if case['name'].startswith('01_'):
        rows = [r for r in rows if r.get('source') == source['type'] and r.get('target') == target_type]
        targets = [o for o in case['gh2_inventory'] if o['type'] == target_type and o['ports'] is not None]
        if len(rows) != 1 or len(targets) != 1: raise ValueError('ambiguous 01 Nuclei identity')
        return targets[0]['id']
    rows = [r for r in rows if (r.get('source_type') or r.get('source')) == source['type']
            and (r.get('target_type') or r.get('target')) == target_type
            and r.get('source_pivot') == source_obj.get('pivot')]
    if len(rows) > 1 and case['name'].startswith('10_'):
        expected = marker_positions.get(source['id'])
        rows = [r for r in rows if r.get('target_pivot') == expected]
    if len(rows) != 1: raise ValueError('ambiguous/unmapped source in independent topology: ' + source['id'])
    targets = [o for o in case['gh2_inventory'] if o['type'] == target_type and o.get('pivot') == rows[0].get('target_pivot') and o['ports'] is not None]
    if len(targets) != 1: raise ValueError('ambiguous/unmapped target in independent topology')
    return targets[0]['id']


def compare(run, name, marker_run=None):
    result = {'status':'blocked', 'scope':'Nuclei persistent inputs linked to independent archive topology',
              'limits':'host/plugin inputs, assets, added GH2 defaults, access/modifier equivalence and runtime remain separate'}
    try:
        run = Path(run); case = _find_snapshot_case(run, name); summary = _read(run / 'summary.json')
        if not summary.get('candidate'): raise ValueError('candidate identity missing')
        source_hash = _hash(summary, name)
        marker_case = None; positions = {}
        if name.startswith('10_'):
            if marker_run is None: raise ValueError('10 requires independent disposable marker run')
            marker_run = Path(marker_run); marker_summary = _read(marker_run / 'summary.json')
            if marker_summary.get('candidate') != summary.get('candidate') or _hash(marker_summary, name) != source_hash:
                raise ValueError('10 marker candidate or source hash differs')
            marker_case = _find_snapshot_case(marker_run, name); positions = _marker_positions(marker_case)
        module, topology = _topology(run, case, marker_case)
        snapshots = {'gh1':copy.deepcopy(case['gh1_persistent_snapshot']),
                     'gh2_converted':copy.deepcopy(case['gh2_converted_persistent_snapshot']),
                     'gh2_reopened':copy.deepcopy(case['gh2_reopened_persistent_snapshot']), 'topology_status':'pass'}
        excluded_integrated = None
        integrated_snapshots = []
        if name.startswith('13_'):
            matches = [o for o in case['gh2_inventory'] if o['type'] == 'Nuclei4.GH2.Gh2LegacyPointCharge']
            if len(matches) != 1: raise ValueError('integrated Point Charge inventory ambiguous')
            excluded_integrated = matches[0]['id']
            for key in ('gh2_converted', 'gh2_reopened'):
                snapshot = snapshots[key]
                matches = [o for o in snapshot['objects'] if o['id'] == excluded_integrated and o['type'] == 'Nuclei4.GH2.Gh2LegacyPointCharge']
                if len(matches) != 1: raise ValueError('integrated Point Charge snapshot missing or ambiguous: ' + key)
                for port in matches[0].get('inputs', []):
                    if 'error' not in port: _verify_tree(port.get('tree'))
                integrated_snapshots.append(copy.deepcopy(matches[0]))
                snapshot['objects'].remove(matches[0])
            if integrated_snapshots[0] != integrated_snapshots[1]: raise ValueError('integrated Point Charge snapshot changed on reopen')
        old = core._object_by_id(snapshots['gh1']); converted = core._object_by_id(snapshots['gh2_converted'])
        reopened = core._object_by_id(snapshots['gh2_reopened'])
        expected_gh1 = {o['id'] for o in case['gh1_inventory'] if o['type'].startswith('Nuclei4.') and o.get('ports') is not None}
        expected_gh2 = {o['id'] for o in case['gh2_inventory'] if o['type'].startswith('Nuclei4.GH2.') and o.get('ports') is not None}
        if excluded_integrated is not None: expected_gh2.remove(excluded_integrated)
        if set(old) != expected_gh1 or set(converted) != expected_gh2 or set(reopened) != expected_gh2:
            raise ValueError('persistent snapshots do not cover the same Nuclei objects as topology inventory')
        alias_rules, alias_details, used = {}, {}, set()
        for index, source in enumerate(old.values()):
            target_type, input_map = _type_rule(module, source['type'])
            target_id = _mapped_target(case, source, target_type, topology, positions)
            if target_id in used or target_id not in converted or converted[target_id]['type'] != target_type:
                raise ValueError('ambiguous/missing snapshot target identity')
            used.add(target_id)
            a, b = '__persistent_source_%d' % index, '__persistent_target_%d' % index
            alias_rules[a] = (b, input_map, None)
            alias_details[a] = {'source_type':source['type'], 'source_id':source['id'], 'target_type':target_type, 'target_id':target_id}
            source['type'] = a; converted[target_id]['type'] = b; reopened[target_id]['type'] = b
        if used != set(converted): raise ValueError('unmapped target Nuclei snapshots')
        for snapshot in snapshots.values():
            if not isinstance(snapshot, dict): continue
            for obj in snapshot.get('objects', []):
                for port in obj.get('inputs', []):
                    if 'error' not in port: _verify_tree(port.get('tree'))
        # Reuse the already-tested tree comparator with temporary unique aliases
        # so repeated Nuclei types are checked using the verified object mapping.
        previous = core.TYPES
        try:
            core.TYPES = alias_rules
            comparison = core.compare({'name':'01_Slime Intro'}, snapshots)
        finally:
            core.TYPES = previous
        for collection in ('ports', 'mismatches', 'unverified'):
            for entry in comparison.get(collection, []):
                for key in ('source_object', 'object'):
                    alias = entry.get(key)
                    if alias in alias_details:
                        entry[key] = alias_details[alias]['source_type']
                        entry['mapping'] = alias_details[alias]
        comparison.update({'scope':result['scope'], 'limits':result['limits'], 'case':name,
                           'candidate':summary['candidate'], 'source_sha256':source_hash,
                           'topology_status':topology['status'], 'mapped_nuclei':len(alias_rules)})
        if excluded_integrated is not None:
            comparison['integrated_point_charge_reopened_snapshot_match'] = True
            comparison.setdefault('unverified', []).append({'object':'FieldComponents.CreatePointCharge',
                'reason':'GH1 host-owned Point Charge saved inputs were not captured in this snapshot; integrated component excluded from this Nuclei-only audit.',
                'target_id':excluded_integrated})
            if comparison['status'] == 'pass': comparison['status'] = 'partial'
        return comparison
    except Exception as exc:
        result['reason'] = str(exc)
        return result


if __name__ == '__main__':
    try:
        print(json.dumps(compare(sys.argv[1], sys.argv[2], sys.argv[3] if len(sys.argv)>3 else None), sort_keys=True))
    except Exception as exc:
        print(json.dumps({'status':'blocked', 'reason':str(exc)}))
