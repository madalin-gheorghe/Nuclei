"""Read-only GH1 component-origin probe; run in the intended Rhino process."""
import System
import traceback

lines = []
try:
    import Grasshopper
    server = Grasshopper.Instances.ComponentServer
    if server is None:
        raise Exception("GH1 component server unavailable")
    for guid in ("a3940a4d-9015-411c-9ffa-e38ecc90d394",
                 "24ede5e7-2957-4f98-8f83-80c6f5dfd31f",
                 "e794ab27-6d27-4107-929f-b88e16209976"):
        identifier = System.Guid(guid)
        proxy = server.EmitObjectProxy(identifier)
        obj = server.EmitObject(identifier) if proxy is not None else None
        lines.append("GUID={} PROXY={} OBJECT={}".format(guid, proxy is not None, obj is not None))
        if obj is not None:
            assembly = obj.GetType().Assembly
            lines.append("TYPE={} LOCATION={} MVID={}".format(
                obj.GetType().FullName, assembly.Location, assembly.ManifestModule.ModuleVersionId))
except:
    lines.append("ERROR=" + traceback.format_exc())

path = System.Environment.GetEnvironmentVariable("NUCLEI_GH1_REGISTRY_RESULT")
if not path:
    path = System.IO.Path.Combine(System.Environment.GetEnvironmentVariable("NUCLEI_REPO_ROOT") or r"C:\Nuclei", "development/gh2-validation/scratch/gh1-registry-current.log")
System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path)))
System.IO.File.WriteAllLines(path, System.Array[System.String](lines))
