"""Build a native GH1 cluster in a disposable review copy."""
from Grasshopper.Kernel.Special import GH_Cluster
from GH_IO.Serialization import GH_Archive
import os


def build(c, destination, bounds, ordered_state):
    groups = {'252d2771-d81d-4acc-b2de-f2be86085a25', '982568dc-c2ab-4fd3-ac80-6667072d21c5'}
    members = set()
    for group in c.groups():
        if c.id(group) in groups:
            members.update(c.members(group))
    if not members:
        raise ValueError('Gradient display groups not found')
    objects = c.objects()
    selected = set()
    owners = {c.id(p): c.id(o) for o in objects for p in c.ports(o)[1]}
    consumers = {owners[s] for o in objects for p in c.ports(o)[0] for s in c.sources(p) if s in owners}
    for obj in objects:
        oid = c.id(obj)
        name = c.name(obj).lower()
        move = oid in members and obj not in c.groups()
        if 'preview' in name or 'text tag' in name or (oid not in consumers and not getattr(obj, 'Hidden', True)):
            move = False
        obj.Attributes.Selected = move
        if move: selected.add(oid)
    if not selected: raise ValueError('No display calculations found')
    before = ordered_state(c)
    cluster = GH_Cluster()
    cluster.CreateFromSelection(c.doc, True, True, True)
    cluster.NickName = 'Gradient Display and Labels'
    if not any(c.id(o) == c.id(cluster) for o in c.objects()):
        raise ValueError('Native cluster operation did not insert the cluster')
    inner = cluster.Document('')
    if inner is None: raise ValueError('Native cluster has no internal document')
    after = ordered_state(c)
    for oid in set(before) - selected:
        if before[oid] != after.get(oid):
            old_type, old_ports = before[oid]
            new_type, new_ports = after[oid]
            if old_type != new_type or [p for p, s in old_ports] != [p for p, s in new_ports]:
                raise ValueError('External component or port changed: ' + oid)
            for (_, old), (_, new) in zip(old_ports, new_ports):
                if len(old) != len(new): raise ValueError('Wire count changed: ' + oid)
    c.refresh()
    c.fit(bounds(c))
    archive = GH_Archive()
    if not archive.AppendObject(c.doc, 'Definition') or not archive.WriteToFile(destination, True, False):
        raise IOError('Could not write clustered review copy')
    return c.id(cluster), len(selected), after
