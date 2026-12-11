# coding: utf-8
"""Entry point executed once inside the isolated Rhino process."""
import json
import os
import sys
import time
import traceback
import math
import System
from System.IO import File

request = json.loads(File.ReadAllText(os.environ['NUCLEI_LAYOUT_REQUEST']))
sys.path.insert(0,request['tools'])
root = os.environ['NUCLEI_INTERFACE_ROOT']
folder = request['staging']
clock = time.time()
notes = []


def write(path, data):
    def text_safe(value):
        if isinstance(value, str):
            try: return value.decode('utf-8')
            except UnicodeEncodeError: return value
            except UnicodeDecodeError: return value.decode('windows-1252')
        if isinstance(value, list): return [text_safe(item) for item in value]
        if isinstance(value, tuple): return [text_safe(item) for item in value]
        if isinstance(value, dict): return dict((text_safe(key), text_safe(item)) for key, item in value.items())
        return value
    File.WriteAllText(path,json.dumps(text_safe(data),indent=2,ensure_ascii=False))


def distinct(values):
    seen = set()
    result = []
    for value in values:
        if value not in seen:
            result.append(value)
            seen.add(value)
    return result


def list_entries(obj):
    from System.Reflection import BindingFlags
    flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public
    result = []
    for item in obj.GetType().GetField('_items',flags).GetValue(obj):
        props = item.GetType()
        name = props.GetProperty('Name',flags).GetValue(item,None)
        text = props.GetProperty('Text',flags).GetValue(item,None)
        selected = props.GetProperty('Selected',flags).GetValue(item,None)
        result.append((unicode(name or ''),unicode(text or ''),bool(selected)))
    return result


def progress(message):
    File.AppendAllText(os.path.join(request['folder'],'progress.txt'),'%6.2fs  %s\n' % (time.time()-clock,message))


def inventory(c):
    objects = c.objects()
    by_id = dict((c.id(o),o) for o in objects)
    ports = dict((c.id(o),c.ports(o)) for o in objects)
    owners = dict((c.id(p),(oid,i)) for oid, pair in ports.items() for i,p in enumerate(pair[1]))
    rows = []
    for oid,o in by_id.items():
        if kind(o) in ('GroupObject','GH_Group'): continue
        x,y,w,h = rect(o.Attributes.Bounds)
        ins, outs = ports[oid]
        inputs = [dict(name=c.name(p),sources=[owners[s] for s in c.sources(p) if s in owners],
                       dy=float(c.grip(p,False).Y)-y) for p in ins]
        rows.append(dict(id=oid,name=c.name(o),type=kind(o),x=x,y=y,w=w,h=h,
                         control=kind(o) in CONTROL_TYPES,inputs=inputs,
                         outputs=[float(c.grip(p,True).Y)-y for p in outs]))
    return by_id,ports,rows


def bounds(rows,margin=0):
    x = min(r[0] for r in rows)-margin
    y = min(r[1] for r in rows)-margin
    return [x,y,max(r[0]+r[2] for r in rows)-x+margin,max(r[1]+r[3] for r in rows)-y+margin]


def all_bounds(c):
    # GH1 paints group captions above the group's reported bounds.
    return bounds([rect(o.Attributes.Bounds) for o in c.objects() if o.Attributes.Bounds.Width>0],20 if c.gh2 else 46)


def read_reference(path):
    if not path: return [],{}
    ref = Canvas(path)
    try:
        objects = dict((ref.id(o),o) for o in ref.objects())
        result = []
        for g in ref.groups():
            members = []
            for oid in ref.members(g):
                obj = objects.get(oid)
                if obj is not None and kind(obj) in CONTROL_TYPES:
                    pivot = obj.Attributes.Pivot
                    members.append((float(pivot.X),float(pivot.Y)))
            if (members or ref.label(g)) and g.Colour.A:
                result.append((ref.label(g),g.Colour,members))
        previews={}
        for obj in objects.values():
            name=ref.name(obj).strip().lower()
            if 'preview' in name and 'setting' not in name and hasattr(obj,'Hidden'):
                previews.setdefault(name,set()).add(not obj.Hidden)
        return result,previews
    finally: ref.close()


def apply_groups(c, reference, preview_members, applied):
    known = set(c.id(o) for o in c.objects())
    for obj in c.objects():
        for port in sum((list(v) for v in c.ports(obj)),[]): known.add(c.id(port))
    while True:
        empty = [g for g in c.groups() if c.gh2 and c.members(g) and not (set(c.members(g)) & known)]
        if not empty: break
        for g in empty:
            oid = c.id(g)
            known.remove(oid)
            applied['removed'].append(oid)
            if c.gh2: c.doc.Objects.Remove(g)
            else: c.doc.RemoveObject(g,False)
    by_id = dict((c.id(o),o) for o in c.objects())
    for g in c.groups():
        members = [by_id[i] for i in c.members(g) if i in by_id]
        if c.gh2:
            controls = [o.Attributes.Pivot for o in members if kind(o) in CONTROL_TYPES]
            matches = []
            for label, colour, points in reference:
                score = sum(any(abs(p.X-x)<=2 and abs(p.Y-y)<=2 for x,y in points) for p in controls)
                if label and label.strip().lower()==c.label(g).strip().lower(): score+=len(controls)+1
                if score: matches.append((score,label,colour))
            matches.sort(key=lambda t:-t[0])
            if matches and (len(matches)==1 or matches[0][0]>matches[1][0]):
                _,label,colour = matches[0]
                palette = [('Gray',(255,255,255)),('Yellow',(221,255,0)),('Cyan',(0,255,255)),
                           ('Violet',(76,0,255)),('Violet',(234,0,255)),
                           ('Green',(66,236,122)),('Teal',(107,255,164))]
                rgb = (colour.R,colour.G,colour.B)
                family = min(palette,key=lambda item:sum((a-b)**2 for a,b in zip(item[1],rgb)))[0]
                g.GroupColour = System.Enum.Parse(clr.GetClrType(OpenColor.Family),family)
                if label and not c.label(g): c.rename(g,label)
            if c.label(g).strip().lower()=='preview':
                g.GroupColour=OpenColor.Family.Teal
            elif any(('voxel' in c.name(o).lower() and 'setting' in c.name(o).lower()) for o in members):
                g.GroupColour=OpenColor.Family.Violet
        if not c.label(g):
            names = [c.name(o) for o in members if kind(o) not in CONTROL_TYPES and kind(o) not in ('GH_Group','GroupObject')]
            names=distinct(names)
            if names and (c.gh2 or g.Colour.A): c.rename(g,' / '.join(names[:2]))
        if not c.gh2 and g.Colour.A and g.Colour.R>160 and g.Colour.G>200 and g.Colour.B<80:
            g.Colour=Color.FromArgb(g.Colour.A,255,215,32)
    if not preview_members: return None
    existing = [g for g in c.groups() if c.label(g).strip().lower()=='preview']
    if not existing:
        group_id = c.id(c.add_group('Preview',preview_members))
        applied['new'].append(group_id)
        return group_id
    group = max(existing,key=lambda g:len(set(c.members(g)).intersection(preview_members)))
    current = set(c.members(group))
    missing = [oid for oid in preview_members if oid not in current]
    for oid in missing:
        if c.gh2: group.AddContent(System.Guid(oid))
        else: group.AddObject(System.Guid(oid))
    if missing: applied['expanded'][c.id(group)] = missing
    return c.id(group)


def configure(c, reference, source_previews, applied):
    objects,ports,rows = inventory(c)
    for oid,obj in objects.items():
        if 'unknown' in kind(obj).lower() or 'placeholder' in kind(obj).lower():
            raise ValueError('Install the missing component before arranging: '+c.name(obj))
        if kind(obj).lower() not in ('solvergpu','solver_gpu'): continue
        run = next((p for p in ports[oid][0] if c.name(p).lower()=='run'),None)
        if run is None:
            notes.append('This solver uses its original GH1 timer interface.')
        elif not c.sources(run) and c.gh2:
            toggle = ToggleObject()
            toggle.UserName = 'Run'
            toggle.ToggleState = False
            c.doc.Objects.Add(toggle,EPoint(0,0))
            if not Connections.Connect(toggle,run,None): raise ValueError('Could not connect Run')
            applied['new'].append(c.id(toggle))
            applied['run_ports'][c.id(run)] = c.id(toggle)
    c.refresh()
    objects,ports,rows = inventory(c)
    labels = {}
    preview_ids = []
    preview_components = []
    has_preview_group = any(c.label(g).strip().lower()=='preview' for g in c.groups())
    for row in rows:
        oid = row['id']
        obj = objects[oid]
        for p in row['inputs']:
            for upstream,output in p['sources']:
                labels.setdefault(upstream,[]).append(p['name'])
        name = (row['name']+' '+row['type']).lower()
        connected = any(p['sources'] for p in row['inputs'])
        visible = str(obj.Display)!='Hidden' if c.gh2 else not getattr(obj,'Hidden',False)
        if c.gh2 and not has_preview_group and not visible:
            visible = source_previews.get(row['name'].strip().lower())=={True}
        if ('preview' in name and 'setting' not in name) or 'text tag' in name or 'texttag' in name:
            preview_components.append(oid)
            if connected and visible: preview_ids.append(oid)
    targets = {}
    for row in rows:
        for port in row['inputs']:
            for oid,index in port['sources']: targets.setdefault(oid,set()).add(row['id'])
    # Keep visible terminal geometry used as the native viewport output.
    geometry = ('Surface','Mesh','Brep','Curve','Point','Line','Arc','Polyline','Geometry','Box')
    for row in rows:
        obj=objects[row['id']]
        if row['id'] not in targets and any(kind(obj) in (t+'Parameter','Param_'+t) for t in geometry):
            enabled = str(obj.Display)!='Hidden' if c.gh2 else not obj.Hidden
            if enabled and any(p['sources'] for p in row['inputs']):
                preview_ids.append(row['id'])
                preview_components.append(row['id'])
    producers=set(preview_components)
    preview_members=distinct(preview_components+[oid for oid,consumers in targets.items()
            if kind(objects[oid]) in CONTROL_TYPES and consumers.issubset(producers)])
    group_id=apply_groups(c,reference,preview_members,applied)
    for obj in c.objects():
        oid = c.id(obj)
        if not c.gh2 and isinstance(obj,IGH_Component):
            obj.IconDisplayMode = GH_IconDisplayMode.icon
            applied.setdefault('icon_components',[]).append(oid)
        if c.gh2: obj.Display = ObjectDisplay.Visible if oid in preview_ids else ObjectDisplay.Hidden
        elif hasattr(obj,'Hidden'): obj.Hidden = oid not in preview_ids
        if kind(obj) in ('GH_BooleanToggle','ToggleObject') and labels.get(oid)==['Run']:
            c.rename(obj,'Run')
        elif kind(obj) in CONTROL_TYPES:
            if oid in labels and c.label(obj).strip().lower() in ('','num','list','slider','toggle','col','number slider','value list','boolean toggle','colour swatch'):
                c.rename(obj,' / '.join(distinct(labels[oid])))
        if kind(obj)=='ValueListObject':
            if sum(selected for _,_,selected in list_entries(obj)) == 1:
                obj.Mode = ValueListMode.ShowAll
            else:
                applied.setdefault('retained_list_modes',{})[oid] = str(obj.Mode)
        if kind(obj)=='GH_ValueList': obj.ListMode = GH_ValueListMode.CheckList
    c.refresh()
    for attempt in range(2):
        for obj in c.objects():
            if kind(obj) in ('GH_NumberSlider','NumberSliderObject'):
                c.resize(obj,263,22 if c.gh2 else obj.Attributes.Bounds.Height)
            elif kind(obj)=='ValueListObject':
                longest = max([len(name or text) for name,text,selected in list_entries(obj)] or [0])
                c.resize(obj,max(280,85+8*(longest+len(c.label(obj)))),max(22,20*obj.ItemCount+2))
        c.refresh()
    return preview_ids,group_id,preview_members


def overlaps(c):
    rows = [o for o in c.objects() if kind(o) not in ('GroupObject','GH_Group')]
    pairs = []
    for i,a in enumerate(rows):
        x,y,w,h = rect(a.Attributes.Bounds)
        for b in rows[i+1:]:
            xx,yy,ww,hh = rect(b.Attributes.Bounds)
            if min(x+w,xx+ww)>max(x,xx)+1 and min(y+h,yy+hh)>max(y,yy)+1:
                pairs.append([c.id(a),c.id(b)])
    return pairs


def ordered_state(c):
    return dict((c.id(obj),(kind(obj),[(c.id(p),c.sources(p)) for p in c.ports(obj)[0]])) for obj in c.objects())


def control_wires(c):
    objects,ports,rows=inventory(c)
    outgoing={}
    for row in rows:
        for index,port in enumerate(row['inputs']):
            for oid,output in port['sources']:
                outgoing.setdefault(oid,[]).append((row,index,output))
    for oid,edges in outgoing.items():
        if kind(objects[oid]) not in CONTROL_TYPES or len(edges)!=1: continue
        row,index,output=edges[0]
        count=sum(1 for p in row['inputs'] for source,n in p['sources'] if kind(objects[source]) in CONTROL_TYPES)
        src=ports[oid][1][output]
        dst=ports[row['id']][0][index]
        dy=float(c.grip(dst,False).Y-c.grip(src,True).Y)
        # Dense stacks deliberately fan into adjacent inputs. A sub-pixel
        # mismatch or a lone slider is still eligible for exact alignment.
        if count==1 or abs(dy)<=1.01 or ('solver' in row['type'].lower() and c.name(dst).lower() in ('reset','run')):
            yield objects[oid],row['name'],c.name(dst),dy


def controls_state(c):
    states={}
    for obj in c.objects():
        name=kind(obj)
        if name in ('GH_NumberSlider','NumberSliderObject'):
            number=obj.InternalNumber if c.gh2 else obj.Slider
            states[c.id(obj)]=[str(number.Value),str(number.Lower),str(number.Upper)] if c.gh2 else [str(number.Value),str(number.Minimum),str(number.Maximum)]
        elif name in ('ToggleObject','GH_BooleanToggle'):
            states[c.id(obj)]=bool(obj.ToggleState if c.gh2 else obj.Value)
        elif name=='ValueListObject':
            states[c.id(obj)]=list_entries(obj)
        elif name=='GH_ValueList':
            states[c.id(obj)]=[(unicode(i.Expression),bool(i.Selected)) for i in obj.ListItems]
    return states


def group_conflicts(c):
    groups=c.groups()
    live=set(c.id(o) for o in c.objects())
    seen=dict((c.id(g),set(c.members(g)) & live) for g in groups)
    def descendants(oid):
        found=set()
        pending=list(seen[oid])
        while pending:
            i=pending.pop()
            if i not in found:
                found.add(i)
                pending.extend(seen.get(i,()))
        return found
    content=dict((i,descendants(i)) for i in seen)
    issues=[]
    for n,a in enumerate(groups):
        for b in groups[n+1:]:
            am,bm=content[c.id(a)],content[c.id(b)]
            if am.issubset(bm) or bm.issubset(am) or c.id(a) in bm or c.id(b) in am:continue
            x,y,w,h=rect(a.Attributes.Bounds)
            xx,yy,ww,hh=rect(b.Attributes.Bounds)
            if min(x+w,xx+ww)>max(x,xx)+1 and min(y+h,yy+hh)>max(y,yy)+1:
                issues.append([c.label(a) or c.id(a),c.label(b) or c.id(b)])
    return issues


def place_gh1_triggers(c, objects, rows, targets):
    # A GH1 timer stores target GUIDs separately from normal input wires.
    data=dict((row['id'],row) for row in rows)
    placed={}
    for row in rows:
        oid=row['id']
        if row['name'] not in ('Trigger','Timer'): continue
        archive=GH_Archive()
        if not archive.AppendObject(objects[oid],'Timer'): continue
        chunk=archive.GetRootNode.FindChunk('Timer')
        if not chunk.ItemExists('TargetCount'): continue
        links=[str(chunk.GetGuid('Target',i)) for i in range(chunk.GetInt32('TargetCount'))]
        live=[i for i in links if i in targets]
        solvers=[i for i in live if 'solver' in data[i]['type'].lower()]
        if not (solvers or len(live)==1):continue
        goal=(solvers or live)[0]
        tx,ty=targets[goal]
        x=round(tx+(data[goal]['w']-row['w'])/2.)
        y=ty+data[goal]['h']+38
        for top,bottom in sorted((yy,yy+data[i]['h']) for i,(xx,yy) in targets.items()
                                 if i!=oid and x<xx+data[i]['w']+12 and x+row['w']+12>xx):
            if y+row['h']+12>top and y<bottom+12:y=bottom+12
        targets[oid]=(x,y)
        placed[oid]=goal
    return placed


def main():
    source = request['source']
    if request.get('group_icons'):
        destination = os.path.join(folder,os.path.basename(source))
        c = Canvas(source)
        try:
            original = ordered_state(c)
            objects,ports,rows = inventory(c)
            ids = set(r['id'] for r in rows if
                      ('preview' in (r['name']+' '+r['type']).lower() and 'setting' not in (r['name']+' '+r['type']).lower())
                      or 'text tag' in r['name'].lower())
            uses = {}
            for row in rows:
                for port in row['inputs']:
                    for upstream,index in port['sources']:
                        uses.setdefault(upstream,set()).add(row['id'])
            members = ids | set(i for i,targets in uses.items() if targets.issubset(ids) and kind(objects[i]) in CONTROL_TYPES)
            group = next((g for g in c.groups() if c.label(g).strip().lower()=='preview'),None)
            applied = dict(expanded={},icon_components=[])
            if group is None:
                group = c.add_group('Preview',sorted(members))
            else:
                missing = sorted(members-set(c.members(group)))
                for i in missing: group.AddObject(System.Guid(i))
                applied['expanded'][c.id(group)] = missing
            group_id = c.id(group)
            for obj in c.objects():
                if isinstance(obj,IGH_Component):
                    obj.IconDisplayMode = GH_IconDisplayMode.icon
                    obj.Attributes.ExpireLayout()
                    applied['icon_components'].append(c.id(obj))
            c.refresh()
            c.fit(all_bounds(c))
            c.save(destination,applied)
        finally: c.close()
        c = Canvas(destination)
        try:
            after = ordered_state(c)
            if any(after.get(i)!=v for i,v in original.items()): raise ValueError('Saved wiring changed')
            group = next(g for g in c.groups() if c.id(g)==group_id)
            if not members.issubset(c.members(group)): raise ValueError('Preview members missing')
            if any(o.IconDisplayMode!=GH_IconDisplayMode.icon for o in c.objects() if isinstance(o,IGH_Component)):
                raise ValueError('Saved icon mode differs')
            box = all_bounds(c)
            c.render(os.path.join(folder,'overview.png'),box,min(1.25,2400./box[2],1600./box[3]))
            write(os.path.join(folder,'review.json'),dict(reopened=True,icon_components=len(applied['icon_components']),
                  preview_members=sorted(members),overlaps=overlaps(c),group_intersections=group_conflicts(c)))
        finally: c.close()
        return
    if request.get('inspect_only'):
        c = Canvas(source)
        try:
            box = all_bounds(c)
            c.render(os.path.join(folder,'overview.png'),box,min(1.25,2400./box[2],1600./box[3]))
            write(os.path.join(folder,'review.json'),dict(objects=len(c.objects()),
                  clusters=[c.label(o) for o in c.objects() if kind(o)=='GH_Cluster'],
                  controls=controls_state(c), overlaps=overlaps(c), group_intersections=group_conflicts(c)))
        finally: c.close()
        return
    if request.get('gradient_cluster'):
        from gradient_cluster_review import build
        destination = os.path.join(folder,os.path.basename(source))
        c = Canvas(source)
        try: cluster_id, count, expected = build(c,destination,all_bounds,ordered_state)
        finally: c.close()
        c = Canvas(destination)
        try:
            if ordered_state(c)!=expected: raise ValueError('Cluster wires changed on reopen')
            cluster = next(o for o in c.objects() if c.id(o)==cluster_id)
            if cluster.Document('') is None: raise ValueError('Cluster contents missing on reopen')
            box = all_bounds(c)
            c.render(os.path.join(folder,'overview.png'),box,min(1.25,2200./box[2],1600./box[3]))
            write(os.path.join(folder,'review.json'),dict(reopened=True,clustered_objects=count,inputs=cluster.Params.Input.Count,outputs=cluster.Params.Output.Count))
        finally: c.close()
        return
    progress('Reading reference')
    reference,source_previews = read_reference(request.get('reference')) if source.lower().endswith('.ghz') and not request.get('refine') else ([],{})
    c = Canvas(source)
    progress('Loaded input')
    destination = os.path.join(folder,os.path.basename(source))
    applied = dict(new=[],removed=[],run_ports={},expanded={})
    try:
        original = ordered_state(c)
        old_controls = controls_state(c)
        original_positions=dict((c.id(o),rect(o.Attributes.Bounds)[:2]) for o in c.objects())
        if request.get('refine'):
            preview_ids=[c.id(o) for o in c.objects() if str(o.Display)=='Visible']
            group=next((g for g in c.groups() if c.label(g).strip().lower()=='preview'),None)
            preview_group=c.id(group) if group is not None else None
            preview_members=c.members(group) if group is not None else []
        else:
            preview_ids,preview_group,preview_members = configure(c,reference,source_previews,applied)
        progress('Sized controls and set display options')
        objects,ports,rows = inventory(c)
        if not rows: raise ValueError('The definition has no layout objects')
        groups=[(c.id(g),[i for i in c.members(g) if i in objects]) for g in c.groups()]
        if request.get('refine'):
            targets = {r['id']:tuple(original_positions[r['id']]) for r in rows}
        else:
            targets = arrange_groups(rows,groups,compact=not c.gh2 or request.get('compact',False),preview_group=preview_group)
        before_wires = measurements(rows)
        if c.gh2: targets = align_upper_solver(rows,targets)
        timers = {} if c.gh2 else place_gh1_triggers(c,objects,rows,targets)
        gains = {}
        prior = {}
        for attempt in range(6):
            moved = False
            for oid,(left,top) in targets.items():
                obj = objects[oid]
                b = obj.Attributes.Bounds
                gx,gy = gains.get(oid,(1.,1.))
                if oid in prior:
                    px,py,sx,sy=prior[oid]
                    if abs(sx)>1 and abs(b.X-px)>0.1: gx=(b.X-px)/sx
                    if abs(sy)>1 and abs(b.Y-py)>0.1: gy=(b.Y-py)/sy
                gains[oid]=(gx,gy)
                dx,dy=(left-b.X)/gx,(top-b.Y)/gy
                if abs(left-b.X)>.51 or abs(top-b.Y)>.51:
                    prior[oid]=(b.X,b.Y,dx,dy)
                    c.move(obj,dx,dy)
                    moved=True
            if not moved: break
            c.refresh()
        for attempt in range(3):
            small_offsets=[(obj,dy) for obj,target,port,dy in control_wires(c) if .01<abs(dy)<=2.]
            if not small_offsets: break
            for obj,dy in small_offsets:
                c.move(obj,0,dy/gains.get(c.id(obj),(1.,1.))[1])
            c.refresh()
        c.fit(all_bounds(c))
        expected = ordered_state(c)
        for oid,(typ,inputs) in original.items():
            if oid in applied['removed']: continue
            expected_inputs = [(pid,srcs+[applied['run_ports'][pid]] if pid in applied['run_ports'] else srcs) for pid,srcs in inputs]
            if expected.get(oid)!=(typ,expected_inputs): raise ValueError('Unexpected wiring change '+oid)
        c.save(destination,applied)
        progress('Saved copy')
        if c.gh2:
            retain_assets(source,destination)
            retain_gh2_saved_options(source,destination)
            before,assets = gh2_content(source,applied)
            after,saved_assets = gh2_content(destination,applied)
            diff = [oid for oid in set(before)|set(after) if before.get(oid)!=after.get(oid)]
            if diff or assets!=saved_assets:
                if diff: write(os.path.join(request['folder'],'difference.json'),[before.get(diff[0]),after.get(diff[0])])
                raise ValueError('Archive preservation check failed: '+str(diff))
    finally: c.close()
    c = Canvas(destination)
    progress('Reopened copy')
    try:
        if ordered_state(c)!=expected: raise ValueError('Reopened graph differs from intended connections or identities')
        saved_controls = controls_state(c)
        if any(saved_controls.get(i)!=v for i,v in old_controls.items()):raise ValueError('Saved control value, range or selection changed')
        for obj in c.objects():
            if not c.gh2 and isinstance(obj,IGH_Component) and obj.IconDisplayMode!=GH_IconDisplayMode.icon:
                raise ValueError('Component icon mode was lost on reopen: '+c.name(obj))
            if c.gh2 or hasattr(obj,'Hidden'):
                visible = str(obj.Display)=='Visible' if c.gh2 else not obj.Hidden
                if visible!=(c.id(obj) in preview_ids): raise ValueError('Preview state differs: '+c.name(obj))
            if kind(obj) in ('GH_ValueList','ValueListObject'):
                retained = applied.get('retained_list_modes',{}).get(c.id(obj))
                if retained is not None:
                    if str(obj.Mode) != retained: raise ValueError('Saved value list mode changed')
                    continue
                expanded=(obj.Mode==ValueListMode.ShowAll) if c.gh2 else (obj.ListMode==GH_ValueListMode.CheckList)
                if not expanded:raise ValueError('Value list display mode did not persist')
        box = all_bounds(c)
        by_id=dict((c.id(obj),obj) for obj in c.objects())
        if preview_group:
            group=by_id[preview_group]
            if c.label(group).strip().lower()!='preview' or not set(preview_members).issubset(c.members(group)):
                raise ValueError('Preview group membership changed on reopen')
        timer_positions=[]
        for oid,target in timers.items():
            t=by_id[oid].Attributes.Bounds
            s=by_id[target].Attributes.Bounds
            offset=(t.Left+t.Right-s.Left-s.Right)/2.
            if abs(offset)>1 or t.Top<s.Bottom: raise ValueError('Timer is not beneath '+c.name(by_id[target]))
            timer_positions.append(dict(timer=oid,target=target,centre_offset=float(offset),gap=float(t.Top-s.Bottom)))
        if c.gh2:
            v=c.canvas.VisibleFrame
        else:
            v=c.canvas.Viewport.VisibleRegion
        if any([v.Left>box[0]+20,v.Top>box[1]+20,v.Right<box[0]+box[2]-20,v.Bottom<box[1]+box[3]-20]):
            raise ValueError('Saved view crops the graph')
        conflicts = overlaps(c)
        frames = group_conflicts(c)
        alignment=[dict(control=c.label(obj),target=target,input=port,delta_y=round(dy,3))
                   for obj,target,port,dy in control_wires(c) if abs(dy)>.01]
        for issue in alignment:
            notes.append(u'%s to %s (%s) has a %.2f-unit vertical offset.' %
                         (issue['control'],issue['target'],issue['input'],issue['delta_y']))
        if conflicts: notes.append('Overlapping objects require review. See overlap_pairs.')
        if frames: notes.append('Intersecting group frames require review. See group_overlap_pairs.')
        moved=[]
        for obj in c.objects():
            oid=c.id(obj)
            if oid not in original_positions:continue
            before=original_positions[oid]
            after=rect(obj.Attributes.Bounds)[:2]
            if max(abs(x-y) for x,y in zip(before,after))>=20:
                moved.append(dict(id=oid,name=c.label(obj) or c.name(obj),before=before,after=after))
        c.render(os.path.join(folder,'overview.png'),box,min(1.25,2200./box[2],1600./box[3]))
        if request.get('refine'):
            focus={e['target'] for e in before_wires}
            clip=bounds([rect(by_id[i].Attributes.Bounds) for i in focus],85) if focus else box
            c.render(os.path.join(folder,'workflow.png'),clip,min(1.3,1700./clip[2],1100./clip[3]))
        detail = next((o for o in c.objects() if 'slime' in c.name(o).lower() and 'particle' in c.name(o).lower()),None)
        if detail is None: detail = next(o for o in c.objects() if kind(o) not in ('GroupObject','GH_Group'))
        x,y,w,h = rect(detail.Attributes.Bounds)
        c.render(os.path.join(folder,'detail.png'),[x-460,y-100,max(800,w+540),max(500,h+220)],1.2)
        write(os.path.join(folder,'review.json'),dict(source=source,reference=request.get('reference'),
              reopened=True,preserved=True,workflow_before=before_wires,workflow_after=measurements(inventory(c)[2]),canvas_bounds=box,timer_positions=timer_positions,visible_previews=preview_ids,
              preview_group=preview_group,required_preview_members=preview_members,original_count=len(original),
              final_count=len(expected),moved_targets=len(targets),significant_moves=moved,changes=applied,overlap_pairs=conflicts,group_overlap_pairs=frames,
              control_alignment_exceptions=alignment,notes=notes,elapsed_in_rhino_seconds=round(time.time()-clock,2),status='awaiting visual review'))
    finally: c.close()


try:
    progress('Loading document adapters')
    from native import *
    from preservation import retain_assets, retain_gh2_saved_options, gh2_content
    from arrange import arrange_groups
    from workflow import measurements,align_upper_solver
    CONTROL_TYPES = ('GH_NumberSlider','NumberSliderObject','ToggleObject','GH_BooleanToggle','ValueListObject','GH_ValueList','ColourSwatchObject','GH_ColourSwatch')
    jobs = request.get('jobs',[request])
    failures = []
    for request in jobs:
        folder = request['staging']
        notes = []
        clock = time.time()
        try:
            main()
        except Exception:
            reason = traceback.format_exc()
            File.WriteAllText(os.path.join(request['folder'],'error.txt'),reason)
            failures.append(request['source'])
    write(os.path.join(root,'result.json'),dict(status='failed' if failures else 'pass',reason=', '.join(failures)))
except:
    reason = traceback.format_exc()
    File.WriteAllText(os.path.join(request['folder'],'error.txt'),reason)
    write(os.path.join(root,'result.json'),dict(status='failed',reason=reason))
