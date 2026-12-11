"""Read-only metadata for 07 GH1 sampler and GH2 migration on a copy."""
import clr, json, os, traceback
import System
from System.Reflection import BindingFlags

root=System.Environment.GetEnvironmentVariable('NUCLEI_SAMPLER_METADATA_ROOT')
result={'status':'blocked','scope':'GH1 sampler metadata, embedded image identity and existing GH2 migration mapping'}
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
    archive=GH_Archive(); old=GH_Document()
    if not archive.ReadFromFile(os.path.join(root,'07_Gradient Map.gh')) or not archive.ExtractObject(old,'Definition'):
        raise Exception('archive extraction failed')
    hits=[o for o in old.Objects if str(o.GetType().FullName)=='Grasshopper.Kernel.Special.GH_ImageSampler']
    if len(hits)!=1: raise Exception('GH1 sampler absent or ambiguous')
    sampler=hits[0]; guid=sampler.ComponentGuid
    result['gh1']={'type':str(sampler.GetType().FullName),'instance_id':str(sampler.InstanceGuid),
                   'component_guid':str(guid),'assembly':str(sampler.GetType().Assembly.FullName),
                   'assembly_path':str(sampler.GetType().Assembly.Location)}
    try:
        proxy=Grasshopper.Instances.ComponentServer.EmitObjectProxy(guid)
        result['gh1']['proxy']=None if proxy is None else {'type':str(proxy.GetType().FullName),
            'library_guid':str(proxy.LibraryGuid),'location':str(proxy.Location)}
    except: result['gh1']['proxy_error']=traceback.format_exc()
    metadata={}; result['gh1']['properties']=metadata
    flags=BindingFlags.Instance | BindingFlags.Public
    for prop in sampler.GetType().GetProperties(flags):
        if prop.GetIndexParameters().Length or not any(k in prop.Name.lower() for k in ('image','sample','domain','channel','wrap','bound','interpol','filter','crop','pixel')): continue
        try:
            value=prop.GetValue(sampler); t=None if value is None else str(value.GetType().FullName)
            entry={'type':t}
            if value is None or t in ('System.String','System.Boolean','System.Double','System.Single','System.Int32','System.Int64','System.Guid') or (value is not None and value.GetType().IsEnum):
                entry['value']=None if value is None else str(value)
            elif t and (t.startswith('Rhino.Geometry.Interval') or t.startswith('System.Drawing.Rectangle')):
                entry['value']=str(value)
            else: entry['value_status']='not serialized; inspect type'
            metadata[str(prop.Name)]=entry
        except: metadata[str(prop.Name)]={'error':traceback.format_exc()}
    bitmap=sampler.Image
    result['gh1']['embedded']=bool(sampler.ImageSaveInFile)
    if bitmap is not None:
        from System.Drawing.Imaging import ImageFormat
        memory=System.IO.MemoryStream(); bitmap.Save(memory,ImageFormat.Png); data=memory.ToArray(); memory.Dispose()
        sha=System.Security.Cryptography.SHA256.Create()
        try: digest=''.join(format(int(x),'02X') for x in sha.ComputeHash(data))
        finally: sha.Dispose()
        result['gh1']['image']={'width':int(bitmap.Width),'height':int(bitmap.Height),'png_bytes':len(data),'png_sha256':digest}
    else: result['gh1']['image']=None
    registry_field=clr.GetClrType(ObjectProxies).GetField('_migrators',BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
    if registry_field is None: raise Exception('GH2 migrator registry unavailable')
    registry=registry_field.GetValue(None); exists=bool(registry.ContainsKey(guid))
    result['registered_mapping']={'present':exists}
    if exists:
        migrator=registry[guid]; t=migrator.GetType()
        result['registered_mapping'].update({'type':str(t.FullName),'assembly':str(t.Assembly.FullName),'assembly_path':str(t.Assembly.Location)})
        for field in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic):
            try:
                value=field.GetValue(migrator)
                if value is not None and value.GetType().FullName in ('System.Guid','System.String'):
                    result['registered_mapping'].setdefault('identity_fields',{})[str(field.Name)]=str(value)
            except: pass
    method=clr.GetClrType(DocumentIO).GetMethod('Convert1',BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
    new=method.Invoke(None,System.Array[object]([IGH_Document(old),MigrationLevel.Total]))
    if new is None: raise Exception('conversion failed')
    converted=[o for o in new.Objects.PrimaryAndSecondary if str(o.GetType().FullName)=='Grasshopper2.Parameters.Special.ImageSamplerObject']
    if len(converted)!=1: raise Exception('converted GH2 sampler absent or ambiguous')
    gh2=converted[0]
    result['gh2']={'type':str(gh2.GetType().FullName),'id':str(gh2.InstanceId),'image_uri':str(gh2.ImageUri),
                   'domain_x':str(gh2.DomainX),'domain_y':str(gh2.DomainY)}
    result['status']='observed'
    result['limitations']=['Image PNG digest is re-encoded pixels, not original archive byte identity.',
                           'No sampling, GHZ reopen or portability assertion. Registry field is private host metadata.']
except: result['reason']=traceback.format_exc()
finally:
    try:
        if new is not None: new.Close()
        if old is not None: old.Dispose()
    except: result['cleanup_error']=traceback.format_exc(); result['status']='blocked'
    System.IO.File.WriteAllText(os.path.join(root,'sampler-metadata-result.json'),json.dumps(result,sort_keys=True))
