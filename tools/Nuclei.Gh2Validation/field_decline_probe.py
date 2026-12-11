"""Observe host handling of a disposable custom migrator returning null or throwing."""
import clr, json, os, traceback
import System
from System.Reflection import BindingFlags

root=System.Environment.GetEnvironmentVariable('NUCLEI_FIELD_DECLINE_ROOT')
mode=System.Environment.GetEnvironmentVariable('NUCLEI_FIELD_DECLINE_MODE')
result={'status':'blocked','mode':mode,'scope':'host migration selection/fallback; no field behavior claim'}
old=new=None
try:
    import Grasshopper
    clr.AddReference('Grasshopper2'); clr.AddReference('GH_IO')
    from GH_IO.Serialization import GH_Archive
    from Grasshopper.Kernel import GH_Document
    from Grasshopper2.Framework import ObjectProxies
    from Grasshopper2.Doc import DocumentIO
    from Grasshopper2.Doc.Migration import MigrationLevel
    from Grasshopper2.Interop import IGH_Document
    if mode not in ('positive','null','throw'): raise Exception('invalid requested probe mode')
    archive=GH_Archive(); old=GH_Document()
    if not archive.ReadFromFile(os.path.join(root,'13_Vector Fields 2.gh')) or not archive.ExtractObject(old,'Definition'):
        raise Exception('GH1 archive extraction failed')
    charges=[x for x in old.Objects if str(x.GetType().FullName)=='FieldComponents.CreatePointCharge']
    if len(charges)!=1: raise Exception('GH1 charge identity ambiguous')
    charge=charges[0]; old.Enabled=False
    registry_field=clr.GetClrType(ObjectProxies).GetField('_migrators',BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
    if registry_field is None: raise Exception('registry unavailable')
    registry=registry_field.GetValue(None)
    if not registry.ContainsKey(charge.ComponentGuid): raise Exception('decline migrator not registered')
    migrator=registry[charge.ComponentGuid]
    result['registered_type']=str(migrator.GetType().FullName)
    if result['registered_type']!='FieldDeclineProbe.ConfigurableMigrator': raise Exception('unexpected registered migrator')
    result['legacy_input_source_counts']=[len(list(p.Sources)) for p in charge.Params.Input]
    legacy_output=charge.Params.Output[0]
    result['legacy_output_recipient_count']=sum(1 for o in old.Objects if hasattr(o,'Params') for p in o.Params.Input
        for source in p.Sources if System.Object.ReferenceEquals(source,legacy_output))
    method=clr.GetClrType(DocumentIO).GetMethod('Convert1',BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
    try: new=method.Invoke(None,System.Array[object]([IGH_Document(old),MigrationLevel.Total]))
    except: result['conversion_error']=traceback.format_exc()
    log=os.path.join(root,'migrator-invocations.log')
    result['invocations']=[] if not System.IO.File.Exists(log) else list(System.IO.File.ReadAllLines(log))
    if result['invocations']!=[mode]: raise Exception('custom migrator invocation count/mode differs')
    if new is None:
        result['outcome']='conversion_error' if result.get('conversion_error') else 'conversion_returned_null'
    else:
        objects=list(new.Objects.PrimaryAndSecondary)
        markers=[o for o in objects if str(o.GetType().FullName)=='FieldDeclineProbe.PointChargeSelectionMarker']
        wrappers=[]
        for o in objects:
            if str(o.GetType().FullName)!='Grasshopper2.Components.Standard.GH1InteropComponent': continue
            names=[str(p.Nomen.Name) for p in o.Parameters.Inputs]
            if names==['Point','Charge','Decay','Bounds']:
                try: name=str(o.Grasshopper1Name)
                except: name=None
                if name=='Point Charge': wrappers.append(o)
        result['marker_count']=len(markers); result['point_charge_interop_count']=len(wrappers)
        if len(markers)+len(wrappers)>1: raise Exception('converted charge identity ambiguous')
        if markers: target=markers[0]; result['outcome']='marker'
        elif wrappers: target=wrappers[0]; result['outcome']='interop_fallback'
        else: target=None; result['outcome']='missing_object'
        if target is not None:
            inputs=list(target.Parameters.Inputs); outputs=list(target.Parameters.Outputs)
            if len(inputs)!=4 or len(outputs)!=1: raise Exception('converted charge schema differs')
            result['converted']={'type':str(target.GetType().FullName),'id':str(target.InstanceId),
                'input_source_counts':[len(list(p.Inputs)) for p in inputs],
                'output_recipient_count':sum(1 for o in objects if hasattr(o,'Inputs') for source in o.Inputs if str(source)==str(outputs[0].InstanceId)),
                'phase':str(target.State.Phase),'fault':str(target.State.FaultException)}
        result['object_count']=len(objects)
    if mode=='positive':
        if result.get('outcome')!='marker': raise Exception('positive control did not select marker')
        if result['converted']['input_source_counts']!=result['legacy_input_source_counts'] or result['converted']['output_recipient_count']!=result['legacy_output_recipient_count']:
            raise Exception('positive control wire counts differ')
    result['status']='observed'
    result['limitations']=['Conversion only; no solution, warning display, ordered endpoints or saved/reopened topology tested.',
                           'Result applies to this host build and plugin; no global registry mutation beyond normal isolated plugin load.']
except: result['reason']=traceback.format_exc()
finally:
    try:
        if new is not None: new.Close()
        if old is not None: old.Dispose()
    except: result['cleanup_error']=traceback.format_exc(); result['status']='blocked'
    System.IO.File.WriteAllText(os.path.join(root,'field-decline-result.json'),json.dumps(result,sort_keys=True))
