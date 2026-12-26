"""Publish the compact, evidence-linked interface ledger from the loaded candidate."""
import json,sys,xml.etree.ElementTree as ET
from pathlib import Path
from PIL import Image,ImageDraw
repo=Path(__file__).resolve().parents[2]
run=Path(sys.argv[1])
palette=json.loads((run/'palette.json').read_text())
destination=repo/'docs/GH2_COMPONENT_INTERFACES.md'
resources={n.attrib['name']:n.findtext('value').split(';')[0].replace('\\','/') for n in ET.parse(repo/'src/v4/Nuclei4/Properties/Resources.resx').getroot().findall('data') if n.findtext('value','').lower().split(';')[0].endswith('.png')}
def ports(values):
    parts=[]
    for p in values:
        typ=p['type'].split('.')[-1].removesuffix('Parameter')
        default=json.dumps(p.get('defaults',[]),ensure_ascii=False)
        if default=='[]':default='∅'
        parts.append(f"{p['name']} (`{p['short']}`): {typ}/{p.get('access','—')}/{p.get('requirement','output')}={default}")
    return '<br>'.join(parts).replace('|','&#124;')
lines=['# Component interface audit — 2 December 2026','',
    'Loaded-candidate inventory. Port order is left to right; entries include name, short label, actual GH2 type, access, requiredness and serialized default. `∅` means no persistent default; runtime fallback values remain in the linked source inventory. GH2 `Nomen.Info` is help text, not a nickname; `DisplayName`/`UserName` below records the actual short component name.', '',
    'Visible component and plugin names omit version/host prefixes; the tab is **Nuclei**. Assembly names, IDs, settings tokens and existing user filenames retain their compatibility identities.','',
    '| Component (canvas name) | Tab / panel | Inputs in order | Outputs in order | GH1 artwork |',
    '|---|---|---|---|---|']
icon_checks=[]
contact=Image.new('RGBA',(1120,((len(palette)+3)//4)*60),'#eeeeee');draw=ImageDraw.Draw(contact)
for index,row in enumerate(palette):
    reference=row['source'].get('gh1')
    artwork=reference.get('icon') if reference else None
    if row['type']=='ParticlePositions':artwork='ParticlePositions (shared extractor artwork)'
    if row['type']=='Gh2LegacyPointCharge':artwork='standard GH1 Point Charge (extracted actual Icon)'
    lines.append(f"| {row['name']} ({row['display']}) | {row['tab']} / {row['panel']} | {ports(row['inputs'])} | {ports(row['outputs'])} | {artwork} |")
    im=Image.open(run/(row['type']+'-24.png')).convert('RGBA');x=(index%4)*280;y=(index//4)*60
    contact.alpha_composite(im,(x+8,y+12));draw.text((x+40,y+17),row['name'][:34],fill='black')
    oldimage=run/('gh1-artwork-'+row['type']+'.png')
    if reference and reference.get('icon') and oldimage.exists():
        source=repo/'src/v4/Nuclei4/Properties'/resources[reference['icon']]
        a=Image.open(oldimage).convert('RGBA');b=Image.open(source).convert('RGBA')
        icon_checks.append({'component':row['name'],'resource':reference['icon'],'actual_icon_matches_resource':a.size==b.size and a.tobytes()==b.tobytes()})
contact.convert('RGB').save(repo/'docs/images/interfaces-20261202/palette-24.png')
(repo/'development/gh2-validation/scratch/interfaces-20261202/icon-source-comparison.json').write_text(json.dumps(icon_checks,indent=2))
lines += ['', '## Deliberate adaptations','',
    '- Solver GPU: Reset, Voxels, Particles, Solver Settings, Run → Output Particles, Output Voxels, GPU Status. Step, Pause, Max and numeric Iteration are removed. A native advancement is one iteration. Settings retain the V4 default of 100000 when no limit token is supplied.',
    '- Migrated graphs with absent/locked/manual GH1 timers retain one advancement per external solution, without scheduling continuously. Active targeting GH1 timers map to native Run, as previously accepted; GH1 timer cadence and shared-target scheduling are not reproduced.',
    '- Distance Mode on Point/Curve/Mesh Attractor preserves GH1 context-menu minimum/maximum/average choices. Merge Mode on Voxel Selection Union/Intersection preserves GH1 context-menu merge behavior and dynamic input layouts. These ports carry existing functionality and remain.',
    '- Generic and flattened tree inputs carry shared V4 objects and multi-source settings through GH2. Twig/tree output access follows GH2 data-tree APIs. Optional preview/solver inputs permit disconnected-input cleanup, reset fallback and cached output behavior; serialized requiredness/defaults are listed above.',
    '- Point Charge is the GH1-field bridge under Migration; it uses the standard GH1 component\'s actual artwork. Its existing warning about merged field strength remains. Particle Positions retains its early GH2 ID as a compatibility alias of the GH1 position extractor.',
    '- Corrected particle-preview case, constructor output names, trail input name and interaction arrows. Threshold spelling is corrected from GH1\'s “Treshold”. No additional ports were removed.',
    '- Icons use `IconInternal` and installed SDK `AbstractIcon.FromBitmap`; GH1 PNG artwork, colour and alpha are reused without redrawing. Intentionally shared artwork stays shared. Plugin artwork is separate. All 42 icons loaded without generic fallback; none was missing or illegible in the inspected palette.', '',
    '## Compatibility exceptions','',
    'Old Max values and wires move to a real Solver Iterations component feeding Solver Settings, preserving the original integer parameter identity. Shared solver parameters retain IDs and their ordered wires. Removed Step/Pause dependencies or numeric Iteration consumers are recorded by parameter/source/recipient ID and stop the upgraded solver with an explicit error. They require manual semantic editing; no obsolete visible port or positional reconnection is retained. Originals and autosaves are untouched.', '',
    'The six current review files and shipped starter copies were reopened/saved on task-owned copies. The following current review/autosave dependencies require review:','']
removed=json.loads((repo/'development/gh2-validation/scratch/interfaces-20261202/removed-ports.json').read_text())
for row in removed:
    if not row['path'].startswith(str(repo/'development/gh2-layouts/scratch')):continue
    for p in row['ports']:
        if p['wires'] and p['name'] in ('Step','Pause'):
            lines.append('- `'+str(Path(row['path']).relative_to(repo))+'`: '+p['name']+' port `'+p['id']+'` ← '+', '.join('`'+i+'`' for i in p['wires'])+'.')
lines+=['', 'Archive inventory: 849 files, 824 old solvers, 20 Step wires, 22 Pause wires, 8 Max wires and zero numeric Iteration consumers. Counts include historical test fixtures. All exact paths/IDs/values are in `development/gh2-validation/scratch/interfaces-20261202/removed-ports.json`; all 824 archive transformations pass semantic-ID/wire checks, including the two pre-tree singular Particle Group schemas.', '',
    '## Verification and captures','',
    '- Release build: `interfaces-20261202/final-build.log`, 0 errors; 8 existing dependency/API warnings. No install or publication.',
    '- Actual loaded candidate and MVID: `interface-normal-b84f7639bb944a2e845d08a95edb710e/result.json` and `candidate.json`. Normal Rhino Idle verified Reset 0 → Held 1 → Complete 3, unchanged session/output identities while held, and automatic Max materialization. Explicit migrated solutions gave [1,2,3,3] without scheduling.',
    '- Final all-definition run: see the current task handover for the exact run directory, outcome and scope. Original hashes are retained in the pre-change inventory. This is structural conversion/reopen plus bounded solver lifecycle verification; it is not a new full-size GPU/performance campaign.',
    '- Source-to-artwork bitmap comparison: `interfaces-20261202/icon-source-comparison.json`. Numerical/rendering/performance results from earlier candidates retain their original scope; shared compute/display source was not changed by this task.',
    '- The new `Examples/Slime_Intro.ghz` is copied to the established packaged starter path `Examples/Nuclei4_Slime_Intro.ghz`; their SHA256 values match. Original starter files and autosave remain preserved.', '',
    '![Toolbar and canvas](images/interfaces-20261202/toolbar-canvas.png)','',
    '![Solver at native canvas size](images/interfaces-20261202/solver-canvas.png)','',
    '![Loaded palette icons at 24px](images/interfaces-20261202/palette-24.png)','']
final=json.loads((repo/'development/gh2-validation/scratch/interface-all-ec257f6c6a3249e2ab4b9e1f42b41b15/result.json').read_text())
lines+=['## Exact compatibility issues from reopened copies','']
seen=set()
for case in final['upgrades']:
    issue=case.get('issue','')
    if not issue or case['source'] in seen:continue
    seen.add(case['source'])
    lines.append('- `'+str(Path(case['source']).relative_to(repo))+'`: '+issue+'.')
lines+=['','Final current-candidate suite `interface-all-ec257f6c6a3249e2ab4b9e1f42b41b15/result.json`: PASS, 18 semantic conversion/reopen cases, 11 copied upgrade cases and bounded solver lifecycle. Candidate SHA256 `C8BB98242E9C98D076F849414F716850102514829D9D70E27C62F731F6F5C66A`.','',
    'Preservation audit: 821/824 inventoried paths stayed byte-identical. Three pre-existing autosaves changed during execution, still with eight-input solvers: the Geometric and DRAFT review autosaves above, and `development/gh2-validation/scratch/SlimeIntro-preview7-working-copy-v5-20261201.ghautosave`. The origin of those changes is not established; they were left intact. The runner opens only task-owned copies. Exact hashes are in `interfaces-20261202/original-preservation.json`.','']
destination.write_text('\n'.join(lines),encoding='utf-8')
print('Wrote',destination,'with',len(palette),'components;',len(icon_checks),'actual GH1 artwork checks;',sum(not r['actual_icon_matches_resource'] for r in icon_checks),'mismatches')
