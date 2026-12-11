"""Validate staged GH1 GitBook definitions, pages and capture provenance."""
import hashlib
import json
import re
import struct
import sys
from collections import defaultdict
from pathlib import Path

stage = Path(sys.argv[1]).resolve()
sys.path.insert(0, str(stage/'python-deps'))
from jsonschema import Draft202012Validator

repo = Path(__file__).resolve().parents[2]
docs = repo/'docs/user-guide'
mapping = json.loads((stage/'manifest.json').read_text(encoding='utf-8-sig'))
captures = {Path(c['source']).name:c for c in json.loads((stage/'capture-report.json').read_text(encoding='utf-8-sig'))}
schema = json.loads((docs/'reference/definition.schema.json').read_text(encoding='utf8'))
Draft202012Validator.check_schema(schema)
validator = Draft202012Validator(schema)

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

result = []
for m in mapping:
    slug, source_name = m['slug'], m['source']
    errors = []
    source = repo/'examples/v4'/source_name
    download = stage/'files'/f'{slug}.gh'
    data_path = stage/'data'/f'{slug}.json'
    page_path = stage/'pages'/m['page']
    image = stage/'canvas-by-source'/Path(source_name).with_suffix('.png')
    capture = captures.get(source_name)
    data = json.loads(data_path.read_text(encoding='utf8'))
    page = page_path.read_text(encoding='utf8')
    original = (docs/'examples'/m['page']).read_text(encoding='utf8')
    if sha(source) != sha(download) or sha(source) != data['source']['sha256']:
        errors.append('Download/source/JSON SHA-256 mismatch')
    if data['source']['file'] != f'../files/{slug}.gh':
        errors.append('JSON source path mismatch')
    for error in validator.iter_errors(data):
        errors.append('Schema: '+error.message)
    node_ids = {n['id'] for n in data['nodes']}
    endpoints = node_ids | {p['id'] for n in data['nodes'] for direction in ('inputs','outputs') for p in n[direction]}
    for edge in data['connections']:
        if edge['from']['nodeId'] not in node_ids or edge['to']['nodeId'] not in node_ids:
            errors.append('Wire owner missing')
        if edge['from']['parameterId'] not in endpoints or edge['to']['parameterId'] not in endpoints:
            errors.append('Wire endpoint missing')
    for summary in ('Components used','Saved controls','Grasshopper definition (JSON)'):
        if len(re.findall(r'<summary>\s*'+re.escape(summary)+r'\s*</summary>',page,re.I)) != 1:
            errors.append(f'Expected one {summary} section')
    blocks = re.findall(r'```json\s*([\s\S]*?)\s*```',page)
    if len(blocks) != 1 or json.loads(blocks[0]) != data:
        errors.append('Inline/download JSON differ')
    for link in re.findall(r'\]\((\.\./components/[^)]+\.md)\)',page):
        if not (docs/'examples'/link).resolve().exists():
            errors.append('Broken component link: '+link)
    if not capture or capture['status'] != 'pass' or Path(capture['source']).resolve() != source.resolve():
        errors.append('Capture source/status mismatch')
    elif Path(capture['overview']).resolve() != image.resolve():
        errors.append('Capture image path mismatch')
    if not image.exists():
        errors.append('Canvas image missing')
        width = None
    else:
        header = image.read_bytes()[:24]
        if header[:8] != b'\x89PNG\r\n\x1a\n':
            errors.append('Canvas image is not PNG')
            width = None
        else:
            width,height = struct.unpack('>II',header[16:24])
            if width > 1840 or width <= 0 or height <= 0:
                errors.append('Canvas dimensions invalid')
    old_results = re.findall(r'!\[[^]]*\]\(\.\./assets/examples/[^)]+/result\.[^)]+\)',original)
    if any(link not in page for link in old_results):
        errors.append('Simulation result reference changed')
    if not (stage/'finalize-report.json').exists():
        errors.append('Loaded-graph report missing')
    result.append({'source':source_name,'page':m['page'],'status':'pass' if not errors else 'fail',
                   'nodes':len(data['nodes']),'wires':len(data['connections']),
                   'canvasWidth':width,'errors':errors})

finalize = {r['source']:r for r in json.loads((stage/'finalize-report.json').read_text(encoding='utf8'))}
for row in result:
    if finalize[row['source']]['errors']:
        row['status']='fail'
        row['errors'].extend(finalize[row['source']]['errors'])

(stage/'verification.json').write_text(json.dumps(result,indent=2,ensure_ascii=False)+'\n',encoding='utf8')
print(json.dumps({'total':len(result),'passed':sum(r['status']=='pass' for r in result),
                  'exceptions':{r['source']:r['errors'] for r in result if r['errors']}},indent=2))
