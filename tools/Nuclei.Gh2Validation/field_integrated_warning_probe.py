"""Check integrated migration warning and an independent native GH2 component."""
import os, json, traceback, clr, System
from System.Reflection import BindingFlags
root=os.environ['NUCLEI_FIELD_SERIALIZATION_ROOT']; result={'status':'blocked','scope':'integrated Point Charge warning and native GH2 EvaluateField'}
old=converted=native_doc=loader=reopened=None
try:
    import Grasshopper
    clr.AddReference('Grasshopper2'); clr.AddReference('GH_IO')
    from GH_IO.Serialization import GH_Archive
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Types import GH_Point, GH_Number
    from Grasshopper2.Doc import Document, DocumentIO, FileContents, BackupMethod, SolutionMode
    from Grasshopper2.Doc.Migration import MigrationLevel
    from Grasshopper2.Interop import IGH_Document
    from Grasshopper2.Types.Fields import Field
    from Grasshopper2.Types.Fields.Standard import PointChargeField
    from Grasshopper2.Types.Functions import Function
    from Rhino.Geometry import Point3d
    from Eto.Drawing import PointF
    from System.Threading import CancellationTokenSource
    archive=GH_Archive(); old=GH_Document()
    if not archive.ReadFromFile(os.path.join(root,'13_Vector Fields 2.gh')) or not archive.ExtractObject(old,'Definition'): raise Exception('source extraction failed')
    old.Enabled=False; hits=[o for o in old.Objects if str(o.GetType().FullName)=='FieldComponents.CreatePointCharge']
    if len(hits)!=1: raise Exception('GH1 charge ambiguous')
    charge=hits[0]
    for obj in list(old.Objects):
        if not System.Object.ReferenceEquals(obj,charge): old.RemoveObject(obj,False)
    for port in charge.Params.Input: port.RemoveAllSources(); port.PersistentData.Clear()
    for port,value in zip(charge.Params.Input,(GH_Point(Point3d(0,0,0)),GH_Number(2),GH_Number(1))): port.PersistentData.Append(value)
    method=clr.GetClrType(DocumentIO).GetMethod('Convert1',BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
    converted=method.Invoke(None,System.Array[object]([IGH_Document(old),MigrationLevel.Total]))
    if converted is None: raise Exception('conversion failed')
    hits=[o for o in converted.Objects.PrimaryAndSecondary if str(o.GetType().FullName)=='Nuclei4.GH2.Gh2LegacyPointCharge']
    if len(hits)!=1: raise Exception('integrated component missing or ambiguous')
    component=hits[0]; cid=str(component.InstanceId)
    def check_component(doc,obj,label):
        solution=doc.Solution.StartWait(CancellationTokenSource(),SolutionMode.Regular)
        if str(solution.Phase)!='Completed': raise Exception(label+' solution incomplete')
        data=obj.State.Data; messages=[] if data is None else [{'level':str(m.Level),'text':str(m.Text),'info':str(m.Info)} for m in data.Messages]
        fault=obj.State.FaultException; inputs=list(obj.Parameters.Inputs)
        effective=[list(p.State.Data.Tree().NonNullPears) for p in inputs[:3]]
        if any(len(x)!=1 for x in effective): raise Exception(label+' effective inputs absent')
        if effective[0][0].Item!=Point3d(0,0,0) or float(effective[1][0].Item)!=2 or float(effective[2][0].Item)!=1: raise Exception(label+' effective input mismatch')
        tree=list(obj.Parameters.Outputs)[0].State.Data.Tree(); values=list(tree.NonNullPears)
        record={'phase':str(solution.Phase),'fault':None if fault is None else str(fault),'messages':messages,
                'output_count':len(values),'output_types':[str(x.Item.GetType().FullName) for x in values]}
        if fault is not None or len(values)!=1 or record['output_types']!=['Nuclei4.GH2.Gh2LegacyPointField']: raise Exception(label+' field output failed')
        if not any('Merged field strength may differ' in x['text'] and 'warning' in x['level'].lower() for x in messages): raise Exception(label+' compatibility warning not observed')
        return record
    result['converted']=check_component(converted,component,'converted')
    path=os.path.join(root,'integrated-warning.ghz')
    if not DocumentIO(converted,False,False,True,False).SaveCopy(path,FileContents.Small,getattr(BackupMethod,'None'),None): raise Exception('save failed')
    converted.Close(); converted=None; prior=list(Document.AllDocuments); loader=Document.NewInertDocument()
    if not DocumentIO(loader,False,False,True,False).Open(path,System.Array[Document]([]),None): raise Exception('reopen failed')
    found=[d for d in Document.AllDocuments if not any(System.Object.ReferenceEquals(d,x) for x in prior) and d.File is not None and str(d.File.Path)==path]
    if len(found)!=1: raise Exception('reopened document ambiguous')
    reopened=found[0]; hits=[o for o in reopened.Objects.PrimaryAndSecondary if str(o.InstanceId)==cid and str(o.GetType().FullName)=='Nuclei4.GH2.Gh2LegacyPointCharge']
    if len(hits)!=1: raise Exception('reopened component ambiguous')
    result['reopened']=check_component(reopened,hits[0],'reopened')
    native_doc=Document.NewInertDocument(); assembly=next(a for a in System.AppDomain.CurrentDomain.GetAssemblies() if a.GetType('VectorComponents.Vectors.EvaluateField') is not None)
    native=System.Activator.CreateInstance(assembly.GetType('VectorComponents.Vectors.EvaluateField'))
    if not native_doc.Objects.Add(native,PointF(100,100)): raise Exception('native EvaluateField add failed')
    inputs=list(native.Parameters.Inputs)
    if [str(x.Nomen.Name) for x in inputs]!=['Field','Point']: raise Exception('native inputs differ')
    field=PointChargeField(System.Array[Point3d]([Point3d(0,0,0)]),System.Array[System.Double]([1]),Function.op_Implicit(System.Double(1)))
    inputs[0].Set(System.Array[Field]([field])); inputs[1].Set(System.Array[Point3d]([Point3d(0.5,0,0)]))
    solution=native_doc.Solution.StartWait(CancellationTokenSource(),SolutionMode.Regular)
    if str(solution.Phase)!='Completed' or native.State.FaultException is not None: raise Exception('native EvaluateField failed')
    for p in inputs:
        if len(list(p.State.Data.Tree().NonNullPears))!=1: raise Exception('native resolved input missing')
    if not System.Object.ReferenceEquals(list(inputs[0].State.Data.Tree().NonNullPears)[0].Item,field) or list(inputs[1].State.Data.Tree().NonNullPears)[0].Item!=Point3d(0.5,0,0): raise Exception('native effective inputs differ')
    outputs=list(native.Parameters.Outputs); trees=[list(p.State.Data.Tree().NonNullPears) for p in outputs]
    result['native_control']={'type':str(native.GetType().FullName),'phase':str(solution.Phase),'output_counts':[len(x) for x in trees],
                              'output_types':[[str(x.Item.GetType().FullName) for x in t] for t in trees]}
    if not trees or any(len(x)!=1 for x in trees): raise Exception('native outputs empty')
    result['status']='pass'; result['limitations']=['Reduced component and one native evaluation only; full 13 preview and all native GH2 behavior untested.']
except: result['reason']=traceback.format_exc()
finally:
    try:
        if native_doc is not None: native_doc.Close()
        if reopened is not None: reopened.Close()
        if loader is not None: loader.Close()
        if converted is not None: converted.Close()
        if old is not None: old.Dispose()
    except: result['status']='blocked'; result['cleanup_error']=traceback.format_exc()
    System.IO.File.WriteAllText(os.path.join(root,'field-integrated-warning-result.json'),json.dumps(result,sort_keys=True,allow_nan=False))
