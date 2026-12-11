"""Place components using measured native grip offsets. Works in IronPython 2.7."""
from collections import defaultdict


def arrange(rows, compact=False, block_layout=False):
    """Return top-left coordinates. All ports are offsets from the object's top."""
    data = dict((row['id'], row) for row in rows)
    outgoing = defaultdict(list)
    incoming = defaultdict(list)
    for row in rows:
        for port_index, port in enumerate(row['inputs']):
            for source, output in port['sources']:
                if source in data:
                    outgoing[source].append((row['id'], port_index))
                    incoming[row['id']].append((source, output, port_index))

    controls = defaultdict(list)
    owners = {}
    for row in rows:
        targets = outgoing[row['id']]
        if row['control'] and targets and len(set(t for t, i in targets)) == 1:
            target, port = targets[0]
            if not data[target]['control']:
                owners[row['id']] = target
                controls[target].append((port, row))

    anchors = [row for row in rows if row['id'] not in owners]
    key = lambda row: (row['y'], row['x'], row['id'])
    # Break feedback edges only in the placement calculation. No wire is edited.
    depths, visiting = {}, set()
    def depth(oid):
        if oid in depths:
            return depths[oid]
        visiting.add(oid)
        upstream = [source for source, output, port in incoming[oid]
                    if source not in visiting and source not in owners]
        value = max([depth(source) + 1 for source in upstream] or [0])
        visiting.remove(oid)
        depths[oid] = value
        return value

    for row in sorted(anchors, key=key):
        depth(row['id'])
    # Put independent settings alongside the other branches entering their solver.
    # This keeps their wires out of intermediate particle and geometry groups.
    for row in anchors:
        oid = row['id']
        consumers = [target for target, port in outgoing[oid] if target in depths]
        feeds_solver = compact and block_layout and len(set(consumers))==1 and 'solver' in data[consumers[0]]['name'].lower()
        if consumers and ('setting' in (row['name']+' '+row['type']).lower() or feeds_solver):
            depths[oid] = max(depths[oid], min(depths[target] for target in consumers)-1)
    columns = defaultdict(list)
    for row in anchors:
        columns[depths[row['id']]].append(row)

    positions = {}
    left = 60
    control_gap = 48 if compact else 100
    column_gap = (64 if block_layout else 38) if compact else 130
    for rank in sorted(columns):
        column = sorted(columns[rank], key=key)
        largest = max(row['w'] for row in column)
        ctrl_width = max([child['w'] for row in column for port, child in controls[row['id']]] or [0])
        right = left + largest + (ctrl_width + control_gap if ctrl_width else 0)
        bottom = 60
        for row in column:
            oid = row['id']
            cluster = sorted(controls[oid], key=lambda pair: (pair[0], key(pair[1])))
            offsets = []
            # Keep compact rows but honour grip alignment until controls would touch.
            previous_bottom = None
            for port, child in cluster:
                ideal = row['inputs'][port]['dy'] - child['outputs'][0]
                offset = ideal if previous_bottom is None else max(ideal, previous_bottom + 18)
                previous_bottom = offset + child['h']
                offsets.append((child, offset))
            top = bottom - min([0] + [dy for child, dy in offsets])
            # Align the first available upstream port in GH input order.
            for source, output, port in incoming[oid]:
                if source in positions and 0 <= output < len(data[source]['outputs']):
                    top = max(top, positions[source][1] + data[source]['outputs'][output] - row['inputs'][port]['dy'])
                    break
            x = right - row['w']
            positions[oid] = (x, top)
            control_right = (x if compact else right-largest) - control_gap
            for child, dy in offsets:
                positions[child['id']] = (control_right-child['w'], top+dy)
            for port, child in cluster:
                port_name = row['inputs'][port]['name'].lower()
                if 'solver' in row['type'].lower() and port_name in ('reset','run') and 'toggle' in child['type'].lower():
                    shift = 58 if port_name=='reset' else 0
                    positions[child['id']] = (x-child['w']-38-shift,top+row['inputs'][port]['dy']-child['outputs'][0])
            bottom = top + max([row['h']] + [dy + child['h'] for child, dy in offsets]) + 85
        left = right + column_gap
    return positions


def compact_authored_columns(blocks, fallback):
    """Keep authored branch rows and snap nearby group ends to a common column."""
    incoming = dict((b['id'],set(src for p in b['inputs'] for src,n in p['sources']))
                    for b in blocks.values())
    edges = [(blocks[src],blocks[dst]) for dst,sources in incoming.items() for src in sources]
    if not edges or sum(a['original_right']<b['original_right'] for a,b in edges)<.85*len(edges):
        return fallback
    columns = []
    for block in sorted(blocks.values(),key=lambda b:(b['original_right'],b['y'],b['id'])):
        # Full port names can change the width of aligned GH1 components by
        # roughly one small capsule. Keep connected neighbours on distinct columns.
        if (not columns or block['original_right']-columns[-1][0]['original_right']>108 or
            any(b['id'] in incoming[block['id']] or block['id'] in incoming[b['id']] for b in columns[-1])):
            columns.append([])
        columns[-1].append(block)
    positions = {}
    floor = min(b['y'] for b in blocks.values())
    last_right = 0
    for column in columns:
        right = last_right+16
        vertical = {}
        bottom = 0
        for b in sorted(column,key=lambda b:(b['y'],b['id'])):
            top = max(60+b['y']-floor,bottom)
            # Snap to a nearby upstream grip without pulling a lower branch
            # away from its original row.
            for p in b['inputs']:
                candidates = [positions[src][1]+blocks[src]['outputs'][i]-p['dy']
                              for src,i in p['sources'] if src in positions]
                snaps = [y for y in candidates if y>=bottom and abs(y-top)<=38]
                if snaps:
                    top = min(snaps,key=lambda y:abs(y-top))
                    break
            vertical[b['id']] = top
            bottom = top+b['h']+62
            left = 60
            for oid,(x,y) in positions.items():
                previous = blocks[oid]
                shares_row = y+previous['h']+46>top and top+b['h']+46>y
                if shares_row or oid in incoming[b['id']]:
                    left = max(left,x+previous['w']+58)
            right = max(right,left+b['w'])
        for b in column:
            positions[b['id']] = (right-b['w'],vertical[b['id']])
        last_right = right
    def extent(coords,axis,dimension):
        return max(coords[i][axis]+blocks[i][dimension] for i in coords)-min(p[axis] for p in coords.values())
    # A scattered or overlapping source still gets the dependency-based layout.
    if (extent(positions,0,'w')>1.02*extent(fallback,0,'w') or
        extent(positions,1,'h')>1.65*extent(fallback,1,'h')):
        return fallback
    return positions


def arrange_groups(rows, groups, compact=False, preview_group=None):
    """Pack meaningful groups first, then connect their actual boundary ports."""
    data = dict((r['id'],r) for r in rows)
    owner = {}
    for gid, members in sorted(groups,key=lambda g:(g[0]!=preview_group,-len(g[1]))):
        if len(members)<2 and gid!=preview_group: continue
        for oid in members:
            if oid in data and oid not in owner: owner[oid] = gid
    uses = defaultdict(set)
    for row in rows:
        for port in row['inputs']:
            for source, output in port['sources']:
                uses[source].add(row['id'])
    # Bring controls omitted from GH1 group membership next to their consuming node.
    for row in rows:
        if row['control'] and len(uses[row['id']])==1:
            target = next(iter(uses[row['id']]))
            if target in owner: owner.setdefault(row['id'],owner[target])
            elif row['id'] not in owner: owner[row['id']]=target
    members = defaultdict(list)
    for row in rows:
        owner.setdefault(row['id'],row['id'])
        members[owner[row['id']]].append(row)
    local, blocks = {}, {}
    for gid, nodes in members.items():
        coords = arrange(nodes,compact)
        x0=min(x for x,y in coords.values()); y0=min(y for x,y in coords.values())
        for row in nodes:
            x,y=coords[row['id']]
            local[row['id']]=(x-x0,y-y0)
        blocks[gid]=dict(id=gid,name=' '.join(r['name'] for r in nodes if not r['control']),
                         type='group',control=False,inputs=[],outputs=[],
                         x=min(r['x'] for r in nodes),y=min(r['y'] for r in nodes),
                         original_right=max(r['x']+r['w'] for r in nodes),
                         w=max(local[r['id']][0]+r['w'] for r in nodes),
                         h=max(local[r['id']][1]+r['h'] for r in nodes))
    for row in sorted(rows,key=lambda r:(r['y'],r['x'],r['id'])):
        dst = blocks[owner[row['id']]]
        for p in row['inputs']:
            edges=[]
            for oid,index in p['sources']:
                if oid not in owner or owner[oid]==dst['id']: continue
                src=blocks[owner[oid]]
                edges.append((src['id'],len(src['outputs'])))
                src['outputs'].append(local[oid][1]+data[oid]['outputs'][index])
            if edges: dst['inputs'].append(dict(name=p['name'],dy=local[row['id']][1]+p['dy'],sources=edges))
    offsets=arrange(list(blocks.values()),compact,block_layout=True)
    if compact:
        offsets=compact_authored_columns(blocks,offsets)
    if preview_group in blocks and not blocks[preview_group]['outputs']:
        preview=blocks[preview_group]
        sources=[source for port in preview['inputs'] for source,index in port['sources']]
        if sources:
            x,y=offsets[preview_group]
            left=max(offsets[source][0]+blocks[source]['w']+64 for source in sources)
            if x<left:
                # Preserve the authored row while keeping the final preview
                # stack downstream of its solver and clear of adjacent groups.
                for right,width in sorted((offsets[i][0]+b['w'],b['w']) for i,b in blocks.items()
                                          if i!=preview_group and offsets[i][1]<y+preview['h']+46
                                          and offsets[i][1]+b['h']+46>y):
                    if left<right+64 and left+preview['w']+64>right-width: left=right+64
                offsets[preview_group]=(left,y)
    return dict((oid,(x+offsets[owner[oid]][0],y+offsets[owner[oid]][1])) for oid,(x,y) in local.items())
