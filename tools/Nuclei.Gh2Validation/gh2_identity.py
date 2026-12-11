"""Record loaded candidate identities in a dedicated Rhino/GH2 process."""
import System
import traceback

lines = []
try:
    for assembly in System.AppDomain.CurrentDomain.GetAssemblies():
        if assembly.GetName().Name in ("Nuclei4.GH2", "Nuclei4", "Nuclei4.Gpu.D3D11", "Grasshopper2"):
            lines.append("ASSEMBLY={} LOCATION={} MVID={}".format(
                assembly.GetName().Name, assembly.Location, assembly.ManifestModule.ModuleVersionId))
except:
    lines.append("ERROR=" + traceback.format_exc())
path = System.Environment.GetEnvironmentVariable("NUCLEI_GH2_IDENTITY_RESULT")
if not path:
    path = r"C:\Nuclei\.codex-temp-gh2-reference\tiny-gh2-identity.log"
System.IO.File.WriteAllLines(path, System.Array[System.String](lines))
