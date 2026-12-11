"""Read-only field migration registry inspection on a disposable GH1 copy."""
import clr, json, os, traceback
import System
from System.Reflection import BindingFlags

root=System.Environment.GetEnvironmentVariable('NUCLEI_FIELD_PROTOTYPE_ROOT')
result={'status':'blocked','scope':'disposable Point Charge prototype selection, saved inputs and direct field samples'}
doc=converted=reduced=solved_doc=loader=reopened=fresh_missing=None
reduced_registered=False
try:
    import Grasshopper
    clr.AddReference('Grasshopper2'); clr.AddReference('GH_IO')
    from GH_IO.Serialization import GH_Archive
    from Grasshopper.Kernel import GH_Document
    from Grasshopper2.Framework import ObjectProxies
    path=os.path.join(root,'13_Vector Fields 2.gh')
    archive=GH_Archive(); doc=GH_Document()
    if not archive.ReadFromFile(path) or not archive.ExtractObject(doc,'Definition'): raise Exception('archive extraction failed')
    names=('FieldComponents.CreatePointCharge','FieldComponents.MergeFields','FieldComponents.EvaluateField')
    static=BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic
    registry_field=clr.GetClrType(ObjectProxies).GetField('_migrators',static)
    if registry_field is None or not registry_field.IsStatic: raise Exception('host registry field unavailable')
    registry=registry_field.GetValue(None)
    if registry is None: raise Exception('host registry unavailable')
    result['components']=[]
    for typename in names:
        hits=[o for o in doc.Objects if str(o.GetType().FullName)==typename]
        if len(hits)!=1: raise Exception('component is absent or ambiguous: '+typename)
        obj=hits[0]; guid=obj.ComponentGuid
        record={'gh1_type':typename,'component_guid':str(guid),'instance_guid':str(obj.InstanceGuid),
                'assembly':str(obj.GetType().Assembly.FullName),'assembly_path':str(obj.GetType().Assembly.Location)}
        result['components'].append(record)
        try:
            proxy=Grasshopper.Instances.ComponentServer.EmitObjectProxy(guid)
            record['gh1_proxy_type']=None if proxy is None else str(proxy.GetType().FullName)
            if proxy is not None:
                for attr in ('Desc','Location','LibraryGuid','Guid','Kind'):
                    try: record['proxy_'+attr]=str(getattr(proxy,attr))
                    except: pass
        except: record['gh1_proxy_error']=traceback.format_exc()
        record['gh2_registry_has_id']=bool(registry.ContainsKey(guid))
        if record['gh2_registry_has_id']:
            migrator=registry[guid]; t=migrator.GetType()
            record['migrator']={'type':str(t.FullName),'assembly':str(t.Assembly.FullName),
                                'assembly_path':str(t.Assembly.Location)}
            try: record['migrator']['grasshopper1_id']=str(migrator.Grasshopper1Id)
            except: record['migrator']['grasshopper1_id_error']=traceback.format_exc()
            # Inspection only. No registration or migration method is invoked.
            for f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic):
                try:
                    value=f.GetValue(migrator)
                    if value is not None and value.GetType().FullName in ('System.Guid','System.String'):
                        record['migrator'].setdefault('identity_fields',{})[str(f.Name)]=str(value)
                except: pass
    charge=result['components'][0]
    if not charge['gh2_registry_has_id']: raise Exception('probe migrator was not registered')
    if charge['migrator']['type']!='Nuclei4.GH2.NucleiGh1ComponentDataMigrator': raise Exception('Point Charge registry does not select prototype migrator')
    from Grasshopper2.Doc import DocumentIO
    from Grasshopper2.Doc.Migration import MigrationLevel
    from Grasshopper2.Interop import IGH_Document
    old_charge=next(o for o in doc.Objects if str(o.GetType().FullName)=='FieldComponents.CreatePointCharge')
    from Grasshopper.Kernel.Types import GH_Point, GH_Number, GH_Box, GH_PointCharge, GH_Field
    from Rhino.Geometry import Point3d, Plane, Interval, Box
    box=Box(Plane.WorldXY,Interval(-1,1),Interval(-1,1),Interval(-1,1))
    values=[GH_Point(Point3d(0,0,0)),GH_Number(-2.0),GH_Number(0.5),GH_Box(box)]
    for port,value in zip(old_charge.Params.Input,values):
        port.PersistentData.Clear(); port.PersistentData.Append(value)
    expected_inputs=[len(list(p.Sources)) for p in old_charge.Params.Input]
    old_output=old_charge.Params.Output[0]
    expected_outgoing=sum(1 for o in doc.Objects if hasattr(o,'Params') for p in o.Params.Input for source in p.Sources if System.Object.ReferenceEquals(source,old_output))
    result['legacy_wire_counts']={'inputs':expected_inputs,'outgoing':expected_outgoing}
    method=clr.GetClrType(DocumentIO).GetMethod('Convert1',BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
    converted=method.Invoke(None,System.Array[object]([IGH_Document(doc),MigrationLevel.Total]))
    if converted is None: raise Exception('conversion returned null')
    markers=[o for o in converted.Objects.PrimaryAndSecondary if str(o.GetType().FullName)=='FieldPrototypeProbe.PointChargePrototype']
    if len(markers)!=1: raise Exception('expected exactly one selection marker')
    marker=markers[0]
    inputs=list(marker.Parameters.Inputs); outputs=list(marker.Parameters.Outputs)
    result['marker']={'type':str(marker.GetType().FullName),'id':str(marker.InstanceId),
                      'inputs':[{'name':str(p.Nomen.Name),'source_count':len(list(p.Inputs))} for p in inputs],
                      'outputs':[{'name':str(p.Nomen.Name),'id':str(p.InstanceId)} for p in outputs]}
    result['marker']['outgoing_edges']=sum(1 for o in converted.Objects.PrimaryAndSecondary if hasattr(o,'Inputs') for source in o.Inputs if str(source)==str(outputs[0].InstanceId))
    result['wire_counts_match']=[len(list(p.Inputs)) for p in inputs]==expected_inputs and result['marker']['outgoing_edges']==expected_outgoing
    if not result['wire_counts_match']: raise Exception('marker wire counts differ')
    result['persistent_inputs']=[]
    for p in inputs:
        tree=p.PersistentDataWeak
        pears=[] if tree is None else list(tree.NonNullPears)
        result['persistent_inputs'].append({'name':str(p.Nomen.Name),'count':len(pears),
            'sample_types':[str(x.Item.GetType().FullName) for x in pears if x is not None and x.Item is not None]})
    if any(x['count']!=1 for x in result['persistent_inputs']): raise Exception('persistent input tree count mismatch')
    persistent=[list(p.PersistentDataWeak.NonNullPears)[0].Item for p in inputs]
    if (persistent[0]!=Point3d(0,0,0) or float(persistent[1])!=-2.0 or float(persistent[2])!=0.5 or not persistent[3].Equals(box)):
        raise Exception('persistent input value mismatch')
    assembly=next(a for a in System.AppDomain.CurrentDomain.GetAssemblies() if a.GetName().Name=='FieldPrototypeProbe')
    field_type=assembly.GetType('FieldPrototypeProbe.LegacyPointField')
    instance=System.Activator.CreateInstance(field_type,System.Array[object]([Point3d(0,0,0),System.Double(-2),System.Double(0.5),box]))
    source=GH_Field(); element=GH_PointCharge(); element.Location=Point3d(0,0,0); element.Charge=-2.0; element.Decay=0.5; element.Limits=box; element.IsLimited=True; source.Elements.Add(element)
    result['samples']=[]
    for xyz in ((0,0,0),(0.5,0,0),(1,0,0),(1.001,0,0),(0,0.5,0)):
        point=Point3d(*xyz); expected=source.TensorAt(point); actual=instance.VectorAt(point); scalar=float(instance.ScalarAt(point))
        result['samples'].append({'point':list(xyz),'expected':[expected.X,expected.Y,expected.Z],
                                  'actual':[actual.X,actual.Y,actual.Z],'scalar':scalar})
        if expected!=actual or scalar!=expected.Length: raise Exception('prototype field sample mismatch')
    # Separate reduced GH1 copy: one bounded component with disconnected,
    # explicitly saved inputs. Compare its actual solved output in both hosts.
    from Grasshopper2.Doc import Document, FileContents, BackupMethod, SolutionMode
    from System.Threading import CancellationTokenSource
    reduced=GH_Document()
    if not archive.ExtractObject(reduced,'Definition'): raise Exception('reduced archive extraction failed')
    reduced.Enabled=False
    legacy_hits=[o for o in reduced.Objects if str(o.GetType().FullName)=='FieldComponents.CreatePointCharge']
    if len(legacy_hits)!=1: raise Exception('reduced legacy charge ambiguous')
    legacy=legacy_hits[0]
    for other in list(reduced.Objects):
        if not System.Object.ReferenceEquals(other,legacy): reduced.RemoveObject(other,False)
    for port,value in zip(legacy.Params.Input,values):
        port.RemoveAllSources(); port.PersistentData.Clear(); port.PersistentData.Append(value); port.ExpireSolution(False)
    Grasshopper.Instances.DocumentServer.AddDocument(reduced); reduced_registered=True
    reduced.Enabled=True; legacy.ExpireSolution(False); reduced.NewSolution(True)
    actual_legacy=[list(p.VolatileData.AllData(True)) for p in legacy.Params.Input]
    if any(len(x)!=1 for x in actual_legacy): raise Exception('reduced GH1 effective input count differs')
    if (actual_legacy[0][0].Value!=Point3d(0,0,0) or float(actual_legacy[1][0].Value)!=-2.0 or
        float(actual_legacy[2][0].Value)!=0.5 or not actual_legacy[3][0].Value.Equals(box)):
        raise Exception('reduced GH1 effective values differ')
    legacy_fields=list(legacy.Params.Output[0].VolatileData.AllData(True))
    if len(legacy_fields)!=1: raise Exception('reduced GH1 field count differs')
    result['reduced_gh1_output_paths']=[str(p) for p in legacy.Params.Output[0].VolatileData.Paths]
    solved_doc=method.Invoke(None,System.Array[object]([IGH_Document(reduced),MigrationLevel.Total]))
    if solved_doc is None: raise Exception('reduced conversion returned null')
    reduced_hits=[o for o in solved_doc.Objects.PrimaryAndSecondary if str(o.GetType().FullName)=='FieldPrototypeProbe.PointChargePrototype']
    if len(reduced_hits)!=1: raise Exception('reduced prototype ambiguous')
    reduced_marker=reduced_hits[0]; reduced_id=str(reduced_marker.InstanceId)
    def saved_inputs(component):
        ports=list(component.Parameters.Inputs)
        trees=[p.PersistentDataWeak for p in ports]
        if any(t is None or len(list(t.NonNullPears))!=1 for t in trees): raise Exception('reduced saved tree count differs')
        data=[list(t.NonNullPears)[0].Item for t in trees]
        if data[0]!=Point3d(0,0,0) or float(data[1])!=-2.0 or float(data[2])!=0.5 or not data[3].Equals(box):
            raise Exception('reduced saved input values differ')
        return [{'name':str(p.Nomen.Name),'paths':[str(x) for x in t.Paths],
                 'types':[str(x.Item.GetType().FullName) for x in t.NonNullPears]} for p,t in zip(ports,trees)]
    def solve_and_compare(target_doc,component,label):
        solution=target_doc.Solution.StartWait(CancellationTokenSource(),SolutionMode.Regular)
        if str(solution.Phase)!='Completed': raise Exception(label+' solution did not complete')
        effective=[p.State.Data.Tree() for p in component.Parameters.Inputs]
        if any(t is None or len(list(t.NonNullPears))!=1 for t in effective): raise Exception(label+' effective input count differs')
        actual_input=[list(t.NonNullPears)[0].Item for t in effective]
        if (actual_input[0]!=Point3d(0,0,0) or float(actual_input[1])!=-2.0 or
            float(actual_input[2])!=0.5 or not actual_input[3].Equals(box)):
            raise Exception(label+' effective input values differ')
        output=list(component.Parameters.Outputs)[0]; data=output.State.Data
        tree=None if data is None else data.Tree()
        if tree is None: raise Exception(label+' output tree missing')
        pears=list(tree.NonNullPears)
        if len(pears)!=1: raise Exception(label+' output field count differs')
        field=pears[0].Item
        record={'paths':[str(p) for p in tree.Paths], 'field_type':str(field.GetType().FullName),'samples':[]}
        result['reduced_'+label+'_output_paths']=record['paths']
        if record['paths']!=result['reduced_gh1_output_paths']: raise Exception(label+' output paths differ from GH1')
        if record['field_type']!='FieldPrototypeProbe.LegacyPointField': raise Exception(label+' wrong output field type')
        for xyz in ((0,0,0),(0.5,0,0),(1,0,0),(1.001,0,0),(0,0.5,0)):
            point=Point3d(*xyz); expected=legacy_fields[0].TensorAt(point); actual=field.VectorAt(point); scalar=float(field.ScalarAt(point))
            record['samples'].append({'point':list(xyz),'expected':[expected.X,expected.Y,expected.Z],
                                      'actual':[actual.X,actual.Y,actual.Z],'scalar':scalar})
            if expected!=actual or scalar!=expected.Length: raise Exception(label+' field mismatch')
        return record
    result['reduced_saved_inputs_before']=saved_inputs(reduced_marker)
    result['reduced_solve_before']=solve_and_compare(solved_doc,reduced_marker,'converted')
    destination=os.path.join(root,'reduced-prototype.ghz')
    result['save_attempt']='started'
    if not DocumentIO(solved_doc,False,False,True,False).SaveCopy(destination,FileContents.Small,getattr(BackupMethod,'None'),None):
        raise Exception('reduced prototype SaveCopy failed')
    result['save_attempt']='completed'; solved_doc.Close(); solved_doc=None
    prior=list(Document.AllDocuments); loader=Document.NewInertDocument()
    if not DocumentIO(loader,False,False,True,False).Open(destination,System.Array[Document]([]),None): raise Exception('reduced GHZ open failed')
    found=[d for d in Document.AllDocuments if not any(System.Object.ReferenceEquals(d,x) for x in prior)
           and d.File is not None and str(d.File.Path)==destination]
    if len(found)!=1: raise Exception('reopened reduced document ambiguous')
    reopened=found[0]
    hits=[o for o in reopened.Objects.PrimaryAndSecondary if str(o.InstanceId)==reduced_id]
    if len(hits)!=1 or str(hits[0].GetType().FullName)!='FieldPrototypeProbe.PointChargePrototype': raise Exception('reopened prototype identity missing')
    result['reduced_saved_inputs_after']=saved_inputs(hits[0])
    if result['reduced_saved_inputs_before']!=result['reduced_saved_inputs_after']: raise Exception('saved tree paths or types changed on reopen')
    result['reduced_solve_after']=solve_and_compare(reopened,hits[0],'reopened')
    # Two items in one branch, followed by a dynamic charge edit. Compare
    # GH1 and GH2 ordered field trees rather than equating scalar semantics.
    component=hits[0]; gh2_ports=list(component.Parameters.Inputs)
    scenarios=[('two_items',[1.0,-2.0]),('edited_charges',[-1.0,3.0])]
    result['multi_item_cases']=[]
    for label,charges in scenarios:
        points=[Point3d(0,0,0),Point3d(2,0,0)]; decays=[0.0,2.0]
        gh1_values=[[GH_Point(x) for x in points],[GH_Number(x) for x in charges],
                    [GH_Number(x) for x in decays],[]]
        for port,items in zip(legacy.Params.Input,gh1_values):
            port.PersistentData.Clear()
            for value in items: port.PersistentData.Append(value)
            port.ExpireSolution(False)
        legacy.ExpireSolution(False); reduced.NewSolution(False)
        old_inputs=[list(p.VolatileData.AllData(True)) for p in legacy.Params.Input]
        if ([x.Value for x in old_inputs[0]]!=points or [float(x.Value) for x in old_inputs[1]]!=charges or
            [float(x.Value) for x in old_inputs[2]]!=decays or len(old_inputs[3])!=0):
            raise Exception(label+' GH1 effective values differ')
        gh2_ports[0].Set(System.Array[Point3d](points)); gh2_ports[1].Set(System.Array[System.Double](charges))
        gh2_ports[2].Set(System.Array[System.Double](decays)); gh2_ports[3].Set(System.Array[Box]([]))
        for p in gh2_ports: p.Expire()
        component.Expire(); sol=reopened.Solution.StartWait(CancellationTokenSource(),SolutionMode.Regular)
        if str(sol.Phase)!='Completed': raise Exception(label+' GH2 solve incomplete')
        effective=[list(p.State.Data.Tree().NonNullPears) for p in gh2_ports]
        if ([x.Item for x in effective[0]]!=points or [float(x.Item) for x in effective[1]]!=charges or
            [float(x.Item) for x in effective[2]]!=decays or len(effective[3])!=0):
            raise Exception(label+' GH2 effective values differ')
        gh1_tree=legacy.Params.Output[0].VolatileData; gh1_fields=list(gh1_tree.AllData(True))
        gh2_tree=list(component.Parameters.Outputs)[0].State.Data.Tree(); gh2_fields=[x.Item for x in gh2_tree.NonNullPears]
        report={'name':label,'gh1_paths':[str(x) for x in gh1_tree.Paths],
                'gh2_paths':[str(x) for x in gh2_tree.Paths],'gh1_count':len(gh1_fields),'gh2_count':len(gh2_fields),'samples':[]}
        result['multi_item_cases'].append(report)
        if report['gh1_paths']!=report['gh2_paths'] or len(gh1_fields)!=2 or len(gh2_fields)!=2:
            raise Exception(label+' output tree differs')
        for index,(left,right) in enumerate(zip(gh1_fields,gh2_fields)):
            for sample in (Point3d(0.5,0,0),Point3d(1,1,0),Point3d(3,0,0)):
                a=left.TensorAt(sample); b=right.VectorAt(sample)
                report['samples'].append({'index':index,'point':[sample.X,sample.Y,sample.Z],
                                          'gh1':[a.X,a.Y,a.Z],'gh2':[b.X,b.Y,b.Z]})
                if a!=b: raise Exception(label+' ordered vector differs')
    # Independent tree layouts, including unequal item counts and an oriented box.
    from Grasshopper.Kernel.Data import GH_Path
    from Grasshopper2.Interop import IGH_Param, Grasshopper1
    from Rhino.Geometry import Vector3d
    rotated=Box(Plane(Point3d(0,0,0),Vector3d(0,1,0),Vector3d(-1,0,0)),Interval(-1,1),Interval(-2,2),Interval(-1,1))
    layouts=[
      ('multi_branch_unequal',[
        [([0],[GH_Point(Point3d(0,0,0)),GH_Point(Point3d(2,0,0))]),([1],[GH_Point(Point3d(0,2,0))])],
        [([0],[GH_Number(1.0)]),([1],[GH_Number(-2.0)])],
        [([0],[GH_Number(0.0),GH_Number(2.0)]),([1],[GH_Number(0.5)])], []]),
      ('rotated_bounds',[
        [([0],[GH_Point(Point3d(0,0,0))])], [([0],[GH_Number(-2.0)])],
        [([0],[GH_Number(0.5)])], [([0],[GH_Box(rotated)])]]),
      ('missing_charge_decay',[
        [([0],[GH_Point(Point3d(0,0,0))])], [], [], []])]
    def tree_shape(tree,gh1):
        if tree is None: return []
        paths=list(tree.Paths); branches=list(tree.Branches if gh1 else tree.Twigs)
        if len(paths)!=len(branches): raise Exception('path/branch count differs')
        out=[]
        for path,branch in zip(paths,branches):
            entries=list(branch) if gh1 else [p.Item if p is not None else None for p in branch.Pears]
            vals=[]
            for value in entries:
                if value is None: vals.append(None); continue
                if gh1 and hasattr(value,'Value'): value=value.Value
                typename=str(value.GetType().FullName) if hasattr(value,'GetType') else type(value).__name__
                if typename=='Rhino.Geometry.Point3d': vals.append(['point',value.X,value.Y,value.Z])
                elif typename=='Rhino.Geometry.Box': vals.append(['box',[[p.X,p.Y,p.Z] for p in value.GetCorners()]])
                else:
                    try: vals.append(['number',float(value)])
                    except: raise Exception('unsupported effective tree type '+typename)
            out.append({'path':str(path),'values':vals})
        return out
    result['tree_layout_cases']=[]
    result['tree_fixture_empty_branch_differences']=[]
    for label,layout in layouts:
        for port,branches in zip(legacy.Params.Input,layout):
            port.PersistentData.Clear()
            for indices,items in branches:
                gh_path=GH_Path(System.Array[System.Int32](indices))
                for item in items: port.PersistentData.Append(item,gh_path)
            port.ExpireSolution(False)
        legacy.ExpireSolution(False); reduced.NewSolution(False)
        test_doc=reopened; test_component=component; test_ports=gh2_ports
        if label=='missing_charge_decay':
            fresh_missing=method.Invoke(None,System.Array[object]([IGH_Document(reduced),MigrationLevel.Total]))
            if fresh_missing is None: raise Exception('fresh missing-input conversion failed')
            found=[o for o in fresh_missing.Objects.PrimaryAndSecondary if str(o.GetType().FullName)=='FieldPrototypeProbe.PointChargePrototype']
            if len(found)!=1: raise Exception('fresh missing-input prototype ambiguous')
            test_doc=fresh_missing; test_component=found[0]; test_ports=list(test_component.Parameters.Inputs)
        else:
            for gh1_port,gh2_port in zip(legacy.Params.Input,gh2_ports):
                if gh1_port.PersistentData.DataCount:
                    converted_tree=Grasshopper1.Instance.ParameterPersistentData(IGH_Param(gh1_port))
                    if converted_tree is None: raise Exception(label+' persistent tree conversion missing')
                    gh2_port.PersistentDataWeak=converted_tree
                else:
                    index=gh2_ports.index(gh2_port)
                    if index==0: gh2_port.Set(System.Array[Point3d]([]))
                    elif index in (1,2): gh2_port.Set(System.Array[System.Double]([]))
                    else: gh2_port.Set(System.Array[Box]([]))
                gh2_port.Expire()
        test_component.Expire(); sol=test_doc.Solution.StartWait(CancellationTokenSource(),SolutionMode.Regular)
        if str(sol.Phase)!='Completed': raise Exception(label+' GH2 solve incomplete')
        gh1_inputs=[tree_shape(p.VolatileData,True) for p in legacy.Params.Input]
        gh2_inputs=[tree_shape(p.State.Data.Tree(),False) for p in test_ports]
        entry={'name':label,'gh1_inputs':gh1_inputs,'gh2_inputs':gh2_inputs}; result['tree_layout_cases'].append(entry)
        for index,(left_input,right_input) in enumerate(zip(gh1_inputs,gh2_inputs)):
            if left_input==right_input: continue
            # The test creates empty GH2 inputs via Set(empty array), which may
            # add an empty branch. Do not call that a migration defect or a tree
            # parity pass; continue behavioral testing with both sides empty.
            if label!='missing_charge_decay' and not any(x['values'] for x in left_input) and not any(x['values'] for x in right_input):
                result['tree_fixture_empty_branch_differences'].append({'case':label,'input_index':index,
                    'gh1':left_input,'gh2':right_input})
            else: raise Exception(label+' effective nonempty input trees differ')
        gh1_tree=legacy.Params.Output[0].VolatileData; left=list(gh1_tree.AllData(True))
        gh2_tree=list(test_component.Parameters.Outputs)[0].State.Data.Tree()
        right=[] if gh2_tree is None else list(gh2_tree.NonNullPears)
        entry['gh1_paths']=[str(x) for x in gh1_tree.Paths]; entry['gh2_paths']=[] if gh2_tree is None else [str(x) for x in gh2_tree.Paths]
        entry['gh1_count']=len(left); entry['gh2_count']=len(right); entry['samples']=[]
        if entry['gh1_paths']!=entry['gh2_paths'] or len(left)!=len(right): raise Exception(label+' output topology differs')
        for i,(a,b) in enumerate(zip(left,right)):
            if a is None or b is None or b.Item is None: raise Exception(label+' null field unsupported')
            for point in (Point3d(0,0,0),Point3d(0.5,0,0),Point3d(1,0,0),Point3d(1.001,0,0),Point3d(2,0,0),Point3d(2.001,0,0)):
                av=a.TensorAt(point); bv=b.Item.VectorAt(point); scalar=float(b.Item.ScalarAt(point))
                entry['samples'].append({'index':i,'point':[point.X,point.Y,point.Z],
                    'gh1':[av.X,av.Y,av.Z],'gh2':[bv.X,bv.Y,bv.Z],'prototype_scalar':scalar})
                if av!=bv or scalar!=av.Length: raise Exception(label+' field sample differs')
        if fresh_missing is not None: fresh_missing.Close(); fresh_missing=None
    result['limitations']=['Prototype scalar compared to individual GH1 vector length, not merged Evaluate Strength.',
                           'Concurrent close, invalid bounds, clean install and all possible tree layouts remain untested.']
    result['status']='observed_partial' if result['tree_fixture_empty_branch_differences'] else 'observed'
except: result['reason']=traceback.format_exc()
finally:
    try:
        if fresh_missing is not None: fresh_missing.Close()
        if reopened is not None: reopened.Close()
        if loader is not None: loader.Close()
        if solved_doc is not None: solved_doc.Close()
        if reduced_registered: Grasshopper.Instances.DocumentServer.RemoveDocument(reduced)
        if reduced is not None: reduced.Dispose()
        if converted is not None: converted.Close()
        if doc is not None: doc.Dispose()
    except: result['cleanup_error']=traceback.format_exc(); result['status']='blocked'
    System.IO.File.WriteAllText(os.path.join(root,'field-prototype-result.json'),json.dumps(result,sort_keys=True))
