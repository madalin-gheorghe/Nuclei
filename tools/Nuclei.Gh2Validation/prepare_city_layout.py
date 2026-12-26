"""GH1-referenced City Map layout; no processing or saved-value changes."""
import json
from pathlib import Path
repo=Path(__file__).resolve().parents[2];e=repo/'development/gh2-validation/scratch/layout-08-review-20261203'
rows=json.loads((e/'native-before.json').read_text());o={i:r['id'] for i,r in enumerate(rows)}
valid=set(o.values());empty=[]
while True:
    gone=[r['id'] for r in rows if r['type']=='GroupObject' and r['id'] in valid and not(set(r['members'])&valid)]
    if not gone:break
    empty+=gone;valid-=set(gone)
p={'destination':str(repo/'development/gh2-layouts/scratch/08_City_Map_Layout_Review/08_City Map.ghz'),
   'positions':{},'right_edges':{},'labels':{},'colours':{},'remove_groups':empty,
   'sliders':[r['id'] for r in rows if r['type']=='NumberSliderObject'],'slider_width':263,
   'value_lists':{o[69]:[350,262],o[74]:[280,162],o[76]:[280,162]},'sizes':{o[80]:[263,22]},
   'group_additions':{o[44]:[o[79]]},
   'new_groups':[{'name':'Preview','colour':'Teal','members':[o[i] for i in [66,69,70,80]]}],
   'solver':o[63],'reset':o[58],'toggle_right':2450,'horizontal_pairs':[],
   'control_stacks':[],'visible_preview_ids':[o[66],o[70]],'auxiliary_ids':[],
   'focus_groups':{'design-space':o[1],'maps':o[44],'environment':o[4],'particles':o[11]},
   'geometry_groups':[o[1],o[44]],
   'regions':{'workflow':[40,40,3400,1670,.8],'mapping':[40,40,1700,980,1.0],
              'controls':[1730,760,760,980,1.0],'previews':[2780,200,650,850,1.0]}}
def pos(i,x,y):p['positions'][o[i]]=[x,y]
def right(i,x):p['right_edges'][o[i]]=x
def label(i,name):p['labels'][o[i]]=name
def pair(i,j,inp=None,out=None,move='target',tol=.01):
    v={'source':o[i],'target':o[j],'move':move}
    if inp is not None:v['input']=inp
    if out is not None:v['output']=out
    if tol!=.01:v['rounding_tolerance']=tol
    p['horizontal_pairs'].append(v)
def stack(indices,component,port,x,y,names):
    for n,(i,name) in enumerate(zip(indices,names)):
        pos(i,x,y+40*n);right(i,x+263);label(i,name)
    p['control_stacks'].append({'ids':[o[i] for i in indices],'component':o[component],'input':port,'spacing':40})
for i in [0,1,4,11,14,43,44]:p['colours'][o[i]]='Flat';label(i,'')
for i,name,colour in [(0,'Wrapping','Violet'),(1,'Define Design Space','Violet'),(4,'Environment Settings','Violet'),
        (11,'Construct Slime Particles','Yellow'),(14,'Particle Trail Settings','Yellow'),
        (43,'Iteration Limit','Violet'),(44,'City and River Maps','Violet')]:
    label(i,name);p['colours'][o[i]]=colour
pos(60,550,300);right(60,600)
stack([50,45,46],60,0,100,260,['Voxel Size','X / Y Voxels','Z Voxels'])
pos(73,1400,300);right(73,1500);label(73,'City Map — Minimum Density')
pos(74,850,90);label(74,'City Value Type')
stack([79,78],73,2,850,330,['City Target Start','City Target End'])
pos(75,1400,680);right(75,1500);label(75,'River Mask — Maximum Density')
pos(76,850,780);label(76,'River Value Type')
pos(77,1600,320);right(77,1680);label(77,'Combine Map Fields')
pos(63,2720,350);label(58,'Reset');label(51,'Wrap')
pair(60,73,0,0);pair(73,77,0,0);pair(77,63,2,0)
pos(65,2310,830);right(65,2400)
stack([47,49,67,48],65,0,1780,790,['Diffuse Rate','Decay Rate','Falloff','Diffuse Range'])
pos(64,2310,1020);right(64,2400);pos(51,2200,1020);pair(51,64,0,move='source')
pos(71,2310,1110);right(71,2400)
stack([72],71,0,1780,1110,['Maximum Iterations'])
pos(68,2310,1320);right(68,2400)
stack([62,57,56,55,54,52,53],68,2,1780,1230,['Particle Count','Speed','Sensor Distance','Sensor Angle','Rotation Angle','Deposit','Wander'])
pos(61,2310,1620);right(61,2400)
stack([59],61,0,1780,1620,['Trail Size'])
pos(70,3270,330);right(70,3360);pair(63,70,0,0,tol=.5)
pos(66,3270,500);right(66,3360)
pos(69,2820,600);label(69,'Voxel Preview Type')
pos(80,2860,850);label(80,'Voxel Colour');pair(80,66,4,move='source')
(e/'layout-plan.json').write_text(json.dumps(p,indent=2))
print('Plan:',len(rows),'objects;',len(empty),'verified empty groups;',len(p['sliders']),'uniform sliders; two embedded maps.')
