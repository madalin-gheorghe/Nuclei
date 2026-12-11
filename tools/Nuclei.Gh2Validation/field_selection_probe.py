"""Read-only field migration registry inspection on a disposable GH1 copy."""
import clr, json, os, traceback
import System
from System.Reflection import BindingFlags

root=System.Environment.GetEnvironmentVariable('NUCLEI_FIELD_SELECTION_ROOT')
result={'status':'blocked','scope':'disposable Point Charge marker migrator registration and conversion selection; no behavior claim'}
doc=converted=None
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
    if charge['migrator']['type']!='Grasshopper2.Doc.Migration.Gh1MigrationRule' or charge['migrator'].get('identity_fields',{}).get('<Grasshopper2Id>k__BackingField')!='59250ad7-ef97-49a3-bd0e-9347128d3c96':
        raise Exception('Point Charge registry does not select probe marker rule')
    from Grasshopper2.Doc import DocumentIO
    from Grasshopper2.Doc.Migration import MigrationLevel
    from Grasshopper2.Interop import IGH_Document
    old_charge=next(o for o in doc.Objects if str(o.GetType().FullName)=='FieldComponents.CreatePointCharge')
    expected_inputs=[len(list(p.Sources)) for p in old_charge.Params.Input]
    old_output=old_charge.Params.Output[0]
    expected_outgoing=sum(1 for o in doc.Objects if hasattr(o,'Params') for p in o.Params.Input for source in p.Sources if System.Object.ReferenceEquals(source,old_output))
    result['legacy_wire_counts']={'inputs':expected_inputs,'outgoing':expected_outgoing}
    method=clr.GetClrType(DocumentIO).GetMethod('Convert1',BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
    converted=method.Invoke(None,System.Array[object]([IGH_Document(doc),MigrationLevel.Total]))
    if converted is None: raise Exception('conversion returned null')
    markers=[o for o in converted.Objects.PrimaryAndSecondary if str(o.GetType().FullName)=='FieldSelectionProbe.PointChargeSelectionMarker']
    if len(markers)!=1: raise Exception('expected exactly one selection marker')
    marker=markers[0]
    inputs=list(marker.Parameters.Inputs); outputs=list(marker.Parameters.Outputs)
    result['marker']={'type':str(marker.GetType().FullName),'id':str(marker.InstanceId),
                      'inputs':[{'name':str(p.Nomen.Name),'source_count':len(list(p.Inputs))} for p in inputs],
                      'outputs':[{'name':str(p.Nomen.Name),'id':str(p.InstanceId)} for p in outputs]}
    result['marker']['outgoing_edges']=sum(1 for o in converted.Objects.PrimaryAndSecondary if hasattr(o,'Inputs') for source in o.Inputs if str(source)==str(outputs[0].InstanceId))
    result['wire_counts_match']=[len(list(p.Inputs)) for p in inputs]==expected_inputs and result['marker']['outgoing_edges']==expected_outgoing
    if not result['wire_counts_match']: raise Exception('marker wire counts differ')
    result['status']='observed'
except: result['reason']=traceback.format_exc()
finally:
    try:
        if converted is not None: converted.Close()
        if doc is not None: doc.Dispose()
    except: result['cleanup_error']=traceback.format_exc(); result['status']='blocked'
    System.IO.File.WriteAllText(os.path.join(root,'field-selection-result.json'),json.dumps(result,sort_keys=True))
