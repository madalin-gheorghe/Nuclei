"""Save/reopen a disposable Type 7 starter copy; no source or autosave edits."""
import os, clr, json, traceback, System, Rhino
from System.Reflection import BindingFlags
root=os.environ['NUCLEI_SAMPLER_GHIO_ROOT']; result={'status':'blocked','scope':'task-owned starter Type 7 copy'}
loader=second_loader=doc=None
try:
    clr.AddReference('Grasshopper2')
    from Grasshopper2.Doc import Document, DocumentIO, SolutionMode, DocumentState, FileContents, BackupMethod
    from Grasshopper2.Parameters import IParameter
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
    parameter_type=clr.GetClrType(IParameter)
    def graph_state(d):
        all_objects=list(d.Objects.PrimaryAndSecondary)
        return {'ids':sorted(str(x.InstanceId)+'|'+str(x.GetType().FullName) for x in all_objects),
                'ordered_inputs':{str(x.InstanceId):[str(y) for y in x.Inputs] for x in all_objects if parameter_type.IsInstanceOfType(x) and len(list(x.Inputs))}}
    before=graph_state(doc); preview=unique('Gh2VoxelPreviewComponent'); preview_input=list(preview.Parameters.Inputs)[1]
    prior_tree=preview_input.PersistentDataWeak
    result['type_input_before']={'sources':[str(x) for x in preview_input.Inputs],
        'saved':[] if prior_tree is None else [int(x.Item) for x in prior_tree.NonNullPears]}
    if result['type_input_before']['sources']: raise Exception('preview Type has a connected source; refusing to replace wiring')
    preview_input.Set(System.Array[System.Int32]([7])); preview_input.Expire(); preview.Expire()
    saved=[int(x.Item) for x in preview_input.PersistentDataWeak.NonNullPears]
    if saved!=[7] or graph_state(doc)!=before: raise Exception('Type 7 save value or graph structure differs')
    destination=os.path.join(root,'Nuclei4_Slime_Intro_TYPE7_REVIEW.ghz')
    if not DocumentIO(doc,False,False,True,False).SaveCopy(destination,FileContents.Small,getattr(BackupMethod,'None'),None): raise Exception('Type 7 SaveCopy failed')
    doc.Close(); doc=None; prior=list(Document.AllDocuments); second_loader=Document.NewInertDocument()
    if not DocumentIO(second_loader,False,False,True,False).Open(destination,System.Array[Document]([]),None): raise Exception('Type 7 reopen failed')
    found=[d for d in Document.AllDocuments if not any(System.Object.ReferenceEquals(d,x) for x in prior) and d.File is not None and str(d.File.Path)==destination]
    if len(found)!=1: raise Exception('Type 7 reopened document ambiguous')
    doc=found[0]
    if graph_state(doc)!=before: raise Exception('Type 7 reopened graph identity or ordered wires changed')
    objects=list(doc.Objects.PrimaryAndSecondary); components=[o for o in objects if str(o.GetType().FullName).startswith('Nuclei4.GH2.') and hasattr(o,'Parameters')]
    preview=unique('Gh2VoxelPreviewComponent'); saved=[int(x.Item) for x in list(preview.Parameters.Inputs)[1].PersistentDataWeak.NonNullPears]
    if saved!=[7]: raise Exception('Type 7 did not survive reopen')
    result['type_saved_reopened']=saved; result['review_path']=destination
    solver=unique('SolverGpu'); inputs=list(solver.Parameters.Inputs)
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
        result['viewport_capture']=os.path.join(root,'starter-type7-viewport.png'); bitmap.Save(result['viewport_capture'],ImageFormat.Png); bitmap.Dispose()
    result['status']='pass_sample'
    result['limitations']=['Task-owned modified starter copy; source example and autosave remain unchanged.',
                           'Extracted Yak bytes staged in a task-owned Rhino process, not Yak installation or clean profile.',
                           'Viewport bitmap requires visual inspection; capture alone does not establish visibility or parity.',
                           'Only one step and counts checked; package-manager registration/coexistence unverified.']
except: result['reason']=traceback.format_exc()
finally:
    try:
        if doc is not None: doc.Close()
        if second_loader is not None: second_loader.Close()
        if loader is not None: loader.Close()
    except: result['status']='blocked'; result['cleanup_error']=traceback.format_exc()
    System.IO.File.WriteAllText(os.path.join(root,'starter-type7-copy-result.json'),json.dumps(result,sort_keys=True,allow_nan=False))
