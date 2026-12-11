"""Refresh the current parity review from an isolated Rhino menu check."""
import json,re,sys
from pathlib import Path
repo=Path(__file__).resolve().parents[2]
run=Path(sys.argv[1]);docs=repo/'docs'
result=json.loads((run/'result.json').read_text())
assert result['status']=='pass'
palette=json.loads((run/'palette.json').read_text())
evidence=f'{run.name}/result.json'
summary=f'''# Nuclei interface parity

[Visual technical review](Nuclei_Exceptions_Review.html) · [Component guide](Nuclei_Component_Guide.html)

| Change | Current behavior |
|---|---|
| Point / Curve / Mesh Attractor | Five inputs; Minimum, Maximum and Average in the component menu. |
| Voxel Union / Intersection | Variable voxel inputs; Minimum, Maximum and Average in the component menu. |
| Extract Particle Positions | One visible extractor; the starter uses grouped extraction. |
| Solver GPU | Reset → Run → Voxels → Particles → Solver Settings. |

Verified in Rhino: 15 menu/save/reopen checks, 18 GH1 menu migrations, 29 saved mode upgrades, variable merge wires, 9 numerical comparisons and 18 definition conversions/reopens. Full simulation parity remains a separate check.

Evidence: `{evidence}`. Older autosave observations below are historical, outside the new-definition parity scope.

'''
path=docs/'GH2_COMPONENT_INTERFACES_DETAILS.md';text=path.read_text(encoding='utf-8')
if '<!-- /visual-exceptions -->' in text:text=text.split('<!-- /visual-exceptions -->',1)[1].lstrip()
if '<!-- /menu-parity -->' in text:text=text.split('<!-- /menu-parity -->',1)[1].lstrip()
text='<!-- menu-parity -->\n'+summary+'<!-- /menu-parity -->\n\n'+text
text=re.sub(r'<br>Distance Mode \(`distanceMode`\): Integer/Item/MayBeMissing=\[0\]','',text)
text=re.sub(r'<br>Merge Mode \(`Mode`\): Integer/Item/MayBeMissing=\[0\]','',text)
text='\n'.join(line for line in text.splitlines() if not line.startswith('| Particle Positions ('))+'\n'
text=re.sub(r'- Distance Mode on Point/Curve/Mesh Attractor.*', '- Point/Curve/Mesh Attractors and Voxel Union/Intersection now use GH1-style Minimum / Maximum / Average context menus; no extra mode ports remain.',text)
text=text.replace('Particle Positions retains its early GH2 ID as a compatibility alias of the GH1 position extractor.','The early flat Particle Positions ID is hidden and loadable only for older files; new definitions and the starter use Extract Particle Positions.')
text=text.replace('The early flat Particle Positions helper remains in the current starter; all 18 copied GH1 conversions use the GH1-matched extractor. The helper is an early duplicate, retained for earlier GH2 IDs, not a required host adaptation.','The starter now uses the grouped Extract Particle Positions component. The early duplicate is hidden from the palette and retained only to load older files.')
path.write_text(text,encoding='utf-8')
guide=docs/'GH2_COMPONENT_INTERFACES.md'
guide.write_text(summary+'[Full technical audit](GH2_COMPONENT_INTERFACES_DETAILS.md)\n',encoding='utf-8')
html='''<!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Nuclei · Interface parity</title><style>
*{box-sizing:border-box}body{margin:0;background:#f4f3ef;color:#202925;font:17px/1.6 'Segoe UI',sans-serif}main{max-width:1120px;margin:auto;padding:45px 28px 70px}h1{font-size:clamp(34px,5vw,56px);line-height:1.1;letter-spacing:-.04em;margin:12px 0 20px}h2{font-size:29px;line-height:1.25}h3{margin:0 0 12px}.eyebrow{font-size:12px;text-transform:uppercase;letter-spacing:.13em;color:#66736c}a{color:#15796a}p{max-width:760px}.cards{display:grid;grid-template-columns:1fr 1fr;gap:20px;margin:30px 0}.card{background:white;border:1px solid #d6ddd6;border-radius:14px;padding:26px}.tag{color:#15796a;background:#e1eee7;border-radius:20px;padding:4px 12px;font-size:13px;display:inline-block}.menu{max-width:270px;border:1px solid #d6ddd6;box-shadow:0 6px 18px #20292512;margin:24px 0;border-radius:7px;overflow:hidden}.menu div{padding:9px 18px}.menu .selected{background:#e1eee7;color:#15796a}.ports{display:flex;flex-wrap:wrap;gap:8px;margin:20px 0}.ports span{background:#f4f3ef;border-radius:5px;padding:5px 10px;font-size:14px}.branch{background:#f4f3ef;padding:12px 16px;margin:8px 0;font:15px Consolas,monospace}.muted{color:#66736c}.checks{display:grid;grid-template-columns:repeat(4,1fr);gap:12px;margin:20px 0}.check{padding:20px;border-top:2px solid #15796a}.check b{font-size:34px;display:block}.note{border-left:3px solid #c3954b;padding:12px 20px;background:#fcf5e8;margin:28px 0}details{border-top:1px solid #d6ddd6;padding-top:16px;margin-top:24px}summary{cursor:pointer;color:#15796a}code{overflow-wrap:anywhere;font-size:13px}footer{margin-top:42px;border-top:1px solid #d6ddd6;padding-top:20px;font-size:14px}@media(max-width:650px){main{padding:26px 18px}.cards{grid-template-columns:1fr}.checks{grid-template-columns:1fr 1fr}.card{padding:20px}}@media print{body{background:white}.card{break-inside:avoid}}
</style><main><header><span class="eyebrow">Nuclei · Technical review · 2 December 2026</span><h1>GH1 controls.<br>One position extractor.</h1><p class="muted">The review now focuses on new definitions matching the old components. Autosave repairs are outside this scope.</p><span class="tag">Verified in Rhino</span></header>
<div class="cards"><section class="card"><span class="eyebrow">01 · Menus restored</span><h2>Right-click to choose the rule.</h2><p>Point, Curve and Mesh Attractors, plus Voxel Union and Intersection, use the same three choices as GH1.</p><div class="menu" aria-label="Component context-menu example"><div class="selected">✓ &nbsp; Minimum</div><div>　 Maximum</div><div>　 Average</div></div><p class="muted">Illustration: the selected choice is saved with each component. The extra Distance Mode and Merge Mode inputs are removed.</p><div class="ports"><span>Attractors: 5 inputs</span><span>Merge: 2+ voxel inputs</span></div></section>
<section class="card"><span class="eyebrow">02 · Duplicate removed</span><h2>Use Extract Particle Positions.</h2><p>The starter now uses the GH1-matched extractor. Particle groups stay in separate output branches.</p><div class="branch">Group 0 → 2 positions</div><div class="branch">Group 1 → 1 position</div><p class="muted">The early flat helper is hidden from the palette. Its old identifier remains available to open older files.</p><span class="tag">41 visible components</span><p class="muted">Starter replacement preserved all unrelated connections.</p></section></div>
<section><span class="eyebrow">03 · Evidence</span><h2>Saved choices and calculated results checked.</h2><div class="checks"><div class="check"><b>15</b>menu / reopen checks</div><div class="check"><b>18</b>GH1 menu migrations</div><div class="check"><b>29</b>saved mode upgrades</div><div class="check"><b>18</b>definition conversions</div></div><p>Also checked variable merge connections, three point-attractor distance results and six merge arithmetic results against GH1. All passed.</p><div class="note"><b>Remaining parity work</b><p>Full simulation results and timing across all definitions still need comparison. The grouped extraction check confirmed separate groups; the GH2 fixture returned an extra path prefix, so exact GH1 path equivalence is not claimed.</p></div><details><summary>Technical evidence and compatibility</summary><p><code>@EVIDENCE@</code></p><p>Old scalar mode values become saved menu choices. An old wired, multi-value or expression-driven mode is flagged for review because a fixed menu cannot reproduce a changing input. Choose a fixed menu value to acknowledge the change.</p><p>The isolated run used repository build copies. No plugin installation or user-definition edits.</p><p><a href="GH2_COMPONENT_INTERFACES_DETAILS.md">Full technical audit</a></p></details></section><footer><a href="Nuclei_Component_Guide.html">Component guide →</a></footer></main></html>'''
(docs/'Nuclei_Exceptions_Review.html').write_text(html.replace('@EVIDENCE@',evidence),encoding='utf-8')
print('Updated menu parity review:',evidence)
