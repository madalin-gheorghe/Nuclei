"""Independently map the connected 07 Gradient Map graph, including its helper.

This verifies this archive's captured wiring, not asset persistence, scripts,
host-component numerical semantics, or a completed runtime solution.
"""
import json
import math
import sys
from collections import Counter
from pathlib import Path

# Explicit host type correspondences. Inputs/outputs normally retain order;
# exceptions below specify changed or unsupported legacy ports.
TYPE = {
    'GH_TextTag3DComponent':'DrawText3D', 'Param_Number':'NumberParameter',
    'GH_BooleanToggle':'ToggleObject', 'GH_ColourSwatch':'ColourSwatchObject',
    'GH_GradientControl':'GH1InteropComponent', 'GH_ImageSampler':'ImageSamplerObject',
    'GH_NumberSlider':'NumberSliderObject', 'GH_ValueList':'ValueListObject',
    'Component_Move':'Move', 'Component_ScaleNU':'ScaleNonUniform',
    'Component_ListItemVariable':'ItemFromIndex', 'Component_ListLength':'ListLength',
    'Component_PartitionList':'PartitionList', 'Component_TreeBranch':'TwigFromPath',
    'Component_TreeStatistics':'GH1InteropComponent', 'Component_ConstructDomain':'IntervalFromLimits',
    'Component_NumericBounds':'NumericBounds', 'Component_RemapNumbers':'RemapNumber',
    'Component_Expression':'ExpressionComponent', 'Component_Series':'RangeFromSteps',
    'Component_MergeVariable':'Merge', 'GH_Component_MeshFromPoints':'GH1InteropComponent',
    'EnivronmentSettings':'Gh2VoxelSettingsSlime', 'Iterations':'Gh2Iterations',
    'ParticleGroup_Constructor_Slime':'SlimeParticleGroup', 'Particle_Settings_Trail':'ParticleTrailSettings',
    'Preview_Particle':'Gh2ParticlePreviewComponent', 'Preview_Particle_Trails_GPU':'ParticleTrailPreview',
    'Preview_Voxel':'Gh2VoxelPreviewComponent', 'SolverGPU':'SolverGpu',
    'VoxelConstructor':'ConstructVoxels', 'Voxel_Extractor_Point':'Gh2ExtractVoxelPositions',
    'Voxel_Settings_Wrap':'Gh2VoxelSettingsWrap', 'Voxel_Values':'Gh2DefineVoxelValues',
    'CSharpComponent':'CSharpComponent', 'Component_CSNET_Script':'GH1InteropComponent',
    'Component_DeconstructMesh':'DissectMesh', 'Component_ConstructPoint':'PointFromXyz',
    'Component_ConstructVector':'VectorFromXyz', 'Component_DeconstructVector':'VectorToXyz',
    'Component_UnitVectorY':'VectorWorldY',
}
PORT_MAP = {
    'SolverGPU': ([4, 0, 1, 7], [1, 0, 3]),
    'GH_TextTag3DComponent': ([0, 1, 2, 5, None], []),
    'Component_ListItemVariable': ([0, 1, None], [0]),
    'Component_RemapNumbers': (None, [0, None]),
    'Component_DeconstructMesh': (None, [0, 1, 3, 2]),
    'Component_ConstructVector': (None, [0, None]),
}
# Converted object positions are explicit where host layout displacement or
# nearby objects would make proximity ambiguous. They never use wire data.
DISPLACED = {
    (2043,564):(4368,1148), (2625,308):(2697,318), (4113,1364):(8696,2748),
    (4381,1427):(4511,1458), (4724,1385):(4780,1384), (5141,1395):(5157,1394),
    (6417,1543):(6419,1542), (4462,2080):(4537,2079), (1323,355):(1376,354),
    (2086,360):(2056,361), (4123,1994):(4122,2042),
}


def compare(case):
    result = {'status':'blocked', 'scope':'07 Gradient Map ordered connected endpoints',
              'limits':'archive-position identity; interop owners inferred by signatures; saved assets, scripts and runtime unverified'}
    try:
        referenced = {part for edge in case['gh1_edges'] for part in edge}
        source_mapping, target_mapping, used, mapped = {}, {}, set(), []
        sampler_source = sampler_target = helper = None
        for obj in case['gh1_inventory']:
            old_ports = obj['ports']
            ids = {obj['id']}
            if old_ports:
                ids.update(p['id'] for ports in old_ports.values() for p in ports)
            if not (ids & referenced):
                continue
            old_type = obj['type'].split('.')[-1]
            point = obj['pivot']
            if point is None:
                raise ValueError('missing source pivot')
            key = tuple(round(v) for v in point)
            if old_type == 'GH_Panel':
                target_type = 'DataPanelObject' if key == (5054,1852) else 'TextInputObject' if key == (4123,1994) else 'ValueObject'
            else:
                target_type = TYPE.get(old_type)
            if target_type is None:
                raise ValueError('unmapped source type ' + obj['type'])
            anchor = DISPLACED.get(key)
            candidates = [o for o in case['gh2_inventory'] if o['type'].split('.')[-1] == target_type and o['pivot'] is not None]
            if anchor is not None:
                candidates = [o for o in candidates if math.dist(o['pivot'], anchor) < 2]
            else:
                candidates = [o for o in candidates if math.dist(o['pivot'], point) < 160]
                candidates.sort(key=lambda o: math.dist(o['pivot'], point))
                if len(candidates) > 1 and math.dist(candidates[1]['pivot'], point) - math.dist(candidates[0]['pivot'], point) < 10:
                    raise ValueError('ambiguous closest object ' + obj['type'] + ' at ' + str(point))
                candidates = candidates[:1]
            if len(candidates) != 1:
                raise ValueError('missing or ambiguous target for ' + obj['type'] + ' at ' + str(point))
            target = candidates[0]
            if target['id'] in used:
                raise ValueError('multiple sources matched target at ' + str(target['pivot']))
            used.add(target['id'])
            mapped.append({'source':obj['type'], 'source_pivot':point, 'target':target['type'], 'target_pivot':target['pivot']})
            if old_ports is None:
                source_mapping[obj['id']] = target_mapping[obj['id']] = target['id']
                if old_type == 'GH_ImageSampler':
                    sampler_source, sampler_target = obj['id'], target['id']
                continue
            if target['ports'] is None:
                raise ValueError('missing target ports for ' + obj['type'])
            if target_type == 'GH1InteropComponent':
                for a, b in (('Input','Inputs'), ('Output','Outputs')):
                    if [p['name'] for p in old_ports[a]] != [p['name'] for p in target['ports'][b]]:
                        raise ValueError('interop signature mismatch for ' + obj['type'])
            in_map, out_map = PORT_MAP.get(old_type, (None, None))
            for old_side, new_side, indices, destination in (
                ('Input','Inputs',in_map,target_mapping), ('Output','Outputs',out_map,source_mapping)):
                old_values, new_values = old_ports[old_side], target['ports'][new_side]
                indices = list(range(len(old_values))) if indices is None else indices
                present = [v for v in indices if v is not None]
                if len(indices) != len(old_values) or len(present) != len(set(present)) or any(i < 0 or i >= len(new_values) for i in present):
                    raise ValueError('incompatible port schema for ' + obj['type'])
                for port, index in zip(old_values, indices):
                    if index is None:
                        if port['id'] in referenced:
                            raise ValueError('connected unsupported port in ' + obj['type'])
                    else:
                        destination[port['id']] = new_values[index]['id']
        if sampler_source is None:
            raise ValueError('image sampler missing')
        helpers = [o for o in case['gh2_inventory'] if o['type'] == 'MigrationComponents.Core.ColourPropertyMigration']
        if len(helpers) != 1:
            raise ValueError('ambiguous colour-property helper')
        helper = helpers[0]
        if [p['name'] for p in helper['ports']['Inputs']] != ['Colour'] or [p['name'] for p in helper['ports']['Outputs']] != ['Property']:
            raise ValueError('unexpected helper schema')
        helper_input = helper['ports']['Inputs'][0]['id']
        source_mapping[sampler_source] = helper['ports']['Outputs'][0]['id']
        expected = Counter((source_mapping[a], target_mapping[b]) for a,b in case['gh1_edges'])
        expected[(sampler_target, helper_input)] += 1
        actual = Counter(tuple(edge) for edge in case['gh2_edges'])
        ordered_expected = {}
        for target, sources in case['gh1_ordered_inputs'].items():
            mapped_target = target_mapping[target]
            if mapped_target in ordered_expected:
                raise ValueError('duplicate mapped target')
            ordered_expected[mapped_target] = [source_mapping[source] for source in sources]
        ordered_expected[helper_input] = [sampler_target]
        actual_order = case['gh2_ordered_inputs']
        differences = {target:{'expected':ordered_expected.get(target),'actual':actual_order.get(target)}
                       for target in sorted(set(ordered_expected)|set(actual_order))
                       if ordered_expected.get(target) != actual_order.get(target)}
        missing, extra = expected-actual, actual-expected
        result.update({'expected_edges':sum(expected.values()), 'actual_edges':sum(actual.values()),
                       'missing_edges':[{'source':a,'target':b,'count':n} for (a,b),n in missing.items()],
                       'extra_edges':[{'source':a,'target':b,'count':n} for (a,b),n in extra.items()],
                       'ordered_differences':differences, 'mapped_objects':mapped,
                       'reopened_ordered_inputs_match':case.get('reopened_ordered_inputs_match')})
        result['status'] = 'pass' if not missing and not extra and not differences and case.get('reopened_ordered_inputs_match') is True else 'mismatch'
    except Exception as exc:
        result['reason'] = str(exc)
    return result


if __name__ == '__main__':
    try:
        data=json.loads((Path(sys.argv[1])/'archive-pilot.json').read_text(encoding='utf-8-sig'))
        print(json.dumps(compare(next(c for c in data['cases'] if c['name']=='07_Gradient Map')),sort_keys=True))
    except Exception as exc:
        print(json.dumps({'status':'blocked','reason':str(exc)}))
