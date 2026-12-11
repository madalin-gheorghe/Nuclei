"""Probe GH1 component-server initialization inside a real Rhino process."""
import clr
import os
import System
import traceback
from System.Reflection import BindingFlags

root = System.Environment.GetEnvironmentVariable("NUCLEI_GH1_PRIVATE_ROOT")
result = System.Environment.GetEnvironmentVariable("NUCLEI_GH1_IDENTITY_RESULT")
lines = []
def write():
    System.IO.File.WriteAllLines(result, System.Array[System.String](lines))
try:
    clr.AddReferenceToFileAndPath(r"C:\Program Files\Rhino 9\Plug-ins\Grasshopper\Grasshopper.dll")
    import Grasshopper
    field = clr.GetClrType(Grasshopper.Folders).GetField("m_appdataFolder", BindingFlags.Static | BindingFlags.NonPublic)
    if field is None:
        raise Exception("GH1 private root field unavailable")
    field.SetValue(None, root + os.sep)
    lines.append("ROOT_SET=" + root); write()
    server = Grasshopper.Instances.ComponentServer
    lines.append("SERVER=" + str(server is not None)); write()
    for guid in ("a3940a4d-9015-411c-9ffa-e38ecc90d394", "24ede5e7-2957-4f98-8f83-80c6f5dfd31f", "e794ab27-6d27-4107-929f-b88e16209976"):
        proxy = server.EmitObjectProxy(System.Guid(guid))
        obj = server.EmitObject(System.Guid(guid)) if proxy is not None else None
        lines.append("GUID={} PROXY={} OBJECT={}".format(guid, proxy is not None, obj is not None))
        if obj is not None:
            a = obj.GetType().Assembly
            lines.append("LOCATION={} MVID={}".format(a.Location, a.ManifestModule.ModuleVersionId))
        write()
except:
    lines.append("ERROR=" + traceback.format_exc()); write()
