"""Read-only field migration registry inspection on a disposable GH1 copy."""
import clr, json, os, traceback
import System
from System.Reflection import BindingFlags

root=System.Environment.GetEnvironmentVariable('NUCLEI_FIELD_REGISTRY_ROOT')
result={'status':'blocked','scope':'existing GH1 component ownership and GH2 registered migrators; no registry mutation'}
doc=None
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
    result['status']='observed'
except: result['reason']=traceback.format_exc()
finally:
    try:
        if doc is not None: doc.Dispose()
    except: result['cleanup_error']=traceback.format_exc(); result['status']='blocked'
    System.IO.File.WriteAllText(os.path.join(root,'field-registry-result.json'),json.dumps(result,sort_keys=True))
