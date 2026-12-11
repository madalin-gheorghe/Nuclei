"""Direct custom Field persistence diagnostic for a disposable plugin."""
import clr, json, os, traceback
import System
from System.Reflection import BindingFlags

root=System.Environment.GetEnvironmentVariable('NUCLEI_FIELD_SERIALIZATION_ROOT')
result={'status':'blocked','scope':'direct custom field duplicate and FieldParameter GHZ persistence'}
doc=loader=reopened=None
try:
    clr.AddReference('Grasshopper2'); clr.AddReference('GrasshopperIO')
    from Grasshopper2.Doc import Document, DocumentIO, FileContents, BackupMethod
    from Grasshopper2.Parameters.Standard import FieldParameter
    from Grasshopper2.Types.Fields import Field
    from GrasshopperIO import IO, IReader, IWriter, Name
    from GrasshopperIO.DataBase import Node
    from Rhino.Geometry import Point3d, Vector3d, Plane, Interval, Box
    from Eto.Drawing import PointF
    assembly=next(a for a in System.AppDomain.CurrentDomain.GetAssemblies() if a.GetName().Name=='Nuclei4.GH2')
    field_type=assembly.GetType('Nuclei4.GH2.Gh2LegacyPointField')
    field_id=System.Guid('899bbff2-e96d-4323-bcb0-cf320da8a9de')
    resolved=IO.ResolveType(field_id)
    result['resolved_type']=None if resolved is None else str(resolved.FullName)
    if resolved is None or resolved!=field_type: raise Exception('field IoId is not registered to integrated type')
    result['validation']=str(IO.ValidateIStorable(field_type))
    if not result['validation'].startswith('(True,'): raise Exception('integrated field is not valid IStorable')
    component_type=assembly.GetType('Nuclei4.GH2.Gh2LegacyPointCharge',True)
    component_resolved=IO.ResolveType(System.Guid('e205fe77-7bf7-4d17-9cb8-4dc99c3b9884'))
    result['resolved_component']=None if component_resolved is None else str(component_resolved.FullName)
    if component_resolved!=component_type: raise Exception('component IoId resolves to another type or is absent')
    # Native GH2 field remains independently constructible and evaluable.
    from Grasshopper2.Types.Fields.Standard import PointChargeField
    from Grasshopper2.Types.Functions import Function
    native=PointChargeField(System.Array[Point3d]([Point3d(0,0,0)]),System.Array[System.Double]([1.0]),Function.op_Implicit(System.Double(1.0)))
    v=native.VectorAt(Point3d(0.5,0,0)); scalar=float(native.ScalarAt(Point3d(0.5,0,0)))
    result['native_control']={'type':str(native.GetType().FullName),'vector':[float(v.X),float(v.Y),float(v.Z)],'scalar':scalar}
    if abs(v.X-1.0)>1e-12 or abs(v.Y)>1e-12 or abs(v.Z)>1e-12 or abs(scalar-1.0)>1e-12: raise Exception('native field control differs from prior host observation')
    # Unbounded and oriented-box cases include signed and fractional values.
    rotated=Box(Plane(Point3d(2,3,0),Vector3d(0,1,0),Vector3d(-1,0,0)),Interval(-1,1),Interval(-2,2),Interval(-1,1))
    cases=[('unbounded',Point3d(0,0,0),-2.0,0.5,None),('rotated',Point3d(2,3,0),1.0,-1.0,rotated)]
    duplicate_method=next(m for m in clr.GetClrType(IO).GetMethods(BindingFlags.Static | BindingFlags.Public)
        if m.Name=='Duplicate' and not m.IsGenericMethod and len(m.GetParameters())==1)
    constructor=field_type.GetConstructor(System.Array[System.Type]([clr.GetClrType(IReader)]))
    if constructor is None: raise Exception('field IReader constructor missing')
    result['cases']=[]
    def vectors(field):
        output=[]
        for p in (Point3d(0,0,0),Point3d(2,3,0),Point3d(2,3.5,0),Point3d(2,4,0),Point3d(2,4.001,0),Point3d(4,3,0)):
            v=field.VectorAt(p); output.append({'point':[p.X,p.Y,p.Z],'vector':[v.X,v.Y,v.Z],'scalar':float(field.ScalarAt(p))})
        return output
    for label,point,charge,decay,bounds in cases:
        instance=System.Activator.CreateInstance(field_type,System.Array[object]([point,System.Double(charge),System.Double(decay),bounds]))
        expected=vectors(instance); clone=duplicate_method.Invoke(None,System.Array[object]([instance]))
        if clone is None or clone.GetType()!=field_type or vectors(clone)!=expected: raise Exception(label+' IO.Duplicate mismatch')
        doc=Document.NewInertDocument(); parameter=FieldParameter()
        if not doc.Objects.Add(parameter,PointF(100,100)): raise Exception('adding FieldParameter failed')
        parameter.Set(System.Array[Field]([instance])); parameter_id=str(parameter.InstanceId)
        path=os.path.join(root,label+'-field.ghz')
        if not DocumentIO(doc,False,False,True,False).SaveCopy(path,FileContents.Small,getattr(BackupMethod,'None'),None):
            raise Exception(label+' SaveCopy failed')
        doc.Close(); doc=None; prior=list(Document.AllDocuments); loader=Document.NewInertDocument()
        if not DocumentIO(loader,False,False,True,False).Open(path,System.Array[Document]([]),None): raise Exception(label+' reopen failed')
        docs=[d for d in Document.AllDocuments if not any(System.Object.ReferenceEquals(d,x) for x in prior)
              and d.File is not None and str(d.File.Path)==path]
        if len(docs)!=1: raise Exception(label+' reopened document ambiguous')
        reopened=docs[0]; matches=[o for o in reopened.Objects.PrimaryAndSecondary if str(o.InstanceId)==parameter_id]
        if len(matches)!=1: raise Exception(label+' reopened parameter missing')
        pears=list(matches[0].PersistentDataWeak.NonNullPears)
        if len(pears)!=1 or pears[0].Item.GetType()!=field_type: raise Exception(label+' field persistence type/count mismatch')
        actual=vectors(pears[0].Item)
        if actual!=expected: raise Exception(label+' field GHZ samples mismatch')
        result['cases'].append({'name':label,'duplicate_match':True,'reopen_match':True,'samples':actual})
        reopened.Close(); reopened=None; loader.Close(); loader=None
    # Construct reader nodes with an unsupported version and truncated point.
    writer_type=clr.GetClrType(IWriter)
    def write(node,name,method_name,value):
        m=next(x for x in writer_type.GetMethods() if x.Name==method_name and len(x.GetParameters())==2)
        m.Invoke(node,System.Array[object]([Name(name),value]))
    result['negative_controls']=[]
    for label,version,point in (('unknown_version',2,[0.0,0.0,0.0]),('truncated_point',1,[0.0,0.0])):
        node=Node.Create(Name('field'))
        write(node,'Version','Integer32',System.Int32(version)); write(node,'Point','Number64Array',System.Array[System.Double](point))
        write(node,'Charge','Number64',System.Double(1)); write(node,'Decay','Number64',System.Double(1)); write(node,'HasBounds','Boolean',System.Boolean(False))
        rejected=False; detail=None
        try: constructor.Invoke(System.Array[object]([node]))
        except System.Reflection.TargetInvocationException as error:
            inner=error.InnerException
            rejected=inner is not None and inner.GetType().FullName=='System.InvalidOperationException'
            detail=None if inner is None else str(inner.Message)
        result['negative_controls'].append({'name':label,'rejected':rejected,'detail':detail})
        if not rejected: raise Exception(label+' was not rejected')
    result['status']='pass'
    result['limitations']=['Two fields and sampled vectors only; concurrent access and arbitrary invalid box states are untested.',
                           'GH1 assembly remains a runtime dependency.']
except: result['reason']=traceback.format_exc()
finally:
    try:
        if reopened is not None: reopened.Close()
        if loader is not None: loader.Close()
        if doc is not None: doc.Close()
    except: result['cleanup_error']=traceback.format_exc(); result['status']='blocked'
    System.IO.File.WriteAllText(os.path.join(root,'field-integrated-serialization-result.json'),json.dumps(result,sort_keys=True,allow_nan=False))
