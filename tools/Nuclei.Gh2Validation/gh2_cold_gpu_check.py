"""Fresh GH2-only reset/continuous-run check. No GH1 or GPU preloading."""
import os, json, traceback, System, clr, Rhino
from System.Reflection import BindingFlags
root=os.environ['NUCLEI_INTERFACE_ROOT']
repo=os.path.dirname(os.path.dirname(os.environ['NUCLEI_INTERFACE_TOOLS']))
result={'status':'failed','mode':os.environ['NUCLEI_INTERFACE_MODE'],'gh1_started':False}
try:
    assembly=next(a for a in System.AppDomain.CurrentDomain.GetAssemblies() if a.GetName().Name=='Nuclei4.GH2')
    result['loaded']=str(assembly.Location)
    result['gpu_assemblies_before']=[str(a.FullName) for a in System.AppDomain.CurrentDomain.GetAssemblies() if a.GetName().Name.startswith(('Vortice.','SharpGen.'))]
    from Grasshopper2.Doc import Document,DocumentIO,SolutionMode,SolutionServer
    from Grasshopper2.Parameters import Connections
    from System.Threading import CancellationTokenSource
    from Eto.Drawing import PointF
    flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic
    def get(o,k):return o.GetType().GetField(k,flags).GetValue(o)
    def solver(doc):return next(o for o in doc.Objects.PrimaryAndSecondary if o.GetType().Name=='SolverGpu')
    def reopen(path):
        before=list(Document.AllDocuments);loader=Document.NewInertDocument()
        if not DocumentIO(loader,False,False,True,False).Open(path,System.Array[Document]([]),None):raise Exception('Open failed')
        return next(d for d in Document.AllDocuments if d.File is not None and str(d.File.Path)==path and d not in before)
    def boolean(p,value):p.Set(System.Array[System.Boolean]([value]));p.Expire()
    def integer(p,value):p.Set(System.Array[System.Int32]([value]));p.Expire()
    script=os.path.join(os.environ['NUCLEI_INTERFACE_TOOLS'],'gh2_approved_presentation.py' if result['mode'].startswith('approvedview') else 'gh2_pan_probe.py' if result['mode']=='panprobe' else 'gh2_async_lifecycle.py' if result['mode']=='panlifecycle' else 'gh2_process_error_03.py')
    if result['mode'].startswith('previewrepair'):script=os.path.join(os.environ['NUCLEI_INTERFACE_TOOLS'],'gh2_preview_repair.py')
    if result['mode'].startswith('panprobe'):script=os.path.join(os.environ['NUCLEI_INTERFACE_TOOLS'],'gh2_pan_probe.py')
    if result['mode']=='gradientmigrate':script=os.path.join(os.environ['NUCLEI_INTERFACE_TOOLS'],'gh2_gradient_mapper_migration.py')
    if result['mode']=='gradientdisplayinspect':script=os.path.join(os.environ['NUCLEI_INTERFACE_TOOLS'],'gh2_gradient_display_inspect.py')
    if result['mode']=='gradientdisplayapi':script=os.path.join(os.environ['NUCLEI_INTERFACE_TOOLS'],'gh2_gradient_display_api.py')
    if result['mode']=='gradientdisplaybuild':script=os.path.join(os.environ['NUCLEI_INTERFACE_TOOLS'],'gh2_gradient_display_build.py')
    if result['mode']=='gradientdisplayverify':script=os.path.join(os.environ['NUCLEI_INTERFACE_TOOLS'],'gh2_gradient_display_verify.py')
    if result['mode'] in ('gradientview','cityview','citypopview'):script=os.path.join(os.environ['NUCLEI_INTERFACE_TOOLS'],'gh2_gradient_view.py')
    if result['mode'] in ('gradientlegendinspect','gradientlegendnative'):script=os.path.join(os.environ['NUCLEI_INTERFACE_TOOLS'],'gh2_gradient_legend_inspect.py')
    exec(compile(open(script).read(),script,'exec'),globals())
except:
    result['reason']=traceback.format_exc()
    System.IO.File.WriteAllText(os.path.join(root,'result.json'),json.dumps(result,indent=2))
    Rhino.RhinoApp.RunScript('_-Exit _Enter',False)
