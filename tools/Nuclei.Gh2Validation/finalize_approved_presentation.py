"""Publish the verified presentation-only review copies and their index."""
import json,shutil
from pathlib import Path
repo=Path(__file__).resolve().parents[2]
e=repo/'development/gh2-validation/scratch/approved-presentation-20261203'
run=repo/'development/gh2-validation/scratch/interface-approvedviewupdate-cf78d229e22041139019a9829f043b0f'
assert json.loads((run/'result.json').read_text())['status']=='pass'
cases=json.loads((e/'cases.json').read_text())
summary=json.loads((e/'preservation-result.json').read_text())
out=repo/'development/gh2-layouts/scratch/Approved_Definitions'
(out/'Previews').mkdir(exist_ok=True)
lines=['# Approved definitions','', 'Updated 3 December 2026. Open these copies for the latest approved presentation.','',
       '| Definition | File | Saved opening view | Preview on / off |','|---|---|---|---|']
for case,row in zip(cases,summary['cases']):
    n=case['name'][:2];filename=Path(case['destination']).name
    shutil.copy2(run/(n+'-opening.png'),out/'Previews'/(n+'-opening.png'))
    lines.append('| '+case['name'].replace('_',' ',1)+' | [Open](<'+filename+'>) | [Preview](Previews/'+n+'-opening.png) | '+str(row['preview_on'])+' / '+str(row['preview_off'])+' |')
lines+=['','Connected dedicated voxel, particle and trail previews are enabled. Trail Settings and every other primary canvas object have preview explicitly off. Individual input/output port flags are preserved and follow their owning component.',
        '', 'Each copy was saved at definition extents, reopened and inspected in the live editor. Component identities, ordered connections, values, control states, component positions and embedded assets match the pre-edit copy. Native group frames refreshed around their unchanged members; no groups or objects were removed.',
        '', 'Protected authored originals, starter and earlier review files remain unchanged; transient autosaves are excluded. Existing simulation evidence is reused; repaired06 also passed three bounded GPU steps with valid voxel/trail bounds and a visually inspected viewport. No solver or plugin changes. Definitions 07–18 remain outside this approval.',
        '', 'Rules: [layout rules](../../docs/GH2_EXAMPLE_LAYOUT_RULES.md). Verification: `development/gh2-validation/scratch/approved-presentation-20261203/preservation-result.json`; live opening check `interface-approvedviewverify-734bafc04a4a4b2b9911a6bbc5298fe2`.','']
(out/'INDEX.md').write_text('\n'.join(lines),encoding='utf-8')
index=repo/'development/gh2-layouts/scratch/LAYOUT_REVIEW_INDEX.md'
text=index.read_text(encoding='utf-8')
text=text.replace('# Definition layout review','# Definition layout review\n\nLatest approved copies: [01–06 with preview flags and saved opening extents](Approved_Definitions/INDEX.md). Earlier review files below remain preserved. All six were reopened and visually checked on 3 December 2026.')
text=text.replace('**Awaiting user evaluation; stopped here.**','**Approved by user. Presentation update is in Approved_Definitions; stopped before07.**')
index.write_text(text,encoding='utf-8')
active=repo/'docs/ACTIVE_WORK.md'
with active.open('a',encoding='utf-8') as f:
    f.write('\n### GH2-APPROVED-PRESENTATION — complete, 2026-12-03\n\nUser approved06 and requested preview-off cleanup plus saved definition extents across approved01–06. Separate updated copies and opening previews are in `development/gh2-layouts/scratch/Approved_Definitions/INDEX.md`. Primary canvas objects are explicitly Hidden except previously enabled, connected intended preview components (counts1/1/2/1/1/1); individual port flags are preserved. Native save/reopen and independent archive verification pass: identities, ordered wiring, values/states, nongroup positions and assets preserved. Native group frames refreshed around unchanged members; no removals. All228 protected source/starter/earlier-review paths remain hash-identical. Every actual opening viewport was inspected in visible Rhino; all six complete graphs fit. Update run `interface-approvedviewupdate-d3accd8730b54867ba912b3adac8e342`; visual run `interface-approvedviewverify-734bafc04a4a4b2b9911a6bbc5298fe2`; aggregate `approved-presentation-20261203/preservation-result.json`. Mandatory future rules recorded in `docs/GH2_EXAMPLE_LAYOUT_RULES.md` and the user-requested memory note. Reused simulation evidence; no plugin/runtime changes.07–18 untouched.\n')
print('Published six verified review copies and index.')
