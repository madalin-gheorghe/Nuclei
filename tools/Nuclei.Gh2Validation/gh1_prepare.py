"""Configure only the task-owned GH1 profile before Grasshopper starts."""
import clr
import os
import System
from System.Reflection import BindingFlags

root = System.Environment.GetEnvironmentVariable("NUCLEI_GH1_PRIVATE_ROOT")
clr.AddReferenceToFileAndPath(r"C:\Program Files\Rhino 9\Plug-ins\Grasshopper\Grasshopper.dll")
import Grasshopper
field = clr.GetClrType(Grasshopper.Folders).GetField("m_appdataFolder", BindingFlags.Static | BindingFlags.NonPublic)
if field is None:
    raise Exception("GH1 private root field unavailable")
field.SetValue(None, root + os.sep)
Grasshopper.CentralSettings.ShowTutorials = False
System.IO.File.WriteAllText(os.path.join(root, "prepare.log"), "private root configured; tutorial disabled in task profile")
