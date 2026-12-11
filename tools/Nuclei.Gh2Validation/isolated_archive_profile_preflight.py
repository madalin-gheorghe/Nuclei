"""Check isolated GH2 folder redirection before starting its editor.

This diagnostic never invokes GH2 or opens documents. Private fields are
host-version-specific and must not be used without the checks below.
"""
import clr,json,os,traceback
import System
from System.Reflection import BindingFlags
root=System.Environment.GetEnvironmentVariable('NUCLEI_GH2_TEST_PROFILE')
result={'status':'blocked','scope':'pre-editor GH2 folder isolation preflight; no document opened'}
try:
    if not root:raise Exception('task-owned profile root missing')
    root=os.path.abspath(root)
    binary=r'C:\Program Files\Rhino 9\Plug-ins\Grasshopper2\net8.0\Grasshopper2.dll'
    clr.AddReferenceToFileAndPath(binary)
    assembly=next(a for a in System.AppDomain.CurrentDomain.GetAssemblies() if str(a.GetName().Name)=='Grasshopper2')
    editor=assembly.GetType('Grasshopper2.UI.Editor',True)
    instance=editor.GetProperty('Instance',BindingFlags.Public|BindingFlags.Static).GetValue(None,None)
    if instance is not None:raise Exception('GH2 editor was already instantiated before isolation')
    folders=assembly.GetType('Grasshopper2.Folders',True)
    locations={'_grasshopperLocalAppDataFolder':os.path.join(root,'local'),
               '_grasshopperRoamingAppDataFolder':os.path.join(root,'roaming'),
               '_grasshopperSettingsFolder':os.path.join(root,'roaming','Settings'),
               '_grasshopperSnippetsFolder':os.path.join(root,'roaming','Snippets'),
               '_grasshopperDiagnosticsFolder':os.path.join(root,'roaming','Diagnostics'),
               '_grasshopperDisplayRulesFolder':os.path.join(root,'roaming','Display Rules'),
               '_grasshopperDisplayStylesFolder':os.path.join(root,'roaming','Display Styles'),
               '_grasshopperSkinsFolder':os.path.join(root,'roaming','Skins')}
    flags=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic
    for name,value in locations.items():
        field=folders.GetField(name,flags)
        if field is None or field.IsInitOnly:raise Exception('required GH2 folder field unavailable: '+name)
        System.IO.Directory.CreateDirectory(value)
        # GH2 concatenates some folder strings with file names directly.
        field.SetValue(None,value.rstrip('\\/')+os.sep)
    observed={}
    for name in ('LocalAppDataFolder','RoamingAppDataFolder','SettingsFolder','UnnamedFilesFolder'):
        prop=folders.GetProperty(name,flags)
        if prop is None:raise Exception('required GH2 folder property unavailable: '+name)
        value=os.path.abspath(str(prop.GetValue(None,None)));observed[name]=value
        if not value.lower().startswith(root.rstrip('\\/').lower()+os.sep.lower()):raise Exception(name+' is outside task-owned root: '+value)
    session=assembly.GetType('Grasshopper2.Doc.SessionFile',True)
    path=os.path.abspath(str(session.GetProperty('Path',flags).GetValue(None,None)))
    if not path.lower().startswith(root.rstrip('\\/').lower()+os.sep.lower()):raise Exception('session file outside task-owned root: '+path)
    result.update({'status':'isolated_paths_observed','folders':observed,'session_path':path,'assembly':str(assembly.Location),
                   'limitations':['Pre-editor sample only; not proof GH2 later honors cached folders or avoids user autosaves.']})
except Exception:result['reason']=traceback.format_exc()
if root:
    dest=os.path.join(root,'preflight-result.json');System.IO.File.WriteAllText(dest+'.tmp',json.dumps(result,sort_keys=True));System.IO.File.Move(dest+'.tmp',dest)
