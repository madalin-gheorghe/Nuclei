"""Disposable reduced example-13 field chain. Run inside the staged Rhino host."""
import clr, json, os, traceback
import System
from System.Reflection import BindingFlags

root = System.Environment.GetEnvironmentVariable('NUCLEI_FIELD_FALLOFF_ROOT')
result = {'status':'blocked', 'scope':'reduced example-13 field chain; diagnostic only'}
old = new = native_doc = None
registered = False
try:
    import Grasshopper
    clr.AddReference('Grasshopper2'); clr.AddReference('GH_IO')
    from GH_IO.Serialization import GH_Archive
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Types import GH_Point, GH_Number
    from Grasshopper2.Doc import DocumentIO, SolutionMode, CallStack
    from Grasshopper2.Doc.Migration import MigrationLevel
    from Grasshopper2.Interop import IGH_Document
    from System.Threading import CancellationTokenSource
    from Rhino.Geometry import Point3d
    archive=GH_Archive(); old=GH_Document()
    if not archive.ReadFromFile(os.path.join(root,'13_Vector Fields 2.gh')) or not archive.ExtractObject(old,'Definition'):
        raise Exception('disposable archive extraction failed')
    old.Enabled=False
    wanted=('FieldComponents.CreatePointCharge','FieldComponents.MergeFields','FieldComponents.EvaluateField')
    selected=[]
    for typename in wanted:
        hits=[o for o in old.Objects if str(o.GetType().FullName)==typename]
        if len(hits)!=1: raise Exception('expected exactly one '+typename)
        selected.append(hits[0])
    for obj in list(old.Objects):
        if not any(System.Object.ReferenceEquals(obj, x) for x in selected): old.RemoveObject(obj,False)
    charge,merge,evaluate=selected
    for obj in selected:
        for port in obj.Params.Input: port.RemoveAllSources()
    def set_value(port,value):
        port.PersistentData.Clear(); port.PersistentData.Append(value)
    set_value(charge.Params.Input[0],GH_Point(Point3d(0,0,0)))
    set_value(charge.Params.Input[1],GH_Number(1.0)); set_value(charge.Params.Input[2],GH_Number(1.0))
    set_value(evaluate.Params.Input[1],GH_Point(Point3d(1,0,0)))
    merge.Params.Input[0].AddSource(charge.Params.Output[0]); evaluate.Params.Input[0].AddSource(merge.Params.Output[0])
    flags=BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic
    method=clr.GetClrType(DocumentIO).GetMethod('Convert1',flags)
    new=method.Invoke(None,System.Array[object]([IGH_Document(old),MigrationLevel.Total]))
    if new is None: raise Exception('conversion failed')
    Grasshopper.Instances.DocumentServer.AddDocument(old); registered=True
    old.Enabled=True; old.NewSolution(True)
    def gh1_port(port):
        t=port.VolatileData
        return {'name':str(port.Name),'count':int(t.DataCount),'paths':[str(p) for p in t.Paths],
                'sample_types':[str(x.GetType().FullName) if x is not None else None for x in list(t.AllData(True))[:5]]}
    result['gh1']=[{'type':str(obj.GetType().FullName),'inputs':[gh1_port(x) for x in obj.Params.Input],
                    'outputs':[gh1_port(x) for x in obj.Params.Output]} for obj in selected]
    # This tests the public GH1 data conversion separately from the live GH2
    # interop component; it does not assert that the host executes this path.
    try:
        from Grasshopper2.Interop import IGH_Component, Grasshopper1
        wrapper=IGH_Component(charge)
        volatile=Grasshopper1.Instance.ParameterVolatileData(wrapper.Output(0))
        conversion={'volatile_type':None if volatile is None else str(volatile.GetType().FullName),
                    'method':'Grasshopper1.Instance.ParameterVolatileData',
                    'scope':'returned GH2 tree; intermediate interop dictionary is not exposed here'}
        result['direct_gh1_interop_conversion']=conversion
        if volatile is None: raise Exception('ParameterVolatileData returned null')
        for property_name in ('Type','TypeFlavour'):
            try: conversion['tree_'+property_name]=str(getattr(volatile,property_name))
            except: conversion['tree_'+property_name+'_error']=traceback.format_exc()
        paths=list(volatile.Paths); twigs=list(volatile.Twigs)
        if len(paths)!=len(twigs): raise Exception('converted tree path/twig counts differ')
        conversion['converted_branches']=[[str(path),int(twig.ItemCount)] for path,twig in zip(paths,twigs)]
        conversion['converted_sample_types']=[str(p.Item.GetType().FullName) for p in list(volatile.NonNullPears)[:5] if p is not None and p.Item is not None]
    except:
        result.setdefault('direct_gh1_interop_conversion',{})['error']=traceback.format_exc()
    solution=new.Solution.StartWait(CancellationTokenSource(),SolutionMode.Regular)
    result['gh2_phase']=str(solution.Phase)
    if result['gh2_phase']!='Completed': raise Exception('GH2 solution did not complete')
    objects=list(new.Objects.PrimaryAndSecondary)
    point=[o for o in objects if str(o.GetType().FullName)=='Grasshopper2.Components.Standard.GH1InteropComponent' and all(n in [str(p.Nomen.Name) for p in o.Parameters.Inputs] for n in ('Point','Charge','Decay'))]
    mass=[o for o in objects if str(o.GetType().FullName)=='MathsComponents.Operators.MassAddition']
    ev=[o for o in objects if str(o.GetType().FullName)=='VectorComponents.Vectors.EvaluateField']
    if any(len(x)!=1 for x in (point,mass,ev)): raise Exception('converted field nodes ambiguous')
    stack=clr.GetClrType(CallStack).GetProperty('Empty',flags).GetValue(None)
    def scalar_value(value):
        if value is None: return None
        def safe(x):
            v=float(x)
            return v if v==v and abs(v)!=float('inf') else str(v)
        if isinstance(value,(int,float)): return {'type':type(value).__name__,'value':safe(value)}
        t=str(value.GetType().FullName)
        if t=='Rhino.Geometry.Point3d': return {'type':t,'value':[safe(value.X),safe(value.Y),safe(value.Z)]}
        if t=='Rhino.Geometry.Vector3d': return {'type':t,'value':[safe(value.X),safe(value.Y),safe(value.Z)]}
        if t in ('System.Double','System.Single','System.Int32','System.Int64'):
            return {'type':t,'value':safe(value)}
        return {'type':t,'unsupported':True}
    def tree_record(tree):
        paths=list(tree.Paths); twigs=list(tree.Twigs)
        if len(paths)!=len(twigs): raise Exception('tree path/twig counts differ')
        return {'branches':[[str(path),int(twig.ItemCount)] for path,twig in zip(paths,twigs)],
                'sample_types':[str(p.Item.GetType().FullName) for p in list(tree.NonNullPears)[:5] if p is not None and p.Item is not None],
                'sample_values':[scalar_value(p.Item) for p in list(tree.NonNullPears)[:5] if p is not None and p.Item is not None]}
    records=[]
    def solution_info(obj):
        captured={}
        try:
            data=obj.State.Data
            captured['data_present']=data is not None
            if data is not None:
                try: captured['messages']=[str(x) for x in data.Messages]
                except: captured['messages_error']=traceback.format_exc()
        except: captured['data_error']=traceback.format_exc()
        return captured
    for node in (point[0],mass[0],ev[0]):
        item={'type':str(node.GetType().FullName),'phase':str(node.State.Phase),'fault':str(node.State.FaultException),'inputs':[],'outputs':[]}
        if node is point[0]:
            item['solution_info']=solution_info(node)
            for output in node.Parameters.Outputs:
                entry={'name':str(output.Nomen.Name),'id':str(output.InstanceId)}
                entry['parameter_type']=str(output.GetType().FullName)
                entry['solution_info']=solution_info(output)
                for property_name in ('Type','TypeFlavour','Access'):
                    try: entry[property_name]=str(getattr(output,property_name))
                    except: entry[property_name+'_error']=traceback.format_exc()
                try:
                    data=output.State.Data
                    tree=None if data is None else data.Tree()
                    entry['effective']=None if tree is None else tree_record(tree)
                    if tree is not None:
                        entry['tree_type']=str(tree.Type); entry['tree_type_flavour']=str(tree.TypeFlavour)
                except: entry['effective_error']=traceback.format_exc()
                item['outputs'].append(entry)
        for port in node.Parameters.Inputs:
            sources=list(port.Inputs)
            entry={'name':str(port.Nomen.Name),'source_ids':[str(x) for x in sources]}
            if node is point[0]:
                try:
                    persistent=port.PersistentDataWeak
                    entry['persistent']=None if persistent is None else tree_record(persistent)
                except: entry['persistent_error']=traceback.format_exc()
                try:
                    data=port.State.Data
                    effective=None if data is None else data.Tree()
                    entry['effective']=None if effective is None else tree_record(effective)
                except: entry['effective_error']=traceback.format_exc()
            if sources:
                method=port.GetType().GetMethod('GetAllSourceTrees',BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                trees=method.Invoke(port,System.Array[object]([solution,stack,System.Array[System.Guid](sources)]))
                entry['trees']=[tree_record(tree) for tree in trees if tree is not None]
            item['inputs'].append(entry)
        records.append(item)
    result['gh2']=records
    expected={'Point':[0.0,0.0,0.0],'Charge':1.0,'Decay':1.0}
    match=set(item['name'] for item in records[0]['inputs'] if item['name'] in expected)==set(expected)
    for item in records[0]['inputs']:
        if item['name'] not in expected: continue
        tree=item.get('effective'); samples=[] if tree is None else tree['sample_values']
        if len(samples)!=1 or samples[0].get('value')!=expected[item['name']] or sum(x[1] for x in tree['branches'])!=1:
            match=False
    result['input_match_status']='matched' if match else 'unverified_or_mismatch'
    try:
        helper=os.path.join(os.path.dirname(root),'field-interop-diagnostic.py')
        namespace={'__name__':'field_interop_probe'}
        exec(compile(System.IO.File.ReadAllText(helper),helper,'exec'),namespace)
        result['hosted_output_diagnostic']=namespace['inspect_point_charge'](new,solution)
    except: result['hosted_output_diagnostic_error']=traceback.format_exc()
    # This capture is incomplete until effective values can be verified; never
    # treat an empty receiver as a field-conversion defect on its own.
    # Exploratory native field uses a constant falloff; it is not assumed to
    # represent GH1 Decay. Compare observed values only.
    result['field_matrix'] = []
    try:
        from Grasshopper2.Types.Fields import Field
        from Grasshopper2.Types.Fields.Standard import PointChargeField
        from Grasshopper2.Types.Functions import Function
        from Grasshopper2.Types.Functions.Standard import LinearFunction
        from Grasshopper2.Doc import Document
        from Eto.Drawing import PointF
        native_doc=Document.NewInertDocument()
        assembly=next(a for a in System.AppDomain.CurrentDomain.GetAssemblies() if a.GetType('VectorComponents.Vectors.EvaluateField') is not None)
        native_eval=System.Activator.CreateInstance(assembly.GetType('VectorComponents.Vectors.EvaluateField'))
        if not native_doc.Objects.Add(native_eval,PointF(100,100)): raise Exception('adding GH2 EvaluateField failed')
        native_inputs=list(native_eval.Parameters.Inputs)
        if [str(x.Nomen.Name) for x in native_inputs] != ['Field','Point']: raise Exception('native EvaluateField inputs differ')
        one=Function.op_Implicit(System.Double(1.0)); x=LinearFunction(1.0,0.0)
        function_type=clr.GetClrType(Function)
        divide=function_type.GetMethod('op_Division',BindingFlags.Static | BindingFlags.Public)
        multiply=function_type.GetMethod('op_Multiply',BindingFlags.Static | BindingFlags.Public)
        if divide is None or multiply is None: raise Exception('native Function arithmetic methods unavailable')
        samples=[Point3d(0.5,0,0),Point3d(1,0,0),Point3d(2,0,0),Point3d(3,0,0),Point3d(0,1,0),Point3d(0,0,0)]
        def number(x):
            value=float(x)
            return value if value == value and abs(value) != float('inf') else str(value)
        def verify_number_input(port, expected):
            items=list(port.VolatileData.AllData(True))
            if len(items)!=1 or float(items[0].Value)!=expected:
                raise Exception('stale or unexpected GH1 input '+str(port.Name))
            return float(items[0].Value)
        def verify_point_input(port, expected):
            items=list(port.VolatileData.AllData(True))
            if len(items)!=1: raise Exception('unexpected GH1 point count')
            value=items[0].Value
            coords=[float(value.X),float(value.Y),float(value.Z)]
            if coords!=[float(expected.X),float(expected.Y),float(expected.Z)]:
                raise Exception('stale GH1 evaluation point')
            return coords
        for strength in (1.0,-1.0,0.0):
            for decay in (0.0,1.0,2.0):
                denominator=x if decay==1 else multiply.Invoke(None,System.Array[object]([x,x])) if decay==2 else None
                falloff=one if decay==0 else divide.Invoke(None,System.Array[object]([one,denominator]))
                entry={'charge':strength,'decay':decay,'native_falloff':'1 / r^'+str(decay),'samples':[],
                       'falloff_samples':[[r,number(falloff.Y(r))] for r in (0.5,1.0,2.0,3.0)]}
                for r,y in entry['falloff_samples']:
                    if not isinstance(y,(int,float)) or abs(y-r**(-decay))>1e-12: raise Exception('native falloff mismatch')
                result['field_matrix'].append(entry)
                set_value(charge.Params.Input[1],GH_Number(strength)); set_value(charge.Params.Input[2],GH_Number(decay))
                charge.Params.Input[1].ExpireSolution(False); charge.Params.Input[2].ExpireSolution(False)
                charge.ExpireSolution(False); old.NewSolution(False)
                entry['effective_charge']=verify_number_input(charge.Params.Input[1],strength)
                entry['effective_decay']=verify_number_input(charge.Params.Input[2],decay)
                entry['effective_point']=verify_point_input(charge.Params.Input[0],Point3d(0,0,0))
                items=list(charge.Params.Output[0].VolatileData.AllData(True))
                if len(items)!=1: raise Exception('expected exactly one GH1 field')
                field=items[0]
                native=PointChargeField(System.Array[Point3d]([Point3d(0,0,0)]),System.Array[System.Double]([strength]),falloff)
                for point_sample in samples:
                    sample={'point':[point_sample.X,point_sample.Y,point_sample.Z]}
                    entry['samples'].append(sample)
                    try:
                        v=field.TensorAt(point_sample); sample['gh1_vector']=[number(v.X),number(v.Y),number(v.Z)]
                        set_value(evaluate.Params.Input[1],GH_Point(point_sample)); evaluate.Params.Input[1].ExpireSolution(False)
                        evaluate.ExpireSolution(False); old.NewSolution(False)
                        sample['effective_gh1_evaluate_point']=verify_point_input(evaluate.Params.Input[1],point_sample)
                        tensor=list(evaluate.Params.Output[0].VolatileData.AllData(True)); strengths=list(evaluate.Params.Output[1].VolatileData.AllData(True))
                        if len(tensor)!=1 or len(strengths)!=1: raise Exception('GH1 evaluate output count')
                        actual=tensor[0].Value; sample['gh1_evaluate_vector']=[number(actual.X),number(actual.Y),number(actual.Z)]; sample['gh1_strength']=number(strengths[0].Value)
                    except: sample['gh1_error']=traceback.format_exc()
                    try:
                        v=native.VectorAt(point_sample); sample['gh2_native_vector']=[number(v.X),number(v.Y),number(v.Z)]; sample['gh2_native_scalar']=number(native.ScalarAt(point_sample))
                        native_inputs[0].Set(System.Array[Field]([native])); native_inputs[1].Set(System.Array[Point3d]([point_sample]))
                        native_inputs[0].Expire(); native_inputs[1].Expire(); native_eval.Expire()
                        native_solution=native_doc.Solution.StartWait(CancellationTokenSource(),SolutionMode.Regular)
                        if str(native_solution.Phase)!='Completed': raise Exception('native EvaluateField solution incomplete')
                        sample['gh2_evaluate_inputs']=[tree_record(p.State.Data.Tree()) for p in native_inputs]
                        if any(sum(branch[1] for branch in value['branches'])!=1 for value in sample['gh2_evaluate_inputs']): raise Exception('native EvaluateField effective input count differs')
                        point_values=sample['gh2_evaluate_inputs'][1]['sample_values']
                        if len(point_values)!=1 or point_values[0].get('value')!=[point_sample.X,point_sample.Y,point_sample.Z]: raise Exception('native EvaluateField point stale')
                        field_items=list(native_inputs[0].State.Data.Tree().NonNullPears)
                        if len(field_items)!=1 or not System.Object.ReferenceEquals(field_items[0].Item,native): raise Exception('native EvaluateField field identity differs')
                        sample['gh2_evaluate_outputs']=[{'name':str(p.Nomen.Name),'tree':tree_record(p.State.Data.Tree())} for p in native_eval.Parameters.Outputs]
                    except: sample['gh2_native_error']=traceback.format_exc()
    except: result['field_matrix_error']=traceback.format_exc()
    result['field_matrix_limitations']=['Native inverse-power falloff is an exploratory candidate, not an equivalence claim.', 'Noninteger decay, multiple charges, explicit bounds, merge and reopen are untested.']
    result['status']='observed' if match else 'blocked'
    if result.get('field_matrix_error') or len(result.get('field_matrix',[]))!=9 or any(len(row['samples'])!=6 or any('gh1_error' in sample or 'gh2_native_error' in sample for sample in row['samples']) for row in result.get('field_matrix',[])):
        result['status']='blocked'; result['reason']='field matrix incomplete; inspect errors and samples'
    elif not match: result['reason']='effective converted Point Charge inputs differ or are unavailable'
except:
    result['reason']=traceback.format_exc()
finally:
    try:
        if native_doc is not None: native_doc.Close()
        if new is not None: new.Close()
        if registered: Grasshopper.Instances.DocumentServer.RemoveDocument(old)
        if old is not None: old.Dispose()
    except: result['cleanup_error']=traceback.format_exc(); result['status']='blocked'
    System.IO.File.WriteAllText(os.path.join(root,'field-falloff-result.json'),json.dumps(result,sort_keys=True,allow_nan=False))
