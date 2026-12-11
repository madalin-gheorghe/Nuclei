"""Paired disposable GH1/GH2 Point Charge -> Merge -> Evaluate sample."""
import clr, json, os, traceback
import System
from System.Reflection import BindingFlags

root=System.Environment.GetEnvironmentVariable('NUCLEI_MERGE_STRENGTH_ROOT')
result={'status':'blocked','scope':'two-charge converted field merge/evaluate vector and strength'}
old=new=None; registered=False
try:
    import Grasshopper
    clr.AddReference('Grasshopper2'); clr.AddReference('GH_IO')
    from GH_IO.Serialization import GH_Archive
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Types import GH_Point, GH_Number
    from Grasshopper2.Doc import DocumentIO, SolutionMode
    from Grasshopper2.Doc.Migration import MigrationLevel
    from Grasshopper2.Interop import IGH_Document
    from System.Threading import CancellationTokenSource
    from Rhino.Geometry import Point3d
    archive=GH_Archive(); old=GH_Document()
    if not archive.ReadFromFile(os.path.join(root,'13_Vector Fields 2.gh')) or not archive.ExtractObject(old,'Definition'):
        raise Exception('archive extraction failed')
    old.Enabled=False
    selected=[]
    for name in ('FieldComponents.CreatePointCharge','FieldComponents.MergeFields','FieldComponents.EvaluateField'):
        hits=[o for o in old.Objects if str(o.GetType().FullName)==name]
        if len(hits)!=1: raise Exception('legacy component ambiguous '+name)
        selected.append(hits[0])
    for obj in list(old.Objects):
        if not any(System.Object.ReferenceEquals(obj,x) for x in selected): old.RemoveObject(obj,False)
    charge,merge,evaluate=selected
    for component in selected:
        for port in component.Params.Input: port.RemoveAllSources()
    def set_gh1(port,items):
        port.PersistentData.Clear()
        for item in items: port.PersistentData.Append(item)
        port.ExpireSolution(False)
    points=[Point3d(-1,0,0),Point3d(1,0,0)]
    set_gh1(charge.Params.Input[0],[GH_Point(p) for p in points])
    set_gh1(charge.Params.Input[1],[GH_Number(1.0),GH_Number(1.0)])
    set_gh1(charge.Params.Input[2],[GH_Number(0.0),GH_Number(0.0)])
    set_gh1(charge.Params.Input[3],[])
    set_gh1(evaluate.Params.Input[1],[GH_Point(Point3d(0,0,0))])
    merge.Params.Input[0].AddSource(charge.Params.Output[0]); evaluate.Params.Input[0].AddSource(merge.Params.Output[0])
    method=clr.GetClrType(DocumentIO).GetMethod('Convert1',BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
    new=method.Invoke(None,System.Array[object]([IGH_Document(old),MigrationLevel.Total]))
    if new is None: raise Exception('conversion failed')
    objs=list(new.Objects.PrimaryAndSecondary)
    def unique(name):
        found=[o for o in objs if str(o.GetType().FullName)==name]
        if len(found)!=1: raise Exception('converted node ambiguous '+name)
        return found[0]
    gh2_charge=unique('FieldPrototypeProbe.PointChargePrototype')
    gh2_merge=unique('MathsComponents.Operators.MassAddition')
    gh2_eval=unique('VectorComponents.Vectors.EvaluateField')
    gh2_inputs=list(gh2_charge.Parameters.Inputs); eval_inputs=list(gh2_eval.Parameters.Inputs)
    if [str(x.Nomen.Name) for x in eval_inputs]!=['Field','Point']: raise Exception('GH2 evaluator port schema changed')
    Grasshopper.Instances.DocumentServer.AddDocument(old); registered=True; old.Enabled=True
    result['cases']=[]; mismatches=[]
    for label,charges in (('cancel',[1.0,1.0]),('mixed',[1.0,-1.0])):
        for xyz in ((0,0,0),(0,1,0)):
            sample=Point3d(*xyz)
            set_gh1(charge.Params.Input[1],[GH_Number(x) for x in charges])
            set_gh1(evaluate.Params.Input[1],[GH_Point(sample)])
            charge.ExpireSolution(False); evaluate.ExpireSolution(False); old.NewSolution(False)
            effective=[list(p.VolatileData.AllData(True)) for p in charge.Params.Input]
            if ([x.Value for x in effective[0]]!=points or [float(x.Value) for x in effective[1]]!=charges or
                [float(x.Value) for x in effective[2]]!=[0.0,0.0] or len(effective[3])!=0):
                raise Exception('GH1 charge inputs differ')
            ep=list(evaluate.Params.Input[1].VolatileData.AllData(True))
            if len(ep)!=1 or ep[0].Value!=sample: raise Exception('GH1 evaluation point differs')
            outputs=[list(p.VolatileData.AllData(True)) for p in evaluate.Params.Output]
            if any(len(x)!=1 for x in outputs): raise Exception('GH1 evaluate output count differs')
            legacy_vector=outputs[0][0].Value; legacy_strength=float(outputs[1][0].Value)
            gh2_inputs[0].Set(System.Array[Point3d](points)); gh2_inputs[1].Set(System.Array[System.Double](charges))
            gh2_inputs[2].Set(System.Array[System.Double]([0.0,0.0])); eval_inputs[1].Set(System.Array[Point3d]([sample]))
            for p in gh2_inputs: p.Expire()
            eval_inputs[1].Expire(); gh2_charge.Expire(); gh2_merge.Expire(); gh2_eval.Expire()
            sol=new.Solution.StartWait(CancellationTokenSource(),SolutionMode.Regular)
            if str(sol.Phase)!='Completed': raise Exception('GH2 solution incomplete')
            eff=[list(p.State.Data.Tree().NonNullPears) for p in gh2_inputs]
            if ([x.Item for x in eff[0]]!=points or [float(x.Item) for x in eff[1]]!=charges or
                [float(x.Item) for x in eff[2]]!=[0.0,0.0] or len(eff[3])!=0): raise Exception('GH2 charge inputs differ')
            eval_point=list(eval_inputs[1].State.Data.Tree().NonNullPears)
            if len(eval_point)!=1 or eval_point[0].Item!=sample: raise Exception('GH2 evaluation point differs')
            gh2_outputs={str(p.Nomen.Name):p.State.Data.Tree() for p in gh2_eval.Parameters.Outputs}
            if set(gh2_outputs)!=set(('Scalar','Vector')): raise Exception('GH2 evaluator output schema changed')
            scalar=list(gh2_outputs['Scalar'].NonNullPears); vector=list(gh2_outputs['Vector'].NonNullPears)
            if len(scalar)!=1 or len(vector)!=1: raise Exception('GH2 evaluator output count differs')
            v=vector[0].Item; strength=float(scalar[0].Item)
            record={'name':label,'charges':charges,'point':list(xyz),
                'gh1_vector':[legacy_vector.X,legacy_vector.Y,legacy_vector.Z], 'gh1_strength':legacy_strength,
                'gh2_vector':[v.X,v.Y,v.Z], 'gh2_scalar':strength,
                'gh1_paths':[str(p) for p in evaluate.Params.Output[0].VolatileData.Paths],
                'gh2_paths':[str(p) for p in gh2_outputs['Vector'].Paths]}
            result['cases'].append(record)
            if legacy_vector!=v or legacy_strength!=strength or record['gh1_paths']!=record['gh2_paths']:
                mismatches.append(label+' '+str(xyz))
    result['mismatches']=mismatches; result['status']='mismatch' if mismatches else 'pass'
    result['limitations']=['Two items on one branch; no bounds, persistence/reopen or full archive coverage.']
except: result['reason']=traceback.format_exc()
finally:
    try:
        if new is not None: new.Close()
        if registered: Grasshopper.Instances.DocumentServer.RemoveDocument(old)
        if old is not None: old.Dispose()
    except: result['cleanup_error']=traceback.format_exc(); result['status']='blocked'
    System.IO.File.WriteAllText(os.path.join(root,'merge-strength-result.json'),json.dumps(result,sort_keys=True,allow_nan=False))
