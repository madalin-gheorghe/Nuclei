"""Finish staged GH1 pages from one GH_IO JSON graph per definition."""
import argparse
import hashlib
import json
import re
from collections import defaultdict
from decimal import Decimal
from pathlib import Path

parser = argparse.ArgumentParser()
parser.add_argument('stage', type=Path)
args = parser.parse_args()
stage = args.stage.resolve()
repo = Path(__file__).resolve().parents[2]
docs = repo / 'docs/user-guide'
mapping = json.loads((stage / 'manifest.json').read_text(encoding='utf-8-sig'))
capture = {Path(r['source']).name: r for r in json.loads((stage / 'capture-report.json').read_text(encoding='utf-8-sig'))}

references = {}
for path in sorted((docs / 'reference/components').glob('*.json')):
    ref = json.loads(path.read_text(encoding='utf8'))
    guid = ref.get('component', {}).get('componentGuid', '').lower()
    if not guid:
        continue
    entry = (ref['component']['name'], path.stem)
    if guid in references and references[guid] != entry:
        raise ValueError(f'Ambiguous component reference GUID: {guid}')
    references[guid] = entry

def field(state, name):
    return next((str(i.get('value', '')) for i in state.get('items', []) if i['name'] == name), '')

def saved_control(node):
    state = node['savedState']
    if node['name'] == 'Number Slider':
        slider = next((c for c in state['chunks'] if c['name'] == 'Slider'), None)
        return field(slider, 'Value') if slider else None
    if node['name'] == 'Boolean Toggle':
        value = field(state, 'ToggleValue')
        return value.title() if value else None
    if node['name'] == 'Value List':
        selected = [(field(c, 'Name'), field(c, 'Expression')) for c in state['chunks']
                    if c['name'] == 'ListItem' and field(c, 'Selected').lower() == 'true']
        return ', '.join(f'{name} ({expression})' for name, expression in selected) if selected else None
    return None

def archive_control_state(node):
    state = node['savedState']
    if node['name'] == 'Number Slider':
        slider = next((c for c in state['chunks'] if c['name'] == 'Slider'), None)
        return {'type':'slider','value':field(slider,'Value')} if slider else None
    if node['name'] == 'Boolean Toggle':
        value = field(state,'ToggleValue')
        return {'type':'toggle','value':value.lower() == 'true'} if value else None
    if node['name'] == 'Value List':
        selected = [{'name':field(c,'Name'),'expression':field(c,'Expression')}
                    for c in state['chunks'] if c['name'] == 'ListItem' and field(c,'Selected').lower() == 'true']
        return {'type':'valueList','selected':selected}
    return None

def replace_details(text, summary, content):
    pattern = rf'<details>\s*<summary>{re.escape(summary)}</summary>[\s\S]*?</details>'
    matches = list(re.finditer(pattern, text, flags=re.I))
    if len(matches) != 1:
        raise ValueError(f'Expected one {summary} section, found {len(matches)}')
    return text[:matches[0].start()] + f'<details>\n\n<summary>{summary}</summary>\n\n{content}\n\n</details>' + text[matches[0].end():]

def graph_diff(data, loaded):
    differences = []
    archive = {n['id'].lower(): n for n in data['nodes']}
    runtime = {n['id'].lower(): n for n in loaded['graph']}
    if set(archive) != set(runtime):
        differences.append({'kind': 'objects', 'missingOnLoad': sorted(set(archive)-set(runtime)),
                            'addedOnLoad': sorted(set(runtime)-set(archive))})
    for identifier in sorted(set(archive) & set(runtime)):
        a, b = archive[identifier], runtime[identifier]
        if b.get('guid') and a['componentGuid'].lower() != b['guid'].lower():
            differences.append({'kind':'componentGuid','id':identifier,'saved':a['componentGuid'],'loaded':b['guid']})
        for direction in ('inputs', 'outputs'):
            ap = [(p['id'].lower(),p['name']) for p in a[direction]]
            bp = [(p['id'].lower(),p['name']) for p in b[direction]]
            # Standalone GH1 parameters act as their own input/output at runtime;
            # the archive records their identity on the containing node instead.
            if not ap and len(bp) == 1 and bp[0][0] == identifier:
                continue
            if ap != bp:
                differences.append({'kind':direction,'id':identifier,'saved':ap,'loaded':bp})
    archive_sources = defaultdict(list)
    for edge in data['connections']:
        archive_sources[edge['to']['parameterId'].lower()].append((edge['sourceOrder'],edge['from']['parameterId'].lower()))
    loaded_sources = {p['id'].lower(): [s.lower() for s in p['sources']]
                      for n in loaded['graph'] for p in n['inputs']}
    for param, values in archive_sources.items():
        expected = [s for _,s in sorted(values)]
        actual = loaded_sources.get(param, [])
        if expected != actual:
            differences.append({'kind':'wires','parameterId':param,'saved':expected,'loaded':actual})
    loaded_controls = {k.lower():v for k,v in loaded.get('controls',{}).items()}
    for identifier, node in archive.items():
        expected = archive_control_state(node)
        if expected is None:
            continue
        actual = loaded_controls.get(identifier)
        same = actual is not None and actual.get('type') == expected['type']
        if same and expected['type'] == 'slider':
            same = Decimal(actual['value']) == Decimal(expected['value'])
        elif same and expected['type'] == 'toggle':
            same = actual['value'] == expected['value']
        elif same and expected['type'] == 'valueList':
            same = actual['selected'] == expected['selected']
        if not same:
            differences.append({'kind':'controlValue','id':identifier,'saved':expected,'loaded':actual})
    return differences

results = []
for row in mapping:
    slug, source = row['slug'], row['source']
    data = json.loads((stage/'data'/f'{slug}.json').read_text(encoding='utf8'))
    page_path = stage/'pages'/row['page']
    text = page_path.read_text(encoding='utf8')
    nodes = {n['id']:n for n in data['nodes']}
    loaded = capture.get(source)
    errors = []
    if not loaded or loaded['status'] != 'pass':
        errors.append('Native capture failed or missing')
        differences = []
    else:
        differences = graph_diff(data, loaded)
        if differences:
            errors.append(f'{len(differences)} loaded-graph differences')
    components = []
    missing_guids = []
    for node in data['nodes']:
        guid = (node.get('componentGuid') or '').lower()
        if guid in references:
            ref = references[guid]
            if ref not in components:
                components.append(ref)
        elif node.get('libraryId') and node['libraryId'].lower() == 'a4810f34-10b6-480c-a6d0-607aac4e8d2a':
            missing_guids.append({'name':node['name'],'guid':guid})
    if missing_guids:
        errors.append(f'{len(missing_guids)} Nuclei GUIDs lack component pages')
    component_lines = []
    for name, refslug in components:
        if not (docs/'components'/f'{refslug}.md').exists():
            errors.append(f'Missing component link: {refslug}')
        component_lines.append(f'* [{name}](../components/{refslug}.md)')
    text = replace_details(text, 'Components used', '\n'.join(component_lines) or 'No Nuclei components in this definition.')
    destinations = defaultdict(list)
    for edge in data['connections']:
        destinations[edge['from']['nodeId']].append(edge['to'])
    controls = []
    for node in data['nodes']:
        value = saved_control(node)
        if value is None:
            continue
        for dest in destinations.get(node['id'], []):
            owner = nodes[dest['nodeId']]
            if owner['name'] == 'Cluster':
                continue  # Internal cluster pins remain in JSON; keep the human table readable.
            port = next((p for p in owner['inputs'] if p['id'] == dest['parameterId']), None)
            if port is None:
                errors.append(f'Control destination port missing: {dest}')
                continue
            owner_name = references.get((owner.get('componentGuid') or '').lower(), (owner['name'],None))[0]
            controls.append((owner_name, owner['id'][:8], port['name'], value, node['id'][:8]))
    table = ('Controls are saved values in this definition. Repeated component names are distinguished by instance ID. Cluster internals remain in the downloadable JSON.\n\n'
             '| Component | Instance | Input | Saved control | Control ID |\n'
             '| --- | --- | --- | --- | --- |\n')
    table += '\n'.join('| ' + ' | '.join(str(v).replace('|','\\|') for v in control) + ' |' for control in controls)
    text = replace_details(text, 'Saved controls', table)
    page_path.write_text(text, encoding='utf8')
    results.append({'source':source,'page':row['page'],'slug':slug,'nodes':len(data['nodes']),
                    'connections':len(data['connections']),'components':len(components),'controls':len(controls),
                    'missingComponentGuids':missing_guids,'graphDifferences':differences,'errors':errors})

(stage/'finalize-report.json').write_text(json.dumps(results,indent=2,ensure_ascii=False)+'\n',encoding='utf8')
print(json.dumps({'total':len(results),'passed':sum(not r['errors'] for r in results),
                  'exceptions':{r['source']:r['errors'] for r in results if r['errors']}},indent=2))
