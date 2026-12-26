"""Build a source-level GH1/GH2 interface and actual Icon-return ledger."""
import json, re
from pathlib import Path
repo = Path(__file__).resolve().parents[2]
gh1 = repo / 'src/v4/Nuclei4'
gh2 = repo / 'src/v4/Nuclei4.GH2'
output = repo / 'development/gh2-validation/scratch/interfaces-20261202'
legacy = {}
for path in gh1.glob('*.cs'):
    text = path.read_text(encoding='utf-8-sig')
    for block in re.split(r'(?=public (?:sealed )?class )', text)[1:]:
        name = re.match(r'public (?:sealed )?class (\w+)', block)[1]
        guid = re.search(r'(?:new Guid|new System.Guid)\("([\da-f-]{36})"\)', block, re.I)
        nomen = re.search(r': base\((.*?)\)\s*\{', block, re.S)
        icons = re.findall(r'(?:return\s+|Icon\s*=>\s*)(?:Nuclei4\.)?Properties.Resources\.(\w+)\s*;', block)
        if not guid or not nomen: continue
        legacy[guid[1].lower()] = dict(type=name, file=str(path.relative_to(repo)), nomen=re.findall(r'"([^"\n]*)"', nomen[1]), icon=icons[-1] if icons else None,
            inputs=re.findall(r'pManager\.(Add\w+\(.*?);', block.split('RegisterOutputParams')[0], re.S),
            outputs=re.findall(r'pManager\.(Add\w+\(.*?);', block.split('RegisterOutputParams')[-1], re.S))
mapping = {k:k for k in legacy}
for path in gh2.glob('*Migrat*.cs'):
    for old,new in re.findall(r'"([\da-f-]{36})"\s*,\s*"([\da-f-]{36})"',path.read_text(),re.I): mapping[new.lower()] = old.lower()
mapping.update({'9f63ca61-2b39-45d0-a00e-70d4dd7f391a':'e794ab27-6d27-4107-929f-b88e16209976'})
mapping['72a80f2e-0bcf-4a87-ac17-c1decb2d20b6']='dc1f1c7b-2376-487d-a4ac-d14d9cad856d'
rows=[]
for path in gh2.glob('*.cs'):
    text=path.read_text(encoding='utf-8-sig')
    for block in re.split(r'(?=\[IoId\(")',text)[1:]:
        match=re.match(r'\[IoId\("([\da-f-]{36})"\)\]\s*(?:\[\w+\]\s*)*public (?:sealed )?class (\w+)',block,re.I)
        if not match: continue
        guid,name=match.groups()
        nomen=re.search(r'new Nomen\((.*?)\)',block,re.S)
        if not nomen: continue
        old=legacy.get(mapping.get(guid.lower(),''))
        rows.append(dict(type=name,id=guid,gh1_id=mapping.get(guid.lower()),file=str(path.relative_to(repo)),nomen=re.findall(r'"([^"\n]*)"',nomen[1]),gh1=old,
            inputs=re.findall(r'(?:a|adder)\.(Add\w+\(.*?);',block.split('AddOutputs')[0],re.S),
            outputs=re.findall(r'(?:a|adder)\.(Add\w+\(.*?);',block.split('AddOutputs')[-1].split('Process(')[0],re.S)))
(output/'component-source-inventory.json').write_text(json.dumps(rows,indent=2))
if '--apply-palette' in __import__('sys').argv:
    import xml.etree.ElementTree as ET
    resources={n.attrib['name']:n.findtext('value').split(';')[0].replace('\\','/').split('/')[-1].removesuffix('.png') for n in ET.parse(gh1/'Properties/Resources.resx').getroot().findall('data') if n.findtext('value','').lower().split(';')[0].endswith('.png')}
    cases=[]
    for row in rows:
        old=row['gh1']; name=row['type']; icon=old['icon'] if old else None
        if name=='ParticlePositions': icon='ParticlePositions'
        if icon:
            if icon not in resources: raise ValueError('Missing artwork: '+icon)
            cases.append('                case "'+name+'": return Load("'+resources[icon]+'");')
        if old and len(old['nomen'])>=5:
            desired_name=old['nomen'][0].removeprefix('Nuclei4 ')
            desired_nick=old['nomen'][1].removeprefix('Nuclei4 ')
            if name=='Gh2Iterations': desired_nick='Iterations'
            if name=='SolverGpu': desired_nick='GPU Solver'
            desired=[desired_name,desired_nick,'Nuclei',old['nomen'][-1].strip()]
            path=repo/row['file']; text=path.read_text(encoding='utf-8-sig')
            before='new Nomen('+', '.join(json.dumps(s) for s in row['nomen'])+')'
            after='new Nomen('+', '.join(json.dumps(s) for s in desired)+')'
            if before!=after:
                if before not in text: raise ValueError('Nomen changed: '+name)
                path.write_text(text.replace(before,after),encoding='utf-8')
    path=gh2/'Gh2ComponentIcons.cs'; text=path.read_text()
    start=text.index('            // Pilot:'); end=text.index('\n        }',start)
    text=text[:start]+'            switch (component.Name)\n            {\n'+'\n'.join(cases)+'\n                default: return null;\n            }'+text[end:]
    path.write_text(text)
print('Components',len(rows))
for row in rows:
    print(row['type'],row['nomen'], 'GH1:',row['gh1']['nomen'] if row['gh1'] else 'MISSING', 'ICON:',row['gh1']['icon'] if row['gh1'] else None)
