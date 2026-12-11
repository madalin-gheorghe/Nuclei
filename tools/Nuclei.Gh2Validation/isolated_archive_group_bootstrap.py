"""Start GH2 only after task-owned folder redirection is verified."""
import json,os,traceback
import System,Rhino
from System.Reflection import BindingFlags
root=System.Environment.GetEnvironmentVariable('NUCLEI_GH2_TEST_PROFILE')
tools=System.Environment.GetEnvironmentVariable('NUCLEI_GH2_TEST_TOOLS')
result={'status':'blocked','scope':'task-owned GH2 post-start isolation check; no document intentionally opened'}
verified=False
try:
 prepare=os.path.join(tools,'gh1_prepare.py')
 exec(compile(open(prepare).read(),prepare,'exec'),{})
 path=os.path.join(tools,'isolated_archive_profile_preflight.py');ns={}
 exec(compile(open(path).read(),path,'exec'),ns)
 pre=json.loads(System.IO.File.ReadAllText(os.path.join(root,'preflight-result.json')))
 if pre.get('status')!='isolated_paths_observed':raise Exception('pre-editor folder preflight failed: '+str(pre.get('reason')))
 assembly=next(a for a in System.AppDomain.CurrentDomain.GetAssemblies() if str(a.GetName().Name)=='Grasshopper2')
 flags=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic
 settings=assembly.GetType('Grasshopper2.Settings',True)
 field=settings.GetField('ReinstateSession',flags)
 if field is None:raise Exception('ReinstateSession setting unavailable')
 setting=field.GetValue(None);prop=setting.GetType().GetProperty('Value')
 if prop is None or not prop.CanWrite:raise Exception('ReinstateSession value cannot be set')
 setting_file=setting.GetType().GetProperty('File').GetValue(setting,None)
 if setting_file is None:raise Exception('ReinstateSession settings file is unavailable')
 setting_path=os.path.abspath(str(setting_file.GetType().GetProperty('File').GetValue(setting_file,None)))
 if not setting_path.lower().startswith(os.path.abspath(root).rstrip('\\/').lower()+os.sep.lower()):raise Exception('ReinstateSession settings file escaped task-owned profile: '+setting_path)
 if os.path.normcase(os.path.dirname(setting_path))!=os.path.normcase(os.path.abspath(pre['folders']['SettingsFolder'])):raise Exception('ReinstateSession file is not inside isolated Settings folder: '+setting_path)
 result['reinstate_setting_file']=setting_path
 prop.SetValue(setting,System.Boolean(False),None)
 if bool(prop.GetValue(setting,None)):raise Exception('ReinstateSession remained enabled')
 folders=assembly.GetType('Grasshopper2.Folders',True)
 def local_path(t,n):
  p=os.path.abspath(str(t.GetProperty(n,flags).GetValue(None,None)))
  if not p.lower().startswith(os.path.abspath(root).rstrip('\\/').lower()+os.sep.lower()):raise Exception(n+' escaped isolated profile: '+p)
  return p
 result['paths_before']={n:local_path(folders,n) for n in ('LocalAppDataFolder','RoamingAppDataFolder','SettingsFolder','UnnamedFilesFolder')}
 result['session_before']=local_path(assembly.GetType('Grasshopper2.Doc.SessionFile',True),'Path')
 if not Rhino.RhinoApp.RunScript('_GH2',False):raise Exception('GH2 command failed')
 from Grasshopper2.Doc import Document
 from Grasshopper2.UI import Editor
 if Editor.Instance is None:raise Exception('GH2 editor unavailable')
 result['paths_after']={n:local_path(folders,n) for n in ('LocalAppDataFolder','RoamingAppDataFolder','SettingsFolder','UnnamedFilesFolder')}
 result['session_after']=local_path(assembly.GetType('Grasshopper2.Doc.SessionFile',True),'Path')
 result['documents']=[{'file':None if d.File is None else str(d.File.Path),'objects':len(list(d.Objects.PrimaryAndSecondary))} for d in Document.AllDocuments]
 if any(d['file'] not in (None,'','None') or d['objects']!=0 for d in result['documents']):raise Exception('unexpected named or nonempty startup document')
 deadline=System.DateTime.UtcNow.AddSeconds(20)
 while True:
  result['candidate_assemblies']=[{'name':str(a.GetName().Name),'path':str(a.Location)} for a in System.AppDomain.CurrentDomain.GetAssemblies() if str(a.GetName().Name)=='Nuclei4.GH2']
  if result['candidate_assemblies'] or System.DateTime.UtcNow>=deadline:break
  if not os.path.abspath(str(assembly.GetType('Grasshopper2.Doc.SessionFile',True).GetProperty('Path',flags).GetValue(None,None))).lower().startswith(os.path.abspath(root).rstrip('\\/').lower()+os.sep.lower()):raise Exception('session path escaped while loading')
  Rhino.RhinoApp.Wait();System.Threading.Thread.Sleep(20)
 expected=os.path.abspath(System.Environment.GetEnvironmentVariable('NUCLEI_GH2_TEST_PLUGIN') or '')
 if len(result['candidate_assemblies'])!=1 or os.path.normcase(os.path.abspath(result['candidate_assemblies'][0]['path']))!=os.path.normcase(expected):raise Exception('staged GH2 candidate not uniquely loaded')
 result['documents_after_load']=[{'file':None if d.File is None else str(d.File.Path),'objects':len(list(d.Objects.PrimaryAndSecondary))} for d in Document.AllDocuments]
 if any(d['file'] not in (None,'','None') or d['objects']!=0 for d in result['documents_after_load']):raise Exception('unexpected named or nonempty document after plugin load')
 result['status']='isolated_empty_editor_observed';verified=True
except Exception:result['reason']=traceback.format_exc()
if root:
 path=os.path.join(root,'poststart-result.json');System.IO.File.WriteAllText(path+'.tmp',json.dumps(result,sort_keys=True));System.IO.File.Move(path+'.tmp',path)
if verified:
 try:
  if not Rhino.RhinoApp.RunScript('_Grasshopper',False):raise Exception('GH1 command failed')
  for name in ('gh1_registry.py','gh2_identity.py'):
   path=os.path.join(tools,name)
   exec(compile(open(path).read(),path,'exec'),{})
  for variable in ('NUCLEI_GH1_REGISTRY_RESULT','NUCLEI_GH2_IDENTITY_RESULT'):
   log=System.IO.File.ReadAllText(System.Environment.GetEnvironmentVariable(variable))
   if 'ERROR=' in log:raise Exception('staged assembly identity probe failed: '+variable)
  identity_path=os.path.join(tools,'isolated_archive_identity.py');identity={}
  exec(compile(open(identity_path).read(),identity_path,'exec'),identity)
  identity['verify']('pre')
  path=os.path.join(tools,'gh2_archive_pilot_grouped.py')
  exec(compile(open(path).read(),path,'exec'),{})
  identity['verify']('post')
 except Exception:
  System.IO.File.WriteAllText(os.path.join(root,'dispatch-error.json'),traceback.format_exc())
 Rhino.RhinoApp.RunScript('_-Exit _Enter',False)
else:
 # Avoid clean GH2 shutdown writing a session after failed isolation.
 System.Diagnostics.Process.GetCurrentProcess().Kill()
