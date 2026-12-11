"""Current GH2 interface verification; historical index-based probes remain historical."""
import os, json, traceback, System, clr
from System.Reflection import BindingFlags
root = os.environ['NUCLEI_INTERFACE_ROOT']
result = {'status': 'blocked', 'mode': os.environ['NUCLEI_INTERFACE_MODE']}
try:
    assembly = next(a for a in System.AppDomain.CurrentDomain.GetAssemblies() if a.GetName().Name == 'Nuclei4.GH2')
    result['loaded'] = str(assembly.Location)
    result['mvid'] = str(assembly.ManifestModule.ModuleVersionId)
    expected = os.path.abspath(os.environ['NUCLEI_GH2_TEST_PLUGIN'])
    if os.path.normcase(result['loaded']) != os.path.normcase(expected): raise Exception('Wrong candidate loaded')
    solver = System.Activator.CreateInstance(assembly.GetType('Nuclei4.GH2.SolverGpu', True))
    icon = solver.Icon
    if icon is None: raise Exception('Pilot icon missing')
    from Eto.Drawing import Size, Colors, ImageFormat
    for size in (24, 32):
        bitmap = icon.DrawToBitmap(Size(size, size), 1, Colors.Transparent)
        bitmap.Save(os.path.join(root, 'solver-icon-' + str(size) + '.png'), ImageFormat.Png)
        bitmap.Dispose()
    result['pilot_icon'] = 'FromBitmap loaded; 24px and 32px captures saved'
    if result['mode'] != 'pilot':
        path = os.path.join(os.environ['NUCLEI_INTERFACE_TOOLS'], 'gh2_interface_checks.py')
        namespace = dict(assembly=assembly, root=root, result=result)
        exec(compile(open(path).read(), path, 'exec'), namespace)
    result['status'] = 'pending' if result.get('_deferred') else 'pass'
except Exception:
    result['reason'] = traceback.format_exc()
finally:
    if os.environ.get('NUCLEI_INTERFACE_LEAVE_OPEN')!='1' and not result.get('_deferred'):
        try:
            from Grasshopper2.Doc import Document
            for document in list(Document.AllDocuments):document.Close()
        except Exception:result['cleanup_reason']=traceback.format_exc()
def json_safe(value):
    # IronPython may include code-page bytes in exception text from GH1 names.
    if isinstance(value,(unicode,System.String)):return unicode(value)
    if isinstance(value,str):
        try:return value.decode('utf-8')
        except UnicodeDecodeError:return value.decode('cp1252')
    if isinstance(value,dict):return {json_safe(k):json_safe(v) for k,v in value.items()}
    if isinstance(value,(list,tuple)):return [json_safe(v) for v in value]
    return value
System.IO.File.WriteAllText(os.path.join(root, 'result.json'), json.dumps(json_safe(result), indent=2))
