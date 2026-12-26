"""Visualize the actual exceptions, without changing any graph or simulation code."""
import html,json,re
from pathlib import Path
from PIL import Image,ImageDraw,ImageFont
repo=Path(__file__).resolve().parents[2];docs=repo/'docs';root=repo/'development/gh2-validation/scratch/run-after-reset-20261202'
rows=json.loads((root/'exception-endpoints.json').read_text(encoding='utf-8-sig'))
assets=docs/'images/run-after-reset-20261202';assets.mkdir(exist_ok=True)
names=['01 Slime Intro · Geometric autosave','01 Slime Intro · DRAFT autosave','07 Gradient Map · review autosave','Original starter · autosave']
im=Image.new('RGB',(1400,850),'#f4f3ef');d=ImageDraw.Draw(im)
font=lambda n,b=False:ImageFont.truetype('C:/Windows/Fonts/'+('segoeuib.ttf' if b else 'segoeui.ttf'),n)
d.text((45,25),'Exceptions: what needs your attention',font=font(35,True),fill='#202925')
d.text((45,78),'Four autosaves are flagged. The current starter and 18 conversion/reopen cases passed.',font=font(22),fill='#66736c')
cards=[]
for index,row in enumerate(rows):
 x=45+(index%2)*680;y=140+(index//2)*340
 d.rounded_rectangle((x,y,x+630,y+305),radius=15,fill='#ffffff',outline='#e3d3b8',width=2)
 d.text((x+22,y+20),names[index],font=font(22,True),fill='#202925')
 flows=[];id_rows=[]
 for ci,control in enumerate(row['controls']):
  if control['sources']:
   source=control['sources'][0];label=source.get('label') or {}
   kind='Number slider' if 'Slider' in label.get('type','') else 'Toggle' if 'Toggle' in label.get('type','') else 'Source'
   text=kind+(' “'+label['name']+'”' if label.get('name') and label['name']!=kind else '')
  else:text='Saved value: true'
  yy=y+81+ci*55
  d.rounded_rectangle((x+22,yy,x+315,yy+40),radius=6,fill='#f4f3ef')
  d.text((x+34,yy+5),text,font=font(20),fill='#202925')
  d.text((x+331,yy+4),'→',font=font(22),fill='#a76e1d')
  d.rounded_rectangle((x+375,yy,x+607,yy+40),radius=6,fill='#fff0d9')
  d.text((x+388,yy+5),control['name']+' · removed',font=font(20,True),fill='#9a6416')
  flows.append('<div class="wire"><span class="source">'+html.escape(text)+'</span><span class="arrow">→</span><span class="removed">'+control['name']+' · removed</span></div>')
  id_rows.append('<p><b>'+control['name']+' input</b><code>'+control['portId']+'</code></p>')
  for source in control['sources']:id_rows.append('<p>Source ID<code>'+source['id']+'</code></p>')
 has_step=any(c['name']=='Step' for c in row['controls'])
 action='Review the Step-driven workflow; use the new Run control for continuous running.' if has_step else 'Use one Run toggle: on runs, off holds the current state.'
 d.text((x+22,y+220),'ACTION',font=font(13,True),fill='#9a6416')
 summary='Review Step workflow; switch continuous control to Run.' if has_step else 'Replace Pause / Run control with a single Run toggle.'
 d.text((x+22,y+248),summary,font=font(19),fill='#202925')
 path=str(Path(row['source']).relative_to(repo))
 cards.append('<article class="exception"><span class="pill review">Manual review</span><h3>'+html.escape(names[index])+'</h3>'+''.join(flows)+'<div class="action"><b>What to do</b><p>'+action+'</p></div><details><summary>Exact file and connection IDs</summary><code>'+html.escape(path)+'</code>'+''.join(id_rows)+'</details></article>')
im.save(assets/'exceptions-summary.png')
css=re.search(r'<style>(.*?)</style>',(docs/'Nuclei_Component_Guide.html').read_text(),re.S)[1]
extra='''.exceptions{display:grid;grid-template-columns:1fr 1fr;gap:20px}.exception{background:white;border:1px solid #e3d3b8;border-radius:14px;padding:24px}.exception h3{margin:14px 0 20px;font-size:20px}.pill{padding:5px 10px;border-radius:20px;font-size:12px;font-weight:700;display:inline-block}.review{background:#fff0d9;color:#9a6416}.safe{background:#e1eee7;color:#15796a}.wire{display:grid;grid-template-columns:1fr 30px 1fr;align-items:center;margin:10px 0;gap:8px}.source,.removed{padding:11px 12px;border-radius:7px;font-size:14px}.source{background:#f4f3ef}.removed{background:#fff0d9;color:#9a6416;text-decoration:none;font-weight:650}.arrow{text-align:center;color:#9a6416}.action{padding-top:15px;margin-top:20px;border-top:1px solid #eee4d4}.action>b{font-size:12px;text-transform:uppercase;letter-spacing:.08em;color:#9a6416}.action p{font-size:15px;margin:6px 0}.exception code{display:block;overflow-wrap:anywhere;font-size:12px;margin:8px 0;white-space:normal}table{width:100%;border-collapse:collapse;font-size:15px;background:white}td,th{padding:17px;text-align:left;border-bottom:1px solid var(--line);vertical-align:top}th{font-size:12px;text-transform:uppercase;letter-spacing:.06em}.small{font-size:14px;color:var(--muted)}@media(max-width:750px){.exceptions{grid-template-columns:1fr}td,th{padding:10px;font-size:13px}}'''
page='''<!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Nuclei · Exceptions review</title><style>'''+css+extra+'''</style><main><header><span class="eyebrow">Technical audit · Exceptions review</span><h1>What needs attention.<br>What is already handled.</h1><p class="lede">Four autosaves contain dependencies on removed controls. They are stopped for review instead of being silently reconnected.</p></header><nav><a href="#manual">Files needing review</a><a href="#automatic">Automatic upgrades</a><a href="#differences">Intentional differences</a><a href="#meaning">What “passed” means</a></nav><section id="manual"><span class="eyebrow">01 · Manual review</span><h2>Follow the connection, then the action.</h2><p>The blocks show the actual saved source and the removed solver input. File paths and GUIDs stay collapsed.</p><div class="exceptions">'''+''.join(cards)+'''</div><div class="notice"><strong>Make changes on a copy.</strong><p>Add a current Solver GPU and reconnect by port name: Reset, Run, Voxels, Particles, Solver Settings. Keep Run off while rebuilding. A Step trigger is not equivalent to a continuous Run toggle; its intended workflow needs a decision. For Pause-based workflows, replace the old Run/Pause pair with one Run toggle, or deliberately preserve their combined upstream logic.</p></div></section><section id="automatic"><span class="eyebrow">02 · No manual repair required</span><h2>These changes are handled during upgrade.</h2><table><thead><tr><th>Old definition</th><th>What happens</th><th>Your action</th></tr></thead><tbody><tr><td>Run was the last of five inputs</td><td>Run moves after Reset. Port IDs, values and wires follow their semantic inputs.</td><td><span class="pill safe">None</span></td></tr><tr><td>Eight-input solver</td><td>Shared ports retain identities. Removed-control dependencies are flagged as above.</td><td>Review only flagged dependencies.</td></tr><tr><td>Saved Max value or wire</td><td>Moves into Solver Iterations → Solver Settings.</td><td><span class="pill safe">None</span></td></tr><tr><td>Numeric Iteration output</td><td>No consumer wires were found in the initial scan of 824 saved solvers. The count is displayed in GPU Status.</td><td>No affected consumer was identified.</td></tr></tbody></table></section><section id="differences"><span class="eyebrow">03 · Intentional differences</span><h2>These are adaptations, not broken connections.</h2><table><thead><tr><th>Component / feature</th><th>Difference</th><th>Why / action</th></tr></thead><tbody><tr><td>Point, Curve and Mesh Attractors</td><td>Extra Distance Mode input</td><td>Represents GH1’s minimum / maximum / average menu choice. Keep it.</td></tr><tr><td>Voxel Union / Intersection</td><td>Extra Merge Mode input</td><td>Preserves GH1’s menu behavior and variable voxel inputs. Keep it.</td></tr><tr><td>Migrated GH1 timer graphs</td><td>Some graphs advance once per externally triggered solution while Run is off</td><td>Internal migration compatibility mode. It does not schedule an unbounded run; exact GH1 timer cadence is not reproduced.</td></tr><tr><td>Point Charge bridge</td><td>Merged field scalar / Strength values may differ</td><td><span class="pill review">Check results</span><br>Review downstream scalar or Strength values. The existing warning remains visible.</td></tr><tr><td>Shared model / tree ports</td><td>Generic, twig/tree and optional-input differences</td><td>Carry shared V4 objects and settings through the GH2 APIs; allow reset, disconnect cleanup and cached outputs.</td></tr><tr><td>Particle Positions alias</td><td>Early component ID retained</td><td>Existing definitions keep loading. It shares the position extractor artwork.</td></tr></tbody></table></section><section id="meaning"><span class="eyebrow">04 · Reading the evidence</span><h2>“Upgrade passed” does not mean “old controls still work”.</h2><div class="cols"><div class="box"><span class="pill safe">Structure passed</span><p>The graph opens, saves and keeps the correct shared wires.</p></div><div class="box"><span class="pill review">Review required</span><p>A removed-control dependency is reported, and the upgraded solver stays stopped.</p></div><div class="box"><span class="pill safe">Runtime passed</span><p>The current solver reset, held, resumed and stopped at iteration 3 in Rhino.</p></div></div><p class="small">The 18 conversion/reopen cases and 824 archive transformations passed their structural checks. The four flagged items above are autosaves. These checks do not claim new full-size simulation or performance parity.</p><p><a href="GH2_COMPONENT_INTERFACES_DETAILS.md">Full technical audit and evidence →</a> · <a href="Nuclei_Component_Guide.html">Solver and icon guide →</a></p></section><footer class="foot">This report only explains exceptions. It does not edit the flagged user graphs or autosaves.</footer></main></html>'''
(docs/'Nuclei_Exceptions_Review.html').write_text(page,encoding='utf-8')
summary='''<!-- visual-exceptions -->
# Exceptions — visual summary

[Open the visual exceptions review](Nuclei_Exceptions_Review.html)

![Which autosaves need attention](images/run-after-reset-20261202/exceptions-summary.png)

| File | Affected input | Action |
|---|---|---|
| 01 Slime Intro · Geometric autosave | Number slider “x” → Step; Toggle → Pause | Review the Step workflow; replace continuous Run/Pause control with one Run toggle. |
| 01 Slime Intro · DRAFT autosave | Saved Step = true | Review the intended advancement workflow before replacing the solver. |
| 07 Gradient Map · review autosave | Toggle → Pause | Replace the old Run/Pause pair with one Run toggle, or deliberately retain their upstream logic. |
| Original starter autosave | Number slider “x” → Step; Toggle → Pause | Review Step; rebuild using the current solver on a copy. |

**Automatic:** reorder old five/eight-input solvers by identity; move Max through Solver Iterations. **No numeric Iteration consumers were found** in the initial 824-solver scan.

**Intentional adaptations:** Distance Mode and Merge Mode preserve GH1 menu choices. Migrated external-trigger mode preserves one advancement per external solution. Point Charge’s existing scalar/Strength warning still needs downstream review.

An upgrade can pass structural checks while correctly reporting a removed-control dependency and keeping the solver stopped. Exact paths and IDs remain in the detailed audit below.

<!-- /visual-exceptions -->

'''
path=docs/'GH2_COMPONENT_INTERFACES_DETAILS.md';text=path.read_text(encoding='utf-8')
if '<!-- visual-exceptions -->' in text:text=text.split('<!-- /visual-exceptions -->',1)[1].lstrip()
path.write_text(summary+text,encoding='utf-8')
print('Created visual exceptions review with',len(rows),'flagged autosaves')
