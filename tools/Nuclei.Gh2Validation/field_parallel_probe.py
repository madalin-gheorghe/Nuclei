"""Concurrent field evaluation against a sequential reference, in Rhino."""
import clr, json, os, traceback
import System
from System.Reflection import BindingFlags

root=System.Environment.GetEnvironmentVariable('NUCLEI_FIELD_PARALLEL_ROOT')
result={'status':'blocked','scope':'bounded parallel field evaluation versus sequential reference'}
doc=None
try:
    clr.AddReference('Grasshopper2')
    from Grasshopper2.Doc import Document
    from Grasshopper2.Parameters.Standard import FieldParameter
    from Grasshopper2.Types.Fields import Field
    from Rhino.Geometry import Point3d,Vector3d,Plane,Interval,Box
    from Eto.Drawing import PointF
    assembly=next(a for a in System.AppDomain.CurrentDomain.GetAssemblies() if a.GetName().Name=='FieldPrototypeProbe')
    field_type=assembly.GetType('FieldPrototypeProbe.LegacyPointField')
    helper=assembly.GetType('FieldPrototypeProbe.ParallelEvaluationProbe')
    if field_type is None or helper is None: raise Exception('instrumented field plugin not loaded')
    run=helper.GetMethod('Run',BindingFlags.Public | BindingFlags.Static)
    if run is None: raise Exception('parallel helper missing')
    rotated=Box(Plane(Point3d(0,0,0),Vector3d(0,1,0),Vector3d(-1,0,0)),Interval(-1,1),Interval(-2,2),Interval(-1,1))
    cases=[('unbounded',None),('rotated_bounded',rotated)]; result['cases']=[]
    for label,bounds in cases:
        field=System.Activator.CreateInstance(field_type,System.Array[object]([Point3d(0,0,0),System.Double(-2),System.Double(0.5),bounds]))
        doc=Document.NewInertDocument(); parameter=FieldParameter()
        if not doc.Objects.Add(parameter,PointF(100,100)): raise Exception('FieldParameter add failed')
        parameter.Set(System.Array[Field]([field])); stored=list(parameter.PersistentDataWeak.NonNullPears)
        if len(stored)!=1 or not System.Object.ReferenceEquals(stored[0].Item,field): raise Exception('field ownership fixture mismatch')
        entry={'name':label}; result['cases'].append(entry)
        entry['while_open']=json.loads(str(run.Invoke(None,System.Array[object]([field]))))
        doc.Close(); doc=None
        entry['after_close']=json.loads(str(run.Invoke(None,System.Array[object]([field]))))
        for phase in ('while_open','after_close'):
            data=entry[phase]
            if data['threads']<2: raise Exception(label+' '+phase+' did not exercise multiple threads')
            if data['exceptions'] or data['mismatches']: raise Exception(label+' '+phase+' parallel mismatch or exception')
    result['status']='pass'
    result['limitations']=['Field is retained deliberately and sampled after close; close was not concurrent with active workers.',
        'This tests same-field parallel reads in isolation, not cancellation, GPU work, plugin unload or every host scheduler.',
        'Instrumented plugin adds a test helper and is not the release candidate.']
except: result['reason']=traceback.format_exc()
finally:
    try:
        if doc is not None: doc.Close()
    except: result['cleanup_error']=traceback.format_exc(); result['status']='blocked'
    System.IO.File.WriteAllText(os.path.join(root,'field-parallel-result.json'),json.dumps(result,sort_keys=True))
