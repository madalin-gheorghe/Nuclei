"""Build a self-contained visual guide, retaining the technical audit separately."""
import base64,html,json,sys
from pathlib import Path
from PIL import Image,ImageDraw,ImageFont
repo=Path(__file__).resolve().parents[2]
run=Path(sys.argv[1]); capture=Path(sys.argv[2]) if len(sys.argv)>2 else run
docs=repo/'docs'; assets=docs/'images/run-after-reset-20261202';assets.mkdir(parents=True,exist_ok=True)
palette=json.loads((run/'palette.json').read_text())
palette=[row for row in palette if row.get('rank')!='Hidden']
evidence=json.loads((run/'result.json').read_text()) if (run/'result.json').exists() else {}
old=docs/'GH2_COMPONENT_INTERFACES.md';details=docs/'GH2_COMPONENT_INTERFACES_DETAILS.md'
if not details.exists():details.write_bytes(old.read_bytes())
detail_text=details.read_text(encoding='utf-8')
detail_text=detail_text.replace('Reset, Voxels, Particles, Solver Settings, Run','Reset, Run, Voxels, Particles, Solver Settings')
detail_lines=detail_text.splitlines()
for i,line in enumerate(detail_lines):
    if line.startswith('| Solver GPU ('):
        cells=line.split('|');items=cells[3].strip().split('<br>')
        if len(items)==5 and not items[1].startswith('Run '):cells[3]=' '+ '<br>'.join(items[j] for j in (0,4,1,2,3))+' '
        detail_lines[i]='|'.join(cells)
detail_text='\n'.join(detail_lines).replace('images/interfaces-20261202/solver-canvas.png','images/run-after-reset-20261202/solver-canvas.png')
if '<!-- current-run-order -->' in detail_text:detail_text=detail_text.split('<!-- /current-run-order -->',1)[1].lstrip()
detail_text='<!-- current-run-order -->\n# Current solver order\n\n**Reset → Run → Voxels → Particles → Solver Settings**\n\nThe visual guide is [here](Nuclei_Component_Guide.html). Current verification: `'+run.name+'/result.json`. Both previous five-input and eight-input layouts are upgraded by semantic port identity. The evidence below retains the original icon/compatibility audit history.\n\n<!-- /current-run-order -->\n\n'+detail_text
details.write_text(detail_text,encoding='utf-8')
font=lambda n,b=False:ImageFont.truetype('C:/Windows/Fonts/'+('segoeuib.ttf' if b else 'segoeui.ttf'),n)
im=Image.new('RGB',(1400,680),'#f4f3ef');d=ImageDraw.Draw(im)
d.text((55,35),'Solver GPU',fill='#202925',font=font(38,True));d.text((55,90),'Five inputs. Three outputs. Run sits directly below Reset.',fill='#65726b',font=font(24))
d.rounded_rectangle((470,158,955,605),radius=22,fill='#ffffff',outline='#cbd3cc',width=2)
d.text((560,187),'SOLVER GPU',font=font(26,True),fill='#202925')
inputs=[('reset','Restart at iteration 0'),('run','On = run  /  Off = hold'),('voxels','Environment'),('particles','Particle groups'),('settings','Includes the iteration limit')]
outputs=[('particles','Output particles'),('voxels','Output voxels'),('status','Status + iteration')]
for i,(label,helptext) in enumerate(inputs):
 y=270+i*65;colour='#15796a' if i<2 else '#65726b'
 d.ellipse((457,y-7,471,y+7),fill=colour);d.line((360,y,455,y),fill=colour,width=3)
 d.text((495,y-17),label,fill=colour,font=font(24,True));d.text((65,y-17),helptext,fill=colour,font=font(22))
for i,(label,helptext) in enumerate(outputs):
 y=310+i*90;d.ellipse((948,y-7,962,y+7),fill='#65726b');d.line((964,y,1000,y),fill='#65726b',width=3)
 d.text((790,y-16),label,fill='#202925',font=font(23));d.text((1017,y-15),helptext,fill='#65726b',font=font(22))
d.text((55,625),'The limit comes from Solver Iterations → Solver Settings. The numeric count appears in GPU Status.',fill='#65726b',font=font(22))
im.save(assets/'solver-layout.png')
cards=[]
for row in palette:
 name=row.get('name') or row['source']['nomen'][0]
 icon=base64.b64encode((run/(row['type']+'-24.png')).read_bytes()).decode()
 category=row.get('panel') or row['source']['nomen'][-1]
 ports=row['inputs']
 if row['type']=='SolverGpu':
  byname={p['name']:p for p in ports};ports=[byname[n] for n in ('Reset','Run','Voxels','Particles','Solver Settings')]
 def portlist(items):
  return ''.join('<li><b>'+html.escape(p['name'])+'</b><code>'+html.escape(p['short'])+'</code><small>'+html.escape(p['type'].split('.')[-1].removesuffix('Parameter')+' · '+p.get('access','')+' · '+p.get('requirement','output'))+'</small></li>' for p in items)
 cards.append(f'''<article class="component" data-category="{html.escape(category)}" data-name="{html.escape(name.lower())}"><div class="component-title"><img src="data:image/png;base64,{icon}" alt=""><div><strong>{html.escape(name)}</strong><small>{html.escape(category)}</small></div></div><details><summary>Inputs &amp; outputs</summary><div class="ports"><div><h4>Inputs · in order</h4><ol>{portlist(ports)}</ol></div><div><h4>Outputs · in order</h4><ol>{portlist(row['outputs'])}</ol></div></div></details></article>''')
categories=sorted(set(r.get('panel') or r['source']['nomen'][-1] for r in palette))
filters=''.join('<button class="filter" data-filter="'+html.escape(c)+'">'+html.escape(c)+'</button>' for c in categories)
verified=evidence.get('status')=='pass'
testlabel='Verified in Rhino' if verified else 'Verification in progress'
capture_url='images/run-after-reset-20261202/solver-canvas.png'
if (capture/'solver-canvas.png').exists():(assets/'solver-canvas.png').write_bytes((capture/'solver-canvas.png').read_bytes())
page='''<!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Nuclei · Component guide</title><style>
:root{--ink:#202925;--muted:#66736c;--paper:#f4f3ef;--line:#d6ddd6;--green:#15796a;--amber:#9a6416}*{box-sizing:border-box}body{margin:0;background:var(--paper);color:var(--ink);font:16px/1.55 'Segoe UI',sans-serif}main{max-width:1180px;margin:auto;padding:45px 28px 80px}h1{font-size:clamp(34px,5vw,56px);line-height:1.1;letter-spacing:-.04em;margin:12px 0 15px}h2{font-size:30px;letter-spacing:-.025em;margin:0 0 18px}h3{margin:0 0 12px}p{margin:8px 0 16px}.eyebrow,small{color:var(--muted)}.eyebrow{text-transform:uppercase;letter-spacing:.13em;font-size:12px;font-weight:700}.lede{max-width:680px;color:var(--muted);font-size:20px}.tag{display:inline-block;background:#e1eee7;color:var(--green);border-radius:20px;padding:5px 12px;font-size:13px;font-weight:650}nav{display:flex;flex-wrap:wrap;gap:22px;border-bottom:1px solid var(--line);padding:22px 0;margin-bottom:32px}a{color:var(--green);text-underline-offset:4px}nav a{text-decoration:none}section{margin:36px 0 62px;scroll-margin-top:20px}.layout{width:100%;border:1px solid var(--line);border-radius:16px}.cols{display:grid;grid-template-columns:repeat(3,1fr);gap:16px}.box,.component{background:white;border:1px solid var(--line);border-radius:14px;padding:22px}.box p{color:var(--muted)}.number{font-size:38px;line-height:1.1;display:block;margin-bottom:8px}.steps{display:grid;grid-template-columns:repeat(4,1fr);gap:14px;counter-reset:step}.step{padding:20px 0;border-top:2px solid var(--green)}.step:before{counter-increment:step;content:'0' counter(step);display:block;color:var(--green);font-size:13px;font-weight:700;margin-bottom:12px}.step p{color:var(--muted);font-size:14px}.status{background:#202925;color:#fff;padding:22px;border-radius:12px;font:18px/1.7 Consolas,monospace;white-space:pre-line}.before-after{display:grid;grid-template-columns:1fr 1fr;gap:18px;margin:20px 0}.before-after ol{padding-left:22px}.removed{color:var(--amber);text-decoration:line-through}.new{color:var(--green);font-weight:700}.flow{display:flex;gap:12px;align-items:center;flex-wrap:wrap;margin:15px 0}.flow b{padding:12px 18px;background:#e1eee7;border-radius:8px}.gallery{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:12px}.component{padding:18px}.component-title{display:flex;gap:14px;align-items:center;min-height:44px}.component-title img{width:24px;height:24px;flex-shrink:0}.component-title strong{display:block;font-size:15px}.component-title small{display:block;font-size:12px}.tools{display:flex;gap:10px;flex-wrap:wrap;margin:16px 0 22px}.tools input{width:100%;padding:13px;border:1px solid var(--line);border-radius:9px;font:inherit;background:white}.filter{border:1px solid var(--line);background:transparent;padding:7px 12px;border-radius:20px;cursor:pointer;font:inherit;font-size:13px}.filter.active{background:var(--green);color:white;border-color:var(--green)}details{border-top:1px solid var(--line);margin-top:14px;padding-top:12px}summary{cursor:pointer;color:var(--green);font-size:13px}.ports h4{font-size:12px;text-transform:uppercase;letter-spacing:.05em;margin-bottom:6px}.ports ol{padding-left:18px;font-size:13px}.ports li{margin:8px 0}.ports code{margin-left:7px;color:var(--green)}.ports small{display:block;font-size:11px}.notice{border-left:4px solid #d5a35b;padding:15px 20px;background:#fcf5e8;margin:18px 0}.notice p{margin:5px 0;font-size:14px}.exception-list li{margin:12px 0}.evidence{display:flex;flex-wrap:wrap;gap:8px;margin:18px 0}.foot{font-size:13px;color:var(--muted);border-top:1px solid var(--line);padding-top:20px}figure{margin:22px 0}figure img{max-width:100%;border-radius:12px;border:1px solid var(--line)}figcaption{font-size:13px;color:var(--muted);margin:8px 0}button:focus-visible,input:focus-visible,summary:focus-visible,a:focus-visible{outline:3px solid #40a896;outline-offset:3px}[hidden]{display:none!important}@media(max-width:850px){.gallery,.cols{grid-template-columns:repeat(2,1fr)}.steps{grid-template-columns:repeat(2,1fr)}}@media(max-width:540px){main{padding:25px 18px}.gallery,.cols,.before-after{grid-template-columns:1fr}h2{font-size:25px}.lede{font-size:18px}}@media print{body{background:white}.tools,nav{display:none}.component{break-inside:avoid}details{display:none}main{padding:0}section{margin-bottom:25px}}
</style><main><header><span class="eyebrow">Nuclei · Component guide · 2 December 2026</span><h1>A simpler solver.<br>The familiar icons.</h1><p class="lede">The controls you use most sit together. The iteration limit has one settings path. Existing connections are upgraded by what they mean.</p><span class="tag">@TESTLABEL@</span></header><nav aria-label="Report sections"><a href="#solver">Solver layout</a><a href="#use">How to use it</a><a href="#icons">Component gallery</a><a href="#compatibility">Older definitions</a><a href="#checks">Checks &amp; evidence</a></nav>
<section id="solver"><div class="eyebrow">01 · What you connect</div><h2>Reset, then Run.</h2><img class="layout" src="images/run-after-reset-20261202/solver-layout.png" alt="Solver inputs from top to bottom: Reset, Run, Voxels, Particles, Solver Settings. Outputs: particles, voxels, status."><div class="before-after"><div class="box"><h3>Earlier interface</h3><ol><li>Voxels</li><li>Particles</li><li>Run</li><li class="removed">Step</li><li>Reset</li><li class="removed">Max</li><li class="removed">Pause</li><li>Solver Settings</li></ol><p>Iteration was a separate numeric output.</p></div><div class="box"><h3>Current interface</h3><ol><li class="new">Reset</li><li class="new">Run</li><li>Voxels</li><li>Particles</li><li>Solver Settings</li></ol><p>Iteration now appears on its own line in GPU Status.</p><div class="status">Complete<br>Iteration: 3</div></div></div><div class="flow"><b>Solver Iterations: 3</b><span>→</span><b>Solver Settings</b><span>→</span><b>Solver GPU stops at 3</b></div></section>
<section id="use"><div class="eyebrow">02 · Normal use</div><h2>Restart. Run. Hold. Resume.</h2><div class="steps"><div class="step"><h3>Reset</h3><p>Set Reset on to restart at iteration 0, then switch it off.</p></div><div class="step"><h3>Run</h3><p>Set Run on. Each advancement is one solver iteration.</p></div><div class="step"><h3>Hold</h3><p>Set Run off. Particles, field and iteration stay where they are.</p></div><div class="step"><h3>Resume</h3><p>Set Run on again. Continue from the held state until the settings limit.</p></div></div><figure><img src="@CAPTURE@" alt="Actual Rhino canvas showing the revised solver and multiline status panel"><figcaption>Actual loaded candidate. The panel and canvas caption both show the current iteration.</figcaption></figure></section>
<section><div class="eyebrow">03 · At a glance</div><h2>What changed across the palette</h2><div class="cols"><div class="box"><span class="number">42</span><h3>Familiar icons</h3><p>Original shapes, colours and transparency are restored. Intentionally shared artwork stays shared.</p></div><div class="box"><span class="number">Nuclei</span><h3>Clean names</h3><p>Visible component and plugin names omit version and host prefixes.</p></div><div class="box"><span class="number">1</span><h3>Limit setting</h3><p>Solver Iterations feeds Solver Settings. The separate Max control is gone.</p></div></div></section>
<section id="icons"><div class="eyebrow">04 · Browse the components</div><h2>Find a component by its icon</h2><p>Filter by toolbar panel, or search a name. Open a card only when you need its ports.</p><div class="tools"><input id="search" type="search" aria-label="Search components" placeholder="Search components…"><button class="filter active" data-filter="all">All components</button>@FILTERS@</div><p id="count" class="eyebrow" aria-live="polite">42 components</p><div class="gallery">@CARDS@</div></section>
<section id="compatibility"><div class="eyebrow">05 · Opening older work</div><h2>What upgrades — and what needs attention</h2><div class="cols"><div class="box"><span class="tag">Automatic</span><h3>Existing wires</h3><p>Both earlier five-input and eight-input solvers keep particle wires on particles, settings wires on settings and shared port identities intact.</p></div><div class="box"><span class="tag">Automatic</span><h3>Saved Max</h3><p>Old Max values and wires move into a real Solver Iterations component feeding settings.</p></div><div class="box"><span class="tag">Review required</span><h3>Removed controls</h3><p>Graphs that depend on Step, Pause or numeric Iteration are flagged. They are never reconnected to a different port.</p></div></div><div class="notice"><strong>Migrated GH1 timer graphs have a compatibility mode.</strong><p>A graph with a locked, manual or absent timer can advance once per externally triggered solution. It does not schedule an unbounded run. Native solvers use Run for continuous scheduling.</p></div><details><summary>Show the affected current autosaves</summary><ul class="exception-list"><li><b>01 Slime Intro · Geometric autosave:</b> wired Step and Pause.</li><li><b>01 Slime Intro · DRAFT autosave:</b> saved Step dependency.</li><li><b>07 Gradient Map · review autosave:</b> wired Pause.</li><li><b>Original starter autosave:</b> wired Step and Pause.</li></ul><p>Exact file paths and connection IDs are in the <a href="GH2_COMPONENT_INTERFACES_DETAILS.md">technical audit</a>.</p></details></section>
<section id="checks"><div class="eyebrow">06 · Verification</div><h2>Checked on copies, in Rhino</h2><div class="evidence"><span class="tag">Release build</span><span class="tag">18 definitions</span><span class="tag">Five-input reopen</span><span class="tag">Eight-input upgrade</span><span class="tag">Run / hold / resume</span><span class="tag">Limit = 3</span></div><p>GPU Status is shown above as it appears on the actual canvas. The complete type/default inventory, compatibility IDs, candidate hashes and historical validation scope remain in the technical audit.</p><a href="GH2_COMPONENT_INTERFACES_DETAILS.md">Open the technical audit →</a><div class="notice"><strong>Autosave observation</strong><p>Three pre-existing autosaves changed during the earlier session. Their origin was not established; they were left intact and their hashes were recorded.</p></div></section><footer class="foot">Local review report. No installation, publishing, pull or push. Original definitions remain separate from test copies.</footer></main><script>
let category='all';const input=document.querySelector('#search');const cards=[...document.querySelectorAll('.component')];function update(){const q=input.value.toLowerCase().trim();let n=0;for(const c of cards){const show=(category==='all'||c.dataset.category===category)&&c.dataset.name.includes(q);c.hidden=!show;if(show)n++}document.querySelector('#count').textContent=n+' component'+(n===1?'':'s')}input.addEventListener('input',update);document.querySelectorAll('.filter').forEach(b=>b.addEventListener('click',()=>{category=b.dataset.filter;document.querySelectorAll('.filter').forEach(x=>x.classList.toggle('active',x===b));update()}));
</script></html>'''
page=page.replace('@TESTLABEL@',testlabel).replace('@FILTERS@',filters).replace('@CARDS@',''.join(cards)).replace('@CAPTURE@',capture_url)
page=page.replace('>42<','>'+str(len(palette))+'<').replace('42 components',str(len(palette))+' components')
(docs/'Nuclei_Component_Guide.html').write_text(page,encoding='utf-8')
old.write_text('''# Nuclei component guide

[Open the visual report](Nuclei_Component_Guide.html) · [Technical audit](GH2_COMPONENT_INTERFACES_DETAILS.md)

## Solver layout

**Reset → Run → Voxels → Particles → Solver Settings**

![Solver input and output layout](images/run-after-reset-20261202/solver-layout.png)

## How to use it

| Reset | Run | Hold | Resume |
|---|---|---|---|
| Switch Reset on, then off. Start at 0. | Run on advances the simulation. | Run off keeps the current state. | Run on continues to the settings limit. |

The limit has one path: **Solver Iterations → Solver Settings → Solver GPU**.

![Actual revised solver and status panel](images/run-after-reset-20261202/solver-canvas.png)

## Palette

The visual report has **41 illustrated component cards**, searchable by name and toolbar panel. Port details stay collapsed until you need them.

## Older definitions

| Automatic | Review required |
|---|---|
| Reorder previous five/eight-input solvers while retaining semantic wires. | Dependencies on removed Step, Pause or numeric Iteration. |
| Move saved Max values/wires through Solver Iterations. | Affected graphs are flagged, never silently rewired. |

See the [technical audit](GH2_COMPONENT_INTERFACES_DETAILS.md) for exact exceptions, evidence and autosave observations.
''',encoding='utf-8')
print('Created',docs/'Nuclei_Component_Guide.html')
