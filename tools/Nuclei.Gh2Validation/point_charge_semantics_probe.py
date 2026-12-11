"""Bounded GH1 Point Charge semantics on an isolated archive copy."""
import clr, json, os, traceback
import System

root=System.Environment.GetEnvironmentVariable('NUCLEI_POINT_SEMANTICS_ROOT')
result={'status':'blocked','scope':'GH1 point charge inputs, field elements and bounded samples'}
doc=None; registered=False
try:
    import Grasshopper
    clr.AddReference('GH_IO')
    from GH_IO.Serialization import GH_Archive
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Types import GH_Point, GH_Number, GH_Box
    from Rhino.Geometry import Point3d, Plane, Interval, Box
    archive=GH_Archive(); doc=GH_Document()
    if not archive.ReadFromFile(os.path.join(root,'13_Vector Fields 2.gh')) or not archive.ExtractObject(doc,'Definition'):
        raise Exception('archive extraction failed')
    doc.Enabled=False
    hits=[o for o in doc.Objects if str(o.GetType().FullName)=='FieldComponents.CreatePointCharge']
    if len(hits)!=1: raise Exception('Point Charge identity ambiguous')
    obj=hits[0]
    for other in list(doc.Objects):
        if not System.Object.ReferenceEquals(other,obj): doc.RemoveObject(other,False)
    ports=list(obj.Params.Input)
    if [str(p.Name) for p in ports]!=['Point','Charge','Decay','Bounds']: raise Exception('unexpected source ports')
    result['input_metadata']=[{'name':str(p.Name),'type':str(p.GetType().FullName),
                               'access':str(p.Access),'optional':bool(p.Optional)} for p in ports]
    for p in ports: p.RemoveAllSources()
    Grasshopper.Instances.DocumentServer.AddDocument(doc); registered=True; doc.Enabled=True
    box=Box(Plane.WorldXY,Interval(-1,1),Interval(-1,1),Interval(-1,1))
    cases=[
        {'name':'unbounded_fractional','points':[(0,0,0)],'charges':[2.0],'decays':[0.5],'bounds':False},
        {'name':'unbounded_negative_decay','points':[(0,0,0)],'charges':[-2.0],'decays':[-1.0],'bounds':False},
        {'name':'two_distinct','points':[(0,0,0),(2,0,0)],'charges':[1.0,-2.0],'decays':[0.0,2.0],'bounds':False},
        {'name':'bounded','points':[(0,0,0)],'charges':[1.0],'decays':[1.0],'bounds':True}]
    result['cases']=[]
    def finite(x):
        v=float(x); return v if v==v and abs(v)!=float('inf') else str(v)
    def vec(v): return [finite(v.X),finite(v.Y),finite(v.Z)]
    def point(v): return [float(v.X),float(v.Y),float(v.Z)]
    def tree_summary(p):
        tree=p.VolatileData
        return {'paths':[str(x) for x in tree.Paths], 'count':int(tree.DataCount),
                'types':[str(x.GetType().FullName) if x is not None else None for x in tree.AllData(True)]}
    for case in cases:
        report={'name':case['name'],'requested':case}; result['cases'].append(report)
        values=[[GH_Point(Point3d(*xyz)) for xyz in case['points']],
                [GH_Number(x) for x in case['charges']], [GH_Number(x) for x in case['decays']],
                [GH_Box(box)] if case['bounds'] else []]
        for port,items in zip(ports,values):
            port.PersistentData.Clear()
            for value in items: port.PersistentData.Append(value)
            port.ExpireSolution(False)
        obj.ExpireSolution(False); doc.NewSolution(False)
        report['resolved']=[tree_summary(p) for p in ports]
        resolved=[list(p.VolatileData.AllData(True)) for p in ports]
        actual_points=[point(x.Value) for x in resolved[0]]
        actual_charge=[float(x.Value) for x in resolved[1]]; actual_decay=[float(x.Value) for x in resolved[2]]
        if actual_points!=[list(x) for x in case['points']] or actual_charge!=case['charges'] or actual_decay!=case['decays']:
            raise Exception('resolved point/charge/decay mismatch in '+case['name'])
        if len(resolved[3])!=(1 if case['bounds'] else 0): raise Exception('resolved bounds count mismatch')
        if case['bounds']:
            actual_box=resolved[3][0].Value
            if not actual_box.Equals(box): raise Exception('resolved bounds mismatch')
        output=obj.Params.Output[0]; report['output_tree']=tree_summary(output)
        fields=list(output.VolatileData.AllData(True)); report['fields']=[]
        if not fields: raise Exception('no GH1 fields in '+case['name'])
        for field in fields:
            data={'type':str(field.GetType().FullName),'elements':[],'samples':[]}; report['fields'].append(data)
            for element in field.Elements:
                item={'type':str(element.GetType().FullName),'limited':bool(element.IsLimited)}
                if hasattr(element,'Location'): item['location']=point(element.Location)
                if hasattr(element,'Charge'): item['charge']=finite(element.Charge)
                if hasattr(element,'Decay'): item['decay']=finite(element.Decay)
                if element.IsLimited: item['limits_corners']=[point(p) for p in element.Limits.GetCorners()]
                data['elements'].append(item)
            for xyz in ((0,0,0),(0.5,0,0),(1,0,0),(1.001,0,0),(2,0,0),(3,0,0),(0,0.5,0)):
                sample=Point3d(*xyz)
                data['samples'].append({'point':list(xyz),'tensor':vec(field.TensorAt(sample))})
    result['status']='observed'
    result['limitations']=['One branch only; tree matching and dynamic connections untested.',
                           'Axis-aligned bound only; rotated bounds and reopened state untested.']
except: result['reason']=traceback.format_exc()
finally:
    try:
        if registered: Grasshopper.Instances.DocumentServer.RemoveDocument(doc)
        if doc is not None: doc.Dispose()
    except: result['cleanup_error']=traceback.format_exc(); result['status']='blocked'
    System.IO.File.WriteAllText(os.path.join(root,'point-semantics-result.json'),json.dumps(result,sort_keys=True,allow_nan=False))
