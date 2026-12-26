"""Explicit GH1-referenced07 layout plan after the authorized mapper replacement."""
import json
from pathlib import Path
repo=Path(__file__).resolve().parents[2];e=repo/'development/gh2-validation/scratch/layout-07-review-20261203'
rows=json.loads((e/'native-conversion.json').read_text());m=json.loads((e/'migration-result.json').read_text())
o={i:r['id'] for i,r in enumerate(rows)};o[203]=m['mapper'];o[204]=m['extractor']
o[161]=m['tree_paths']
removed=set(m['removed_ids']);members={r['id']:list(r['members']) for r in rows if r['type']=='GroupObject'}
for gid,ids in m['group_additions'].items():members[gid]+=ids
empty=[];valid=set(o.values())-removed
while True:
    new=[gid for gid,ids in members.items() if gid in valid and not(set(ids)&valid)]
    if not new:break
    empty+=new;valid-=set(new)
p={'destination':str(repo/'development/gh2-layouts/scratch/07_Gradient_Map_Layout_Review/07_Gradient Map.ghz'),
   'positions':{},'right_edges':{},'labels':{},'colours':{},'remove_groups':empty,
   'sliders':[r['id'] for r in rows if r['type']=='NumberSliderObject'],'slider_width':263,
   'value_lists':{o[187]:[280,162],o[195]:[350,262]},'sizes':{o[156]:[263,22],**{o[i]:[210,22] for i in [139,141,144,153]}},
   'group_additions':{o[1]:[o[14]],o[5]:[o[198]],o[28]:[o[125]]},
   'new_groups':[{'name':'Preview','colour':'Teal','members':[o[i] for i in [193,194,195,202]]}],
   'solver':o[192],'reset':o[120],'toggle_right':2280,'horizontal_pairs':[],
   'control_stacks':[],
   'visible_preview_ids':[o[i] for i in [122,126,173,193,194,202]],
   'auxiliary_ids':[o[i] for i in list(range(125,156))+[196,199,201] if i not in (126,132)],
   'focus_groups':{'design-space':o[2],'image-map':o[1],'environment':o[5],'particles':o[22],
                   'gradient-legend':o[28],'parameter-labels':o[25]},
   'geometry_groups':[o[2],o[1]],
   'regions':{'workflow':[40,100,3340,1300,.8],'mapping':[40,0,1550,850,1.1],
              'legend':[540,1430,3560,500,.9],'labels':[480,1950,2700,1080,.85]}}
def pos(i,x,y):p['positions'][o[i]]=[x,y]
def right(i,x):p['right_edges'][o[i]]=x
def label(i,name):p['labels'][o[i]]=name
def pair(i,j,inp=None,out=None,move='target',tol=.01):
    v={'source':o[i],'target':o[j],'move':move}
    if inp is not None:v['input']=inp
    if out is not None:v['output']=out
    if tol!=.01:v['rounding_tolerance']=tol
    p['horizontal_pairs'].append(v)
def stack(indices,component,port,base_x,base_y,names):
    for n,(i,name) in enumerate(zip(indices,names)):
        pos(i,base_x,base_y+40*n);right(i,base_x+263);label(i,name)
    p['control_stacks'].append({'ids':[o[i] for i in indices],'component':o[component],'input':port,'spacing':40})
# GH1 used transparent singleton groups as conversion metadata. Preserve them,
# with neutral frames and no newly visible duplicate captions.
for i,r in enumerate(rows[:94]):
    if r['id'] not in empty:p['colours'][r['id']]='Flat';p['labels'][r['id']]=''
for i,name,colour in [(0,'Wrapping','Violet'),(1,'Image Mapping','Violet'),(2,'Define Design Space','Violet'),
 (5,'Environment Settings','Violet'),(6,'Voxel Geometry','Violet'),(14,'','Flat'),
 (22,'Construct Slime Particles','Yellow'),(24,'Iteration Limit','Violet'),(25,'Simulation Labels','Teal'),
 (26,'Iteration Label','Flat'),(27,'Environment Labels','Flat'),(28,'Display Gradient','Teal'),
 (29,'Mapping Labels','Flat'),(30,'Particle Labels','Flat'),(84,'Particle Trail Settings','Yellow')]:
    label(i,name);p['colours'][o[i]]=colour
pos(184,560,300);right(184,600)
stack([106,94,95,96],184,0,100,260,['Voxel Size','X Voxels','Y Voxels','Z Voxels'])
pos(185,730,450);right(185,830);label(185,'Voxel Positions')
pos(187,900,110);label(187,'Voxel Value Type')
pos(203,1400,330);right(203,1500)
pos(109,1390,570);label(109,'Mapped Range')
stack([111,110],203,2,900,460,['Target Start','Target End'])
pos(192,2500,350);label(120,'Reset')
pair(184,203,0,0);pair(203,192,2,0)
pos(197,2150,580);right(197,2250)
stack([97,99,198,98],197,0,1600,540,['Diffuse Rate','Decay Rate','Falloff','Diffuse Range'])
pos(113,2000,770);label(113,'Wrap');pos(188,2160,770);right(188,2250);pair(113,188,0,move='source')
pos(189,2150,870);right(189,2250)
stack([121],189,0,1600,780,['Maximum Iterations'])
pos(200,2150,1050);right(200,2250)
stack([190,119,118,117,116,114,115],200,2,1600,880,
      ['Particle Count','Speed','Sensor Distance','Sensor Angle','Rotation Angle','Deposit','Wander'])
pos(191,2150,1350);right(191,2250)
stack([183],191,0,1600,1200,['Trail Size'])
pos(193,3270,140);right(193,3320)
pos(202,3270,230);right(202,3320)
pos(194,3280,390);right(194,3320)
pos(195,2770,470);label(195,'Voxel Preview Type');pair(192,194,0,1)
# Preserve GH1's two parallel mesh/label branches in the legend.
legend={125:(650,1440),180:(650,1540),179:(850,1470),181:(950,1640),182:(1050,1490),
124:(1250,1470),123:(1250,1600),204:(1040,1760),122:(1460,1480),158:(1620,1480),
159:(1810,1440),167:(1810,1570),161:(1990,1480),163:(1870,1690),162:(2280,1510),
164:(2440,1530),160:(2600,1400),168:(2600,1590),165:(2780,1410),169:(2780,1600),
166:(2950,1430),170:(2950,1620),178:(3260,1500),171:(3130,1620),175:(3300,1620),
172:(3480,1620),174:(3710,1605),176:(3730,1710),177:(3510,1400),173:(3960,1440)}
for i,xy in legend.items():pos(i,xy[0],xy[1]+100)
right(163,2133);label(163,'Legend Spacing');label(181,'Overlap')
pair(181,182,1,move='source')
for i,j,inp,out in [(179,182,0,0),(182,124,1,0),(124,122,0,0),(122,158,0,0),
                    (161,162,0,0),(162,164,0,0),(160,165,0,0),(168,169,0,0),
                    (165,166,0,0),(169,170,0,0),(170,171,0,0),(171,175,0,0),
                    (175,172,1,0),(172,174,0,0),(166,177,0,0),(177,173,0,0)]:pair(i,j,inp,out)
# Retain the complete GH1 labels/iteration annotation graph beneath the legend.
ys={142:2040,141:2080,134:2140,136:2180,140:2210,199:2240,137:2270,144:2330,
149:2400,151:2445,153:2500,155:2540,154:2570,152:2600,150:2630,148:2660,
146:2690,201:2720,143:2750,139:2810,138:2890}
for i,y in ys.items():pos(i,1300,y);right(i,1400)
pos(142,1300,2000)
for i in [153,155,154,152,150,148,146,201,143]:p['positions'][o[i]][1]+=40
for i in [139,138]:p['positions'][o[i]][1]+=70
pos(145,550,2380);pos(147,900,2400);pos(196,900,2890)
pos(196,900,2960)
pos(135,1630,2470);pos(127,1740,2200)
pos(157,2090,2130);right(157,2353);label(157,'Label X Offset')
pos(128,2490,2210);pos(133,2090,2500)
pos(132,2090,2380);right(132,2353);label(132,'Label Spacing')
pos(131,2480,2400);pos(130,2640,2380);pos(129,2800,2300);pos(126,3090,2350)
pos(156,2740,2470);label(156,'Label Colour')
pair(157,128,0,move='source');pair(132,131,0,move='source')
pair(131,130,0,0);pair(128,129,0,0);pair(129,126,0,0)
(e/'layout-plan.json').write_text(json.dumps(p,indent=2))
print('Plan:',len(p['sliders']),'sliders;',len(empty),'verified empty groups;',len(p['visible_preview_ids']),'intended previews')
