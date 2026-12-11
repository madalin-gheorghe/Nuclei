"""Validate loaded identities for shared GH1/GH2 assembly in isolated process."""
import json, os, System, Grasshopper
def verify(label):
    root=System.Environment.GetEnvironmentVariable('NUCLEI_ARCHIVE_RUN_ROOT')
    gh1=System.Environment.GetEnvironmentVariable('NUCLEI_GH1_PRIVATE_ROOT')
    plugin=System.Environment.GetEnvironmentVariable('NUCLEI_GH2_TEST_PLUGIN')
    gh2=os.path.dirname(plugin)
    def norm(p): return os.path.normcase(os.path.abspath(p))
    def sha(p):
        h=System.Security.Cryptography.SHA256.Create()
        try: return ''.join(format(int(x),'02X') for x in h.ComputeHash(System.IO.File.ReadAllBytes(p)))
        finally: h.Dispose()
    expected_shared='20279EBFBB08A1AD0E59BEB86517D91F841C5983EFDB8DABA6768684BC46F1B7'
    expected_gpu='47535550F543ECACF579A686AE1E6AF9C2CF42523E26B5BD47B742A8B45A922D'
    expected_plugin='FD3E82096DD23C9C4766CBB615F137B4BBDD0D9672F81D61F57742033AE90F3C'
    gha=os.path.join(gh1,'Libraries','Nuclei4.gha'); dll=os.path.join(gh2,'Nuclei4.dll')
    if sha(gha)!=expected_shared or sha(dll)!=expected_shared or sha(plugin)!=expected_plugin: raise Exception('staged assembly hash mismatch')
    assemblies=list(System.AppDomain.CurrentDomain.GetAssemblies())
    shared=[a for a in assemblies if str(a.GetName().Name)=='Nuclei4']
    adapters=[a for a in assemblies if str(a.GetName().Name)=='Nuclei4.GH2']
    if len(shared)!=1 or len(adapters)!=1: raise Exception('loaded Nuclei assemblies missing or ambiguous')
    if norm(str(shared[0].Location)) not in (norm(gha),norm(dll)) or sha(str(shared[0].Location))!=expected_shared: raise Exception('loaded shared assembly origin or hash mismatch')
    if norm(str(adapters[0].Location))!=norm(plugin) or sha(str(adapters[0].Location))!=expected_plugin: raise Exception('loaded adapter origin or hash mismatch')
    result={'label':label,'shared_location':str(shared[0].Location),'shared_sha256':expected_shared,
            'shared_mvid':str(shared[0].ManifestModule.ModuleVersionId),'gh1_gha_sha256':sha(gha),'gh2_dll_sha256':sha(dll),'registrations':[]}
    server=Grasshopper.Instances.ComponentServer
    for guid,typename in (('a3940a4d-9015-411c-9ffa-e38ecc90d394','Nuclei4.VoxelConstructor'),
        ('24ede5e7-2957-4f98-8f83-80c6f5dfd31f','Nuclei4.ParticleGroup_Constructor_Slime'),
        ('e794ab27-6d27-4107-929f-b88e16209976','Nuclei4.SolverGPU')):
        identifier=System.Guid(guid); proxy=server.EmitObjectProxy(identifier); obj=server.EmitObject(identifier) if proxy is not None else None
        if obj is None or str(obj.GetType().FullName)!=typename or not System.Object.ReferenceEquals(obj.GetType().Assembly,shared[0]): raise Exception('GH1 registration or assembly mismatch: '+guid)
        result['registrations'].append({'guid':guid,'type':typename,'mvid':str(obj.GetType().Assembly.ManifestModule.ModuleVersionId)})
    gpu=[a for a in assemblies if str(a.GetName().Name)=='Nuclei4.Gpu.D3D11']
    if len(gpu)>1: raise Exception('GPU assemblies ambiguous')
    if gpu:
        path=str(gpu[0].Location); permitted=(norm(os.path.join(gh1,'Libraries','Nuclei4.Gpu.D3D11.dll')),norm(os.path.join(gh2,'Nuclei4.Gpu.D3D11.dll')))
        if norm(path) not in permitted or sha(path)!=expected_gpu: raise Exception('loaded GPU assembly origin or hash mismatch')
        result['gpu']={'status':'loaded_verified','path':path,'sha256':sha(path),'mvid':str(gpu[0].ManifestModule.ModuleVersionId)}
    else: result['gpu']={'status':'not_loaded'}
    System.IO.File.WriteAllText(os.path.join(root,'identity-verified-'+label+'.json'),json.dumps(result,sort_keys=True))
