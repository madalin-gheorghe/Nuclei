"""Semantic interface checks for the revised solver; executed inside Rhino."""
import os, json, glob, traceback, System, clr, Rhino
from System.Reflection import BindingFlags
import Grasshopper
clr.AddReference('GH_IO')
clr.AddReference('GrasshopperIO')
from Grasshopper2.Doc import Document, DocumentIO, FileContents, BackupMethod, SolutionMode, SolutionServer
from Grasshopper2.Doc.Migration import MigrationLevel
from Grasshopper2.Interop import IGH_Document
from Grasshopper2.Parameters import Connections
from System.Threading import CancellationTokenSource
from Eto.Drawing import Size, Colors, ImageFormat, PointF
flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic
convert=clr.GetClrType(DocumentIO).GetMethod('Convert1',BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic)
repo=os.path.dirname(os.path.dirname(os.environ['NUCLEI_INTERFACE_TOOLS']))
def progress(s): System.IO.File.WriteAllText(os.path.join(root,'progress.txt'),s)
def get(o,k): return o.GetType().GetField(k,flags).GetValue(o)
def setfield(o,k,v): o.GetType().GetField(k,flags).SetValue(o,v)
def scalar(value):
    if value is None: return None
    if isinstance(value,(bool,int,float,str)): return value
    return str(value)
def port(p):
    data={ 'name':str(p.Nomen.Name),'short':str(p.DisplayName),'type':str(p.GetType().FullName),'id':str(p.InstanceId),
          'inputs':[str(i) for i in p.Inputs],'outputs':[str(i) for i in p.Outputs] }
    for key in ('Access','Requirement','Modifiers'):
        if hasattr(p,key): data[key.lower()]=str(getattr(p,key))
    if hasattr(p,'PersistentDataWeak'):
        tree=p.PersistentDataWeak
        data['defaults']=[] if tree is None else [scalar(pear.Item) for pear in tree.NonNullPears]
    return data
def signature(o):
    return {'type':str(o.GetType().Name),'id':str(o.InstanceId),'nomen':str(o.Nomen),'name':str(o.Nomen.Name),'display':str(o.DisplayName),'user_name':str(o.UserName),'tab':str(o.Nomen.Chapter),'panel':str(o.Nomen.Section),'rank':str(o.Nomen.Rank),
       'inputs':[port(p) for p in o.Parameters.Inputs],'outputs':[port(p) for p in o.Parameters.Outputs]}
def solver(doc): return next(o for o in doc.Objects.PrimaryAndSecondary if o.GetType().Name=='SolverGpu')
def save(doc,path):
    if not DocumentIO(doc,False,False,True,False).SaveCopy(path,FileContents.Small,getattr(BackupMethod,'None'),None): raise Exception('Save failed '+path)
def reopen(path):
    before=list(Document.AllDocuments); loader=Document.NewInertDocument()
    if not DocumentIO(loader,False,False,True,False).Open(path,System.Array[Document]([]),None): raise Exception('Open failed '+path)
    found=[d for d in Document.AllDocuments if not any(System.Object.ReferenceEquals(d,b) for b in before) and d.File is not None and str(d.File.Path)==path]
    if len(found)!=1: raise Exception('Ambiguous reopened document')
    return found[0]
def boolean(p,value): p.Set(System.Array[System.Boolean]([value]));p.Expire()
def integer(p,value): p.Set(System.Array[System.Int32]([value]));p.Expire()
def pump(seconds):
    end=System.DateTime.UtcNow.AddSeconds(seconds)
    while System.DateTime.UtcNow<end: Rhino.RhinoApp.Wait();System.Threading.Thread.Sleep(10)

progress('public palette inventory')
ledger=json.load(open(os.path.join(repo,'development/gh2-validation/scratch','interfaces-20261202','component-source-inventory.json')))
inventory=[]
for row in ledger:
    t=assembly.GetType('Nuclei4.GH2.'+row['type'],True)
    obj=System.Activator.CreateInstance(t); entry=signature(obj); entry['source']=row
    if row['gh1_id']:
        reference=Grasshopper.Instances.ComponentServer.EmitObject(System.Guid(row['gh1_id']))
        if reference is not None:
            artwork=reference.GetType().GetProperty('Icon',flags).GetValue(reference,None)
            if artwork is not None:artwork.Save(os.path.join(root,'gh1-artwork-'+row['type']+'.png'),System.Drawing.Imaging.ImageFormat.Png)
            if row['type']=='Gh2LegacyPointCharge':
                reference.GetType().GetProperty('Icon',flags).GetValue(reference,None).Save(os.path.join(root,'PointCharge-gh1.png'),System.Drawing.Imaging.ImageFormat.Png)
            entry['gh1_live']={'name':str(reference.Name),'nickname':str(reference.NickName),'category':str(reference.Category),'subcategory':str(reference.SubCategory),
                'inputs':[{'name':str(p.Name),'short':str(p.NickName),'type':str(p.GetType().FullName),'access':str(p.Access),'optional':bool(p.Optional),'defaults':[str(v) for v in p.PersistentData.AllData(True)] if hasattr(p,'PersistentData') else []} for p in reference.Params.Input],
                'outputs':[{'name':str(p.Name),'short':str(p.NickName),'type':str(p.GetType().FullName),'access':str(p.Access)} for p in reference.Params.Output]}
    if obj.Icon is None: raise Exception('Missing icon '+row['type'])
    if obj.GetType().GetProperty('IconInternal',flags).GetValue(obj,None) is None:raise Exception('Fallback icon '+row['type'])
    bitmap=obj.Icon.DrawToBitmap(Size(24,24),1,Colors.Transparent)
    bitmap.Save(os.path.join(root,row['type']+'-24.png'),ImageFormat.Png);bitmap.Dispose()
    inventory.append(entry)
System.IO.File.WriteAllText(os.path.join(root,'palette.json'),json.dumps(inventory,indent=2))
result['palette_count']=len(inventory)

if result['mode']=='gh1gradient':
    script=os.path.join(os.environ['NUCLEI_INTERFACE_TOOLS'],'gh1_gradient_mapper_copy.py')
    exec(compile(open(script).read(),script,'exec'),globals())

if result['mode']=='savedrun':
    script=os.path.join(os.environ['NUCLEI_INTERFACE_TOOLS'],'gh2_saved_run_check.py')
    exec(compile(open(script).read(),script,'exec'),globals())

if result['mode'] in ('processerror01','processerror02','processerror03','previewlayer2d','previewlayer3d'):
    script=os.path.join(os.environ['NUCLEI_INTERFACE_TOOLS'],'gh2_process_error_03.py')
    exec(compile(open(script).read(),script,'exec'),globals())

if result['mode'] in ('previewlayers','previewlayersreverse'):
    script=os.path.join(os.environ['NUCLEI_INTERFACE_TOOLS'],'gh2_preview_layer_check.py')
    exec(compile(open(script).read(),script,'exec'),globals())

if result['mode'] in ('layoutpilot','layoutcheck'):
    script=os.path.join(os.environ['NUCLEI_INTERFACE_TOOLS'],'gh2_slime_layout_review.py')
    exec(compile(open(script).read(),script,'exec'),globals())

if result['mode'] in ('groupinspect','groupcolours','particleyellow'):
    script=os.path.join(os.environ['NUCLEI_INTERFACE_TOOLS'],'gh2_group_colour_review.py')
    exec(compile(open(script).read(),script,'exec'),globals())

if result['mode'] in ('networkinspect','networklayout','networkspacing','userlayoutcheck','complexinspect','complexlayout','growthinspect','growthlayout','growth2inspect','growth2layout','populationsinspect','populationslayout','gradientinspect','gradientlayout','cityinspect','citylayout','citypopinspect','citypoplayout'):
    script=os.path.join(os.environ['NUCLEI_INTERFACE_TOOLS'],'gh2_network_layout_review.py')
    exec(compile(open(script).read(),script,'exec'),globals())

if result['mode'] in ('menus','menusquick','menuall'):
    script=os.path.join(os.environ['NUCLEI_INTERFACE_TOOLS'],'gh2_menu_checks.py')
    exec(compile(open(script).read(),script,'exec'),globals())

if result['mode']=='labels':
    from System.IO.Compression import ZipFile
    from GrasshopperIO import IO,Name,IReader
    expected={'ConstructVoxels':('out',0,'Output Voxels'),'ParticleTrailPreview':('in',0,'Particles')}
    for row in inventory:
        if row['type'] in expected:
            side,index,name=expected[row['type']]
            if row['outputs' if side=='out' else 'inputs'][index]['name']!=name:raise Exception('Constructor label mismatch '+row['type'])
    source=os.path.join(repo,'tools','Nuclei.Gh2Validation','Fixtures','Solver_RunLast_Slime_Intro.ghz')
    archive_zip=ZipFile.OpenRead(source);stream=archive_zip.GetEntry('Document.root').Open()
    node=IO.ReadNodeFromStream(stream,None);stream.Dispose();archive_zip.Dispose()
    checked=[]
    for blob in node.FindNode(Name('Objects')).Nodes:
        type_item=blob.FindItem(Name('name'))
        type_name=str(type_item.RawData) if type_item is not None else ''
        short=type_name.split('.')[-1]
        if short not in expected:continue
        side,index,name=expected[short];saved=blob.FindNode(Name('obj'))
        oldport=saved.FindNode(Name('Parameters')).FindNode(Name(side)).FindNode(Name('i',index))
        instance=assembly.GetType(type_name,True).GetConstructor(System.Array[System.Type]([clr.GetClrType(IReader)])).Invoke(System.Array[object]([saved]))
        p=list(instance.Parameters.Outputs if side=='out' else instance.Parameters.Inputs)[index]
        if str(p.Nomen.Name)!=name:raise Exception('Reopened label mismatch '+short)
        if str(p.InstanceId)!=str(oldport.FindItem(Name('id')).RawData):raise Exception('Label correction changed port identity')
        for direction in ('Inputs','Outputs'):
            ids=oldport.FindNode(Name(direction)).FindItem(Name('Ids'))
            oldids=[] if ids is None else [str(i) for i in ids.RawData]
            if [str(i) for i in getattr(p,direction)]!=oldids:raise Exception('Label correction changed wires')
        checked.append({'component':short,'side':side,'label':name,'same_id_and_wires':True})
    if len(checked)!=2:raise Exception('Saved label fixtures unavailable')
    result['label_parity']=checked

if result['mode'] in ('audit','all','menuall'):
    SolutionServer.EnableSolutions=False
    from GH_IO.Serialization import GH_Archive
    from Grasshopper.Kernel import GH_Document
    result['conversions']=[]
    for source in sorted(glob.glob(os.path.join(repo,'examples','v4','*.gh'))):
        name=os.path.splitext(os.path.basename(source))[0];progress('convert '+name)
        case={'name':name}
        old=None;new=None
        try:
            archive=GH_Archive()
            if not archive.ReadFromFile(source):raise Exception('Read GH1 failed')
            old=GH_Document()
            if not archive.ExtractObject(old,'Definition'):raise Exception('Extract GH1 failed')
            old.Enabled=False
            oldsolver=next(o for o in old.Objects if o.GetType().FullName=='Nuclei4.SolverGPU')
            case['gh1_solver_inputs']=[{'name':p.Name,'sources':[str(s.InstanceGuid) for s in p.Sources]} for p in oldsolver.Params.Input]
            new=convert.Invoke(None,System.Array[object]([IGH_Document(old),MigrationLevel.Total]))
            s=solver(new); sig=signature(s);case['converted']=sig
            if [p['name'] for p in sig['inputs']]!=['Reset','Run','Voxels','Particles','Solver Settings']:raise Exception('Wrong input layout')
            if [p['name'] for p in sig['outputs']]!=['Output Particles','Output Voxels','GPU Status']:raise Exception('Wrong output layout')
            for i,p in enumerate(oldsolver.Params.Input):
                if len(p.Sources)!=len(list(list(s.Parameters.Inputs)[(0,2,3,4)[i]].Inputs)):raise Exception('Lost semantic input '+p.Name)
                # Check the producing component type as well as wire counts;
                # a settings wire must never be accepted as a particle wire.
                expected_types={r['gh1_id']:r['type'] for r in ledger if r.get('gh1_id')}
                for oldsource,newsource in zip(p.Sources,list(list(s.Parameters.Inputs)[(0,2,3,4)[i]].Inputs)):
                    owner=next((o for o in old.Objects if hasattr(o,'Params') and any(v.InstanceGuid==oldsource.InstanceGuid for v in o.Params.Output)),None)
                    expected=expected_types.get(str(owner.ComponentGuid)) if owner is not None else None
                    if expected:
                        actual=new.Objects.FindParameter(newsource).ParentObject
                        if actual is None or actual.GetType().Name!=expected:raise Exception('Wrong semantic producer for '+p.Name+': expected '+expected)
            if not bool(get(s,'gh1ExternalSolutions')):raise Exception('Locked-timer example started continuous mode')
            destination=os.path.join(root,name+'.interfaces.ghz');save(new,destination);new.Close();new=None
            new=reopen(destination); sig2=signature(solver(new));case['reopened']=sig2
            for side in ('inputs','outputs'):
                for a,b in zip(sig[side],sig2[side]):
                    if any(a[k]!=b[k] for k in ('id','name','inputs','outputs')):raise Exception('Reopen changed semantic endpoints')
            case['status']='pass'
            if result['mode']=='menuall':
                check_component_parity(new,old)
        except Exception:case['status']='failed';case['reason']=traceback.format_exc()
        finally:
            if new is not None:new.Close()
            if old is not None:old.Dispose()
        result['conversions'].append(case)
        System.IO.File.WriteAllText(os.path.join(root,'conversion-progress.json'),json.dumps(result['conversions'],indent=2))
    if len(result['conversions'])!=18 or any(c['status']!='pass' for c in result['conversions']):raise Exception('18-definition structure/reopen check failed')

if result['mode'] in ('upgrade','all'):
    import shutil
    SolutionServer.EnableSolutions=False
    progress('old GH2 upgrades on copies')
    inventory_path=os.path.join(repo,'development/gh2-validation/scratch','interfaces-20261202','solver-archive-inventory.json')
    archive_inventory=json.loads(System.IO.File.ReadAllText(inventory_path).lstrip(u'\ufeff'))
    primary=[r for r in archive_inventory['solvers'] if r['path'].startswith(os.path.join(repo,'development/gh2-layouts/scratch')+os.sep) or r['path'].startswith(os.path.join(repo,'src/v4','Nuclei4.GH2','Examples')+os.sep)]
    # Exercise the reader constructor directly so archive loader recovery cannot
    # hide a schema exception behind a missing-object placeholder.
    from System.IO.Compression import ZipFile
    from GrasshopperIO import IO, Name, IReader
    source=next(r['path'] for r in primary if r['path'].endswith('Nuclei4_Slime_Intro_Type7.ghz'))
    archive_zip=ZipFile.OpenRead(source)
    stream=archive_zip.GetEntry('Document.root').Open()
    node=IO.ReadNodeFromStream(stream,None);stream.Dispose();archive_zip.Dispose()
    objects_node=node.FindNode(Name('Objects'))
    solver_node=next(b.FindNode(Name('obj')) for b in objects_node.Nodes if any(str(i.Value.RawData)=='Nuclei4.GH2.SolverGpu' for i in b.Items))
    try:
        direct=assembly.GetType('Nuclei4.GH2.SolverGpu').GetConstructor(System.Array[System.Type]([clr.GetClrType(IReader)])).Invoke(System.Array[object]([solver_node]))
        result['direct_upgrade']=signature(direct)
    except Exception as error:
        result['direct_upgrade_error']=str(getattr(error,'clsException',error))
        if hasattr(error,'clsException'):result['direct_upgrade_error']=error.clsException.ToString()
        raise
    # Include historical wired Max and Pause cases as compatibility fixtures.
    for label,index in (('Max',5),('Pause',6)):
        for r in archive_inventory['solvers']:
            obj=r['blob']['nodes'][0]
            params=next(n for n in obj['nodes'] if n['name']=='Parameters')
            ins2=next(n for n in params['nodes'] if n['name']=='in')['nodes']
            wire_node=next(n for n in ins2[index]['nodes'] if n['name']=='Inputs')
            if any(i['name']=='Ids' and len(i['value'])>0 for i in wire_node['items']):primary.append(r);break
    result['upgrades']=[]
    for index,row in enumerate(primary):
        source=row['path'];progress('upgrade '+os.path.basename(source))
        copy=os.path.join(root,'old-copy-'+str(index)+'.ghz');shutil.copyfile(source,copy)
        doc=None
        try:
            doc=reopen(copy);s=solver(doc);pump(0.5)
            # Rhino's Idle event is not emitted while this Python command owns
            # the command loop. Invoke the same deferred handler after loading.
            if get(s,'legacyMaximum') is not None:
                s.GetType().GetMethod('UpgradeMaximumOnIdle',flags).Invoke(s,System.Array[object]([None,System.EventArgs.Empty]))
            oldobj=row['blob']['nodes'][0];params=next(n for n in oldobj['nodes'] if n['name']=='Parameters')
            prior_in=next(n for n in params['nodes'] if n['name']=='in')['nodes']
            prior_out=next(n for n in params['nodes'] if n['name']=='out')['nodes']
            sig=signature(s)
            def saved_id(node):return next(i['value'] for i in node['items'] if i['name']=='id')
            for newindex,oldindex in enumerate((4,2,0,1,7)):
                if sig['inputs'][newindex]['id']!=saved_id(prior_in[oldindex]):raise Exception('Shared input identity changed')
                oldwire=next(n for n in prior_in[oldindex]['nodes'] if n['name']=='Inputs')
                ids=next((i['value'] for i in oldwire['items'] if i['name']=='Ids'),[])
                actual=sig['inputs'][newindex]['inputs']
                if actual[:len(ids)]!=ids:raise Exception('Shared input sources changed')
                if newindex!=4 and actual!=ids:raise Exception('Unexpected additional shared input source')
                for added in actual[len(ids):]:
                    owner=doc.Objects.FindParameter(System.Guid(added)).ParentObject
                    if owner.GetType().Name!='Gh2Iterations':raise Exception('Max did not become a settings component')
            for newindex,oldindex in enumerate((1,0,3)):
                if sig['outputs'][newindex]['id']!=saved_id(prior_out[oldindex]):raise Exception('Shared output identity changed')
            if get(s,'legacyMaximum') is not None:raise Exception('Legacy Max not moved to settings: '+str(get(s,'interfaceUpgradeIssue')))
            issue=str(get(s,'interfaceUpgradeIssue') or '')
            limits=[signature(o) for o in doc.Objects.PrimaryAndSecondary if o.GetType().Name=='Gh2Iterations']
            target=os.path.join(root,'upgraded-'+str(index)+'.ghz');save(doc,target);doc.Close();doc=None
            doc=reopen(target);s2=solver(doc)
            if str(get(s2,'interfaceUpgradeIssue') or '')!=issue:raise Exception('Compatibility issue was not persisted')
            result['upgrades'].append({'source':source,'copy':target,'status':'pass','issue':issue,'solver':sig,'settings_components':limits})
            if source.endswith('Nuclei4_Slime_Intro_Type7.ghz'):
                doc.Notes='Nuclei V4 slime intro. Reset=True restarts; return Reset=False. Run=True runs continuously; Run=False holds state. Set the limit through Solver Iterations and Solver Settings. GPU Status includes the current iteration.'
                save(doc,os.path.join(root,'Nuclei4_Slime_Intro_Interfaces.ghz'))
        except Exception:
            result['upgrades'].append({'source':source,'status':'failed','reason':traceback.format_exc()})
        finally:
            if doc is not None:doc.Close()
        System.IO.File.WriteAllText(os.path.join(root,'upgrade-progress.json'),json.dumps(result['upgrades'],indent=2))
    if any(c['status']!='pass' for c in result['upgrades']):raise Exception('Old GH2 upgrade failed')

if result['mode'] in ('upgrade','all'):
    import shutil
    from System.IO.Compression import ZipFile
    from GrasshopperIO import IO,Name
    SolutionServer.EnableSolutions=False
    progress('five-port Run-last compatibility')
    source=os.path.join(repo,'tools','Nuclei.Gh2Validation','Fixtures','Solver_RunLast_Slime_Intro.ghz')
    archive_zip=ZipFile.OpenRead(source);stream=archive_zip.GetEntry('Document.root').Open()
    node=IO.ReadNodeFromStream(stream,None);stream.Dispose();archive_zip.Dispose()
    oldnode=next(b.FindNode(Name('obj')) for b in node.FindNode(Name('Objects')).Nodes if any(str(i.Value.RawData)=='Nuclei4.GH2.SolverGpu' for i in b.Items))
    oldports=list(oldnode.FindNode(Name('Parameters')).FindNode(Name('in')).Nodes)
    copy=os.path.join(root,'five-port-source-copy.ghz');shutil.copyfile(source,copy)
    doc=reopen(copy);sig=signature(solver(doc))
    for newindex,oldindex in enumerate((0,4,1,2,3)):
        prior=oldports[oldindex]
        if sig['inputs'][newindex]['id']!=str(prior.FindItem(Name('id')).RawData):raise Exception('Run-last upgrade changed input identity')
        wire=prior.FindNode(Name('Inputs')).FindItem(Name('Ids'))
        ids=[] if wire is None else [str(i) for i in wire.RawData]
        if sig['inputs'][newindex]['inputs']!=ids:raise Exception('Run-last upgrade changed semantic wires')
    target=os.path.join(root,'five-port-upgraded.ghz');save(doc,target);doc.Close()
    doc=reopen(target)
    reopened=signature(solver(doc))['inputs']
    for before,after in zip(sig['inputs'],reopened):
        if any(before.get(k)!=after.get(k) for k in ('id','name','short','type','access','requirement','defaults','inputs','outputs')):raise Exception('Five-port round trip changed semantic inputs')
    doc.Close();result['five_port_upgrade']={'status':'pass','input_order':[p['name'] for p in sig['inputs']]}

if result['mode'] in ('runtime','normal','visual','all'):
    progress('tiny native Run lifecycle')
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Types import GH_Integer,GH_Boolean,GH_Point
    from Rhino.Geometry import Point3d
    old=GH_Document()
    objects=[Grasshopper.Instances.ComponentServer.EmitObject(System.Guid(g)) for g in ('a3940a4d-9015-411c-9ffa-e38ecc90d394','24ede5e7-2957-4f98-8f83-80c6f5dfd31f','e794ab27-6d27-4107-929f-b88e16209976','117cfcd7-ca25-4b01-8d76-688e2661ebb6')]
    for obj in objects:old.AddObject(obj,False)
    voxel,group,oldsolver,limit=objects
    for i in (1,2):voxel.Params.Input[i].PersistentData.Clear();voxel.Params.Input[i].PersistentData.Append(GH_Integer(16))
    group.Params.Input[0].AddSource(voxel.Params.Output[0]);group.Params.Input[1].PersistentData.Append(GH_Point(Point3d(4.5,4.5,0.5)))
    oldsolver.Params.Input[0].PersistentData.Append(GH_Boolean(True));oldsolver.Params.Input[1].AddSource(voxel.Params.Output[0]);oldsolver.Params.Input[2].AddSource(group.Params.Output[0]);oldsolver.Params.Input[3].AddSource(limit.Params.Output[0])
    new=convert.Invoke(None,System.Array[object]([IGH_Document(old),MigrationLevel.Total]));s=solver(new)
    # Native mode has no external-solution migration flag.
    setfield(s,'gh1ExternalSolutions',System.Boolean(False));setfield(s,'gh1SolutionSemantics',System.Boolean(False))
    ins=list(s.Parameters.Inputs);lit=next(o for o in new.Objects.PrimaryAndSecondary if o.GetType().Name=='Gh2Iterations')
    integer(list(lit.Parameters.Inputs)[0],20);lit.Expire()
    def solve():
        s.Expire();sol=new.Solution.StartWait(CancellationTokenSource(),SolutionMode.Regular)
        if str(sol.Phase)!='Completed' or get(s,'gpuFaultMessage') is not None:raise Exception('Solver failed '+str(sol.Phase)+' '+str(get(s,'gpuFaultMessage')))
        return int(get(s,'iteration'))
    SolutionServer.EnableSolutions=True
    boolean(ins[0],True);boolean(ins[1],False)
    if solve()!=0 or get(s,'engine') is None:raise Exception('Reset failed')
    boolean(ins[0],False);boolean(ins[1],True)
    if solve()!=1:raise Exception('Run should advance exactly once per solution')
    boolean(ins[1],False)
    before_engine=get(s,'engine');before_field=get(s,'outputField');before_particles=get(get(s,'snapshot'),'Particles')
    held=solve();pump(0.3)
    for _ in range(3):
        if solve()!=held:raise Exception('Held state advanced')
    if not System.Object.ReferenceEquals(before_engine,get(s,'engine')) or not System.Object.ReferenceEquals(before_field,get(s,'outputField')) or not System.Object.ReferenceEquals(before_particles,get(get(s,'snapshot'),'Particles')):raise Exception('Run off replaced state')
    integer(list(lit.Parameters.Inputs)[0],3);lit.Expire();boolean(ins[1],True);solve();pump(0.5)
    # Dispatch the deferred continuation after the synchronous host command's
    # solution, exactly as Rhino Idle does after normal interactive solutions.
    if int(get(s,'iteration'))<3:
        s.GetType().GetMethod('ContinueOnIdle',flags).Invoke(s,System.Array[object]([None,System.EventArgs.Empty]));pump(0.5)
    if int(get(s,'iteration'))!=3:raise Exception('Solver Iterations did not stop at 3: '+str(get(s,'iteration')))
    label=str(s.Label)
    if '\nIteration: 3' not in label:raise Exception('Missing multiline iteration label')
    if solve()!=3:raise Exception('At-limit solver advanced')
    result['lifecycle']={'held_iteration':held,'limit_iteration':int(get(s,'iteration')),'label':label,'same_session_and_outputs_while_held':True,'limit_component':str(lit.Nomen.Name)}
    boolean(ins[0],True);boolean(ins[1],False)
    if solve()!=0:raise Exception('Reset after limit failed')
    boolean(ins[0],False)
    setfield(s,'gh1SolutionSemantics',System.Boolean(True));setfield(s,'gh1ExternalSolutions',System.Boolean(True))
    sequence=[solve(),solve(),solve(),solve()];pump(0.3)
    if sequence!=[1,2,3,3] or int(get(s,'iteration'))!=3:raise Exception('Migrated external solutions advanced twice or scheduled a run')
    result['external_solutions']={'iterations':sequence,'no_continuous_schedule':not bool(get(s,'runAfterSolution'))}
    setfield(s,'gh1SolutionSemantics',System.Boolean(False));setfield(s,'gh1ExternalSolutions',System.Boolean(False))
    boolean(ins[1],False);solve()
    save(new,os.path.join(root,'native-limit-3.ghz'))
    if result['mode']=='visual':
        progress('visual fixture and packaged starter')
        from Grasshopper2.UI import Editor
        from Grasshopper2.Parameters.Standard import BooleanParameter
        from Grasshopper2.Parameters.Special import DataPanelObject
        objects2=[o for o in new.Objects.PrimaryAndSecondary if hasattr(o,'Parameters')]
        positions={'ConstructVoxels':(150,300),'SlimeParticleGroup':(440,300),'SolverGpu':(800,300),'Gh2Iterations':(440,510)}
        for obj in objects2:
            if obj.GetType().Name in positions:
                x,y=positions[obj.GetType().Name];obj.Attributes.Pivot=PointF(x,y)
        for index,label,y in ((0,'Reset',120),(1,'Run',190)):
            control=BooleanParameter();control.UserName=label;control.Set(System.Array[System.Boolean]([False]));new.Objects.Add(control,PointF(610,y));Connections.Connect(control,ins[index],None)
        panel=DataPanelObject();new.Objects.Add(panel,PointF(1100,300));Connections.Connect(list(s.Parameters.Outputs)[2],panel,None)
        panel.ShowPaths=False;panel.ShowIndices=False;panel.ShowTypes=False
        solve()
        Editor.Instance.Documents.Push(new,None)
        canvas=Editor.Instance.Canvas
        from Eto.Drawing import RectangleF
        bitmap=canvas.DrawToBitmap(RectangleF(0,0,1400,680),1400,680,True,True,True)
        bitmap.Save(os.path.join(root,'solver-canvas.png'),ImageFormat.Png);bitmap.Dispose()
        result['visual_canvas']=os.path.join(root,'solver-canvas.png')
        result['panel_values']=[scalar(p.Item) for p in panel.PersistentDataWeak.NonNullPears] if hasattr(panel,'PersistentDataWeak') else []
        source=os.path.join(repo,'src/v4','Nuclei4.GH2','Examples','Slime_Intro.ghz')
        import shutil
        copy=os.path.join(root,'starter-source-copy.ghz');shutil.copyfile(source,copy)
        starter=reopen(copy)
        starter.Notes='Reset=True restarts; return Reset=False. Run=True runs continuously; Run=False holds state. Set the iteration limit through Solver Iterations and Solver Settings. GPU Status includes the current iteration.'
        ss=solver(starter)
        if get(ss,'legacyMaximum') is not None:raise Exception('Starter still has legacy Max')
        for obj in starter.Objects.PrimaryAndSecondary:
            if hasattr(obj,'Nomen') and any(term in str(obj.Nomen.Name).lower() for term in ('gh2','grasshopper2','nuclei4','nuclei v4')):raise Exception('Versioned starter display name '+str(obj.Nomen.Name))
        save(starter,os.path.join(root,'Slime_Intro.ghz'));starter.Close()
        Editor.Instance.Documents.Push(new,None)
        save(new,os.path.join(root,'solver-review.ghz'))
        result['starter']='Slime_Intro.ghz'
    elif result['mode']=='normal':
        # Return control to Rhino's real command/Idle loop. No direct scheduler
        # or Max-upgrade handler invocation in this acceptance check.
        import shutil
        copy=os.path.join(root,'normal-old-starter-copy.ghz')
        shutil.copyfile(os.path.join(repo,'src/v4','Nuclei4.GH2','Examples','Nuclei4_Slime_Intro_Type7.ghz'),copy)
        legacydoc=reopen(copy);legacysolver=solver(legacydoc)
        boolean(ins[0],True);boolean(ins[1],False);solve()
        result['_deferred']=True
        result['normal_idle']={'states':[]}
        normal={'phase':0,'deadline':System.DateTime.UtcNow.AddSeconds(15),'held_at':None}
        def finish(error=None):
            Rhino.RhinoApp.Idle-=normal_idle
            result['status']='pass' if error is None else 'failed'
            if error:result['normal_idle']['reason']=error
            result.pop('_deferred',None)
            System.IO.File.WriteAllText(os.path.join(root,'result.json'),json.dumps(result,indent=2))
            for doc in list(Document.AllDocuments):doc.Close()
            Rhino.RhinoApp.RunScript('_-Exit _Enter',False)
        def start():
            s.Expire();new.Solution.Start(SolutionMode.Regular)
        def normal_idle(sender,event):
            try:
                if System.DateTime.UtcNow>normal['deadline']:raise Exception('Native Idle lifecycle timed out')
                if new.Solution.State.CurrentlyRunning is not None:return
                i=int(get(s,'iteration'));phase=normal['phase']
                if phase==0:
                    if get(legacysolver,'legacyMaximum') is not None:return
                    if get(legacysolver,'interfaceUpgradeIssue'):raise Exception('Normal Max upgrade fault')
                    result['normal_idle']['old_max_materialized']=True
                    if i!=0:raise Exception('Normal reset is not zero')
                    result['normal_idle']['states'].append(['Reset',i])
                    boolean(ins[0],False);boolean(ins[1],True);normal['phase']=1;start()
                elif phase==1 and i>=1:
                    if i!=1:raise Exception('Native Run advanced twice before hold')
                    normal['engine']=get(s,'engine');normal['field']=get(s,'outputField');normal['particles']=get(get(s,'snapshot'),'Particles')
                    boolean(ins[1],False);normal['phase']=2;start()
                elif phase==2:
                    if i!=1:raise Exception('Run off advanced or reset state')
                    if not System.Object.ReferenceEquals(normal['engine'],get(s,'engine')) or not System.Object.ReferenceEquals(normal['field'],get(s,'outputField')) or not System.Object.ReferenceEquals(normal['particles'],get(get(s,'snapshot'),'Particles')):raise Exception('Run off replaced state')
                    if normal['held_at'] is None:normal['held_at']=System.DateTime.UtcNow
                    if (System.DateTime.UtcNow-normal['held_at']).TotalSeconds<0.25:return
                    result['normal_idle']['states'].append(['Held',i]);normal['phase']=3;boolean(ins[1],True);start()
                elif phase==3 and i>=3:
                    if i!=3:raise Exception('Native settings cap overran 3')
                    result['normal_idle']['states'].append(['Complete',i]);normal['phase']=4;normal['held_at']=System.DateTime.UtcNow
                elif phase==4:
                    if i!=3:raise Exception('Native solver advanced at the limit')
                    if (System.DateTime.UtcNow-normal['held_at']).TotalSeconds>=0.25:finish()
            except Exception:finish(traceback.format_exc())
        Rhino.RhinoApp.Idle+=normal_idle
    else:new.Close()
    old.Dispose()
    if result['mode']!='normal':SolutionServer.EnableSolutions=False

progress('finished')
