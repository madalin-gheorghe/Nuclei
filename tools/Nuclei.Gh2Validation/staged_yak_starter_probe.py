"""Exercise the starter extracted from Yak; not a Yak install or clean profile."""
import os, clr, json, traceback, System, Rhino
from System.Reflection import BindingFlags
root=os.environ['NUCLEI_SAMPLER_GHIO_ROOT']; result={'status':'blocked','scope':'staged Yak starter host sample; not an installation'}
loader=doc=None
try:
    clr.AddReference('Grasshopper2')
    from Grasshopper2.Doc import Document, DocumentIO, SolutionMode, DocumentState
    from System.Threading import CancellationTokenSource
    path=os.path.join(root,'Nuclei4_Slime_Intro.ghz'); prior=list(Document.AllDocuments); loader=Document.NewInertDocument()
    if not DocumentIO(loader,False,False,True,False).Open(path,System.Array[Document]([]),None): raise Exception('packaged starter open failed')
    found=[d for d in Document.AllDocuments if not any(System.Object.ReferenceEquals(d,x) for x in prior) and d.File is not None and str(d.File.Path)==path]
    if len(found)!=1: raise Exception('starter document ambiguous')
    doc=found[0]; objects=list(doc.Objects.PrimaryAndSecondary)
    components=[o for o in objects if str(o.GetType().FullName).startswith('Nuclei4.GH2.') and hasattr(o,'Parameters')]
    result['components']=[str(o.GetType().FullName) for o in components]
    result['wire_count']=sum(len(list(p.Inputs)) for o in components for p in o.Parameters.Inputs)
    if len(components)!=10 or result['wire_count']!=10: raise Exception('starter component/wire count mismatch')
    def unique(name):
        hits=[o for o in components if str(o.GetType().Name)==name]
        if len(hits)!=1: raise Exception('component absent or ambiguous: '+name)
        return hits[0]
    group=unique('SlimeParticleGroup'); solver=unique('SolverGpu'); inputs=list(solver.Parameters.Inputs)
    count=list(list(group.Parameters.Inputs)[2].PersistentDataWeak.NonNullPears)
    reset=list(inputs[4].PersistentDataWeak.NonNullPears)
    result['saved_particle_count']=[int(x.Item) for x in count]; result['saved_reset']=[bool(x.Item) for x in reset]
    result['saved_preview_enabled']=bool(doc.Display.Enabled)
    result['solver_ports']=[{'name':str(p.Nomen.Name),'display':str(p.DisplayName)} for p in inputs]
    if result['saved_particle_count']!=[1000] or result['saved_reset']!=[False] or not result['saved_preview_enabled']: raise Exception('starter saved settings differ')
    if len(inputs)<8: raise Exception('solver port schema incomplete')
    # Native GH2 creates/reset its session on the first solve; initialize with
    # Step off, then request the actual step on a subsequent solution.
    inputs[2].Set(System.Array[System.Boolean]([False])); inputs[3].Set(System.Array[System.Boolean]([False])); inputs[4].Set(System.Array[System.Boolean]([False]))
    inputs[2].Expire(); inputs[3].Expire(); inputs[4].Expire(); solver.Expire()
    doc.State=DocumentState.Active
    fields=BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public
    def read(name):
        f=solver.GetType().GetField(name,fields)
        if f is None: raise Exception('solver field unavailable: '+name)
        return f.GetValue(solver)
    initial=doc.Solution.StartWait(CancellationTokenSource(),SolutionMode.Regular)
    result['initial_phase']=str(initial.Phase); result['initial_iteration']=int(read('iteration'))
    initial_fault=read('gpuFaultMessage')
    if result['initial_phase']!='Completed' or result['initial_iteration']!=0 or initial_fault is not None or read('engine') is None: raise Exception('starter initial reset did not complete')
    inputs[3].Set(System.Array[System.Boolean]([True])); inputs[3].Expire(); solver.Expire()
    solution=doc.Solution.StartWait(CancellationTokenSource(),SolutionMode.Regular)
    effective=[]
    for index in (2,3,4):
        tree=inputs[index].State.Data.Tree(); effective.append([bool(x.Item) for x in tree.NonNullPears])
    result['effective_run_step_reset']=effective
    if effective!=[[False],[True],[False]]: raise Exception('effective run/step/reset differs')
    result['phase']=str(solution.Phase); result['iteration']=int(read('iteration')); fault=read('gpuFaultMessage')
    result['gpu_fault']=None if fault is None else str(fault)
    if result['phase']!='Completed' or result['iteration']!=1 or fault is not None: raise Exception('starter step did not complete')
    preview=unique('Gh2VoxelPreviewComponent'); preview_type=list(preview.Parameters.Inputs)[1].State.Data.Tree()
    result['effective_preview_type']=[int(x.Item) for x in preview_type.NonNullPears]
    if result['effective_preview_type']!=[7]: raise Exception('starter voxel preview is not Type 7')
    Rhino.RhinoDoc.ActiveDoc.Views.Redraw(); view=Rhino.RhinoDoc.ActiveDoc.Views.ActiveView
    bitmap=None if view is None else view.CaptureToBitmap()
    if bitmap is not None:
        from System.Drawing.Imaging import ImageFormat
        result['viewport_capture']=os.path.join(root,'staged-yak-starter-viewport.png'); bitmap.Save(result['viewport_capture'],ImageFormat.Png); bitmap.Dispose()
    result['status']='pass_sample'
    result['limitations']=['Extracted Yak bytes staged in a task-owned Rhino process, not Yak installation or clean profile.',
                           'Viewport bitmap requires visual inspection; capture alone does not establish visibility or parity.',
                           'Only one step and counts checked; package-manager registration/coexistence unverified.']
except: result['reason']=traceback.format_exc()
finally:
    try:
        if doc is not None: doc.Close()
        if loader is not None: loader.Close()
    except: result['status']='blocked'; result['cleanup_error']=traceback.format_exc()
    System.IO.File.WriteAllText(os.path.join(root,'staged-yak-starter-result.json'),json.dumps(result,sort_keys=True,allow_nan=False))
