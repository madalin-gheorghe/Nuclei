"""Snap workflow wires using measured port offsets and the existing branch layout."""
from collections import defaultdict


def workflow_edges(rows):
    data = {r['id']:r for r in rows}
    for r in rows:
        kind = (r['type']+' '+r['name']).lower()
        solver = 'solver' in kind and 'iteration' not in kind and 'setting' not in kind
        if not (solver or ('preview' in kind and 'setting' not in kind)): continue
        for port in r['inputs']:
            for source,index in port['sources']:
                if source in data and not data[source]['control']:
                    yield source,r['id'],data[source]['outputs'][index]-port['dy'],('solver' if solver else 'preview')


def measurements(rows):
    y = {r['id']:r['y'] for r in rows}
    return [dict(source=a,target=b,kind=k,delta=round(y[a]-y[b]+offset,3))
            for a,b,offset,k in workflow_edges(rows)]


def align_upper_solver(rows, initial):
    """Keep the original workflow rows and lower each solver to its nearest incoming branch."""
    data = {row['id']: row for row in rows}
    positions = dict(initial)
    edges = list(workflow_edges(rows))
    solvers = {target for _, target, _, kind in edges if kind == 'solver'}
    uses = defaultdict(set)
    for row in rows:
        for port in row['inputs']:
            for source, _ in port['sources']:
                uses[source].add(row['id'])

    def move_with_controls(target, dy):
        controls = [i for i in data if data[i]['control'] and uses[i] == {target}]
        moving = {target} | set(controls)
        for i in moving:
            x, y = positions[i]
            for other in data:
                if other in moving:
                    continue
                ox, oy = positions[other]
                if (x < ox + data[other]['w'] and ox < x + data[i]['w'] and
                        y + dy < oy + data[other]['h'] + 6 and oy < y + dy + data[i]['h'] + 6):
                    return
        for i in moving:
            x, y = positions[i]
            positions[i] = (x, y + dy)

    for solver in sorted(solvers):
        # A straight wire must clear the components between its two ports.
        gaps = []
        sx, sy = positions[solver]
        for port in data[solver]['inputs']:
            for source, index in port['sources']:
                if source not in data or data[source]['control']:
                    continue
                x, y = positions[source]
                outlet = y + data[source]['outputs'][index]
                if any(x + data[source]['w'] < ox + data[i]['w'] and ox < sx and
                       oy < outlet < oy + data[i]['h'] for i, (ox, oy) in positions.items()
                       if i not in (source, solver)):
                    continue
                gaps.append(outlet - sy - port['dy'])
        if gaps:
            nearest = min(gaps, key=abs)
            if abs(nearest) <= 1.5 * data[solver]['h']:
                move_with_controls(solver, nearest)
        # Follow the existing top preview row. Lower branches and their expanded
        # value lists retain their authored spacing and order.
        previews = [(b, offset) for a, b, offset, kind in edges if a == solver and kind == 'preview']
        if previews:
            target, offset = min(previews, key=lambda pair: positions[pair[0]][1])
            gap = positions[solver][1] + offset - positions[target][1]
            if abs(gap) <= 1.5 * data[solver]['h']:
                move_with_controls(target, gap)
    return positions
