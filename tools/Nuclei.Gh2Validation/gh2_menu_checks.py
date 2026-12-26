"""GH1 menu parity, old scalar-mode upgrade, and grouped extractor checks in Rhino."""
import shutil
import Grasshopper2
from Eto.Forms import ContextMenu
from GrasshopperIO import IO,Name,IReader,IWriter
from System.IO.Compression import ZipFile
from Grasshopper.Kernel import GH_Document
from Grasshopper.Kernel.Types import GH_Number,GH_Integer,GH_Point,GH_Boolean
from Grasshopper2.Components import Side
from Grasshopper2.Interop import IGH_Component
from Grasshopper2.Parameters.Standard import GenericParameter
from Rhino.Geometry import Point3d,Plane,Vector3d
clr.AddReference('Nuclei4')
from Nuclei4 import ParticleList,ParticleGroup,Particle

SolutionServer.EnableSolutions=False
quick=result['mode']=='menusquick'
types=['Gh2VoxelAttractorPoint','Gh2VoxelAttractorCurve','Gh2VoxelAttractorMesh','Gh2VoxelSelectionUnion','Gh2VoxelSelectionIntersection']
gh1ids=['a0ac8ea3-c26e-4852-8e48-e507d0cc6132','59741edd-30fb-42a7-93cb-26f7dee3e03b','6bb5c231-45a2-4fd8-8698-93da2b8631aa','0e3c0d1c-1057-4f08-9368-a0078a3d9d35','e1c26fa2-35ea-4c83-8f1b-df7d90280196']
def create(name):return System.Activator.CreateInstance(assembly.GetType('Nuclei4.GH2.'+name,True))
def entries(obj):
    menu=ContextMenu();obj.AppendToMenu(menu)
    items=list(menu.Items)
    if [str(i.Text) for i in items]!=['Minimum','Maximum','Average']:raise Exception('Menu order differs from GH1')
    return menu,items
def choose(obj,index):
    # Deterministic output comparisons drive their own solution. The separate
    # UI/Idle check exercises DelayedExpire without a competing manual solve.
    enabled=SolutionServer.EnableSolutions;SolutionServer.EnableSolutions=False
    menu,items=entries(obj)
    try:items[index].Command.Execute()
    finally:SolutionServer.EnableSolutions=enabled
    menu2,items2=entries(obj)
    if [bool(i.Checked) for i in items2]!=[j==index for j in range(3)]:raise Exception('Menu choices not exclusive')
    menu.Dispose();menu2.Dispose()
def read_mode(obj):
    key='DistanceMode' if 'Attractor' in obj.GetType().Name else 'MergeMode'
    from GrasshopperIO.DataBase import Node
    saved=Node.Create(Name('obj'))
    obj.Store(saved)
    return int(saved.FindItem(Name(key)).RawData)
def roundtrip(doc,obj,name):
    destination=os.path.join(root,name+'.ghz');save(doc,destination);doc.Close()
    doc2=reopen(destination);obj2=next(o for o in doc2.Objects.PrimaryAndSecondary if o.GetType().Name==obj.GetType().Name)
    return doc2,obj2
def source_trees(tap,solution):
    from Grasshopper2.Doc import CallStack
    stack=clr.GetClrType(CallStack).GetProperty('Empty',BindingFlags.Static|flags).GetValue(None)
    return list(tap.GetType().GetMethod('GetAllSourceTrees',flags).Invoke(tap,System.Array[object]([solution,stack,System.Array[System.Guid](list(tap.Inputs))])))
def tree_numbers(tap,solution):return [float(p.Item) for tree in source_trees(tap,solution) for p in tree.NonNullPears]
def solve2(doc,*objects):
    for obj in objects:obj.Expire()
    solution=doc.Solution.StartWait(CancellationTokenSource(),SolutionMode.Regular)
    if str(solution.Phase)!='Completed':raise Exception('Tiny menu fixture did not complete: '+str(solution.Phase))
    return solution
def tap(doc,source):
    value=GenericParameter();doc.Objects.Add(value,PointF(1100,300));Connections.Connect(source,value,None);return value

progress('menu choices and save/reopen')
result['menus']=[]
for name in ([] if quick else types):
    for index in range(3):
        obj=create(name);doc=Document.NewInertDocument();doc.Objects.Add(obj,PointF(300,300))
        if len(list(obj.Parameters.Inputs))!=(5 if 'Attractor' in name else 2):raise Exception('Extra mode input remains on '+name)
        if any('Mode' in p.Nomen.Name for p in obj.Parameters.Inputs):raise Exception('Visible mode port remains')
        choose(obj,index);expected=[0,1,2][index] if 'Attractor' in name else [1,2,0][index]
        if read_mode(obj)!=expected:raise Exception('Menu selection did not update stored mode')
        doc,obj=roundtrip(doc,obj,'menu-'+name+'-'+str(index))
        if read_mode(obj)!=expected:raise Exception('Menu selection was not saved')
        menu,items=entries(obj)
        if [bool(i.Checked) for i in items]!=[j==index for j in range(3)]:raise Exception('Reopened menu checks changed')
        menu.Dispose();doc.Close()
        result['menus'].append({'component':name,'choice':['Minimum','Maximum','Average'][index],'status':'pass'})

progress('GH1 menu-state migration including all-false attractors')
table=System.Activator.CreateInstance(assembly.GetType('Nuclei4.GH2.NucleiV4Gh1MigrationTable',True))
migrators=list(table.CreateMigrators());result['gh1_menu_migration']=[]
for name,identifier in zip([] if quick else types,gh1ids):
    for mode in ([0,1,2,-1] if 'Attractor' in name else [0,1,2]):
        old=GH_Document();obj=Grasshopper.Instances.ComponentServer.EmitObject(System.Guid(identifier));old.AddObject(obj,False)
        # Attractors: 0 min, 1 max, 2 avg, -1 none. Merge: 0 avg, 1 min, 2 max.
        min_value=mode==0 if 'Attractor' in name else mode==1
        max_value=mode==1 if 'Attractor' in name else mode==2
        avg_value=mode==2 if 'Attractor' in name else mode==0
        for field,value in (('min',min_value),('max',max_value),('average',avg_value)):setfield(obj,field,System.Boolean(value))
        rule=next(r for r in migrators if str(r.Grasshopper1Id)==identifier)
        migrated=rule.Migrate(IGH_Component(obj))
        if read_mode(migrated)!=mode:raise Exception('GH1 menu choice lost: '+name+' '+str(mode))
        if len(list(migrated.Parameters.Inputs))!=(5 if 'Attractor' in name else 2):raise Exception('GH1 migration added mode port')
        old.Dispose();result['gh1_menu_migration'].append({'component':name,'mode':mode,'status':'pass'})

progress('old GH2 mode inputs converted into menu state')
result['old_mode_inputs']=[]
legacy_inventory=json.loads(System.IO.File.ReadAllText(os.path.join(repo,'development/gh2-validation/scratch','menu-parity-20261202','mode-input-inventory.json')).lstrip(u'\ufeff'))
for path in ([] if quick else sorted(set(r['path'] for r in legacy_inventory))):
    copy=os.path.join(root,'mode-source-'+str(len(result['old_mode_inputs']))+'.ghz');shutil.copyfile(path,copy)
    doc=reopen(copy)
    for row in [r for r in legacy_inventory if r['path']==path]:
        obj=next(o for o in doc.Objects.PrimaryAndSecondary if str(o.InstanceId)==row['componentId'])
        if any('Mode' in p.Nomen.Name for p in obj.Parameters.Inputs):raise Exception('Saved mode input remains visible')
        values=row.get('values') or []
        expected=int(values[0]) if values else 0
        if read_mode(obj)!=expected:raise Exception('Saved mode value changed: '+path)
        result['old_mode_inputs'].append({'source':path,'component':obj.GetType().Name,'mode':expected,'status':'pass'})
    save(doc,os.path.join(root,'menu-upgraded-'+str(len(result['old_mode_inputs']))+'.ghz'));doc.Close()

progress('variable merge inputs and preserved wires')
result['variable_merge']=[]
for name in ([] if quick else types[3:]):
    doc=Document.NewInertDocument();obj=create(name);doc.Objects.Add(obj,PointF(300,300))
    sources=[]
    for i in range(4):
        if i>=2:obj.DoCreateParameter(Side.Input,i,None)
        source=GenericParameter();doc.Objects.Add(source,PointF(100,i*100));Connections.Connect(source,list(obj.Parameters.Inputs)[i],None);sources.append(str(source.InstanceId))
    if len(list(obj.Parameters.Inputs))!=4:raise Exception('Variable voxel input not inserted')
    choose(obj,1)
    doc,obj=roundtrip(doc,obj,'variable-'+name)
    if [[str(s) for s in p.Inputs] for p in obj.Parameters.Inputs]!=[[s] for s in sources]:raise Exception('Variable input wires changed')
    obj.DoRemoveParameter(Side.Input,2,None)
    if len(list(obj.Parameters.Inputs))!=3:raise Exception('Variable input removal failed')
    if [[str(s) for s in p.Inputs] for p in obj.Parameters.Inputs]!=[[sources[i]] for i in (0,1,3)]:raise Exception('Removal shifted semantic wires')
    doc.Close();result['variable_merge'].append({'component':name,'status':'pass'})

progress('tiny GH1/GH2 point-attractor distance outputs')
old=GH_Document();old.Enabled=False
voxel=Grasshopper.Instances.ComponentServer.EmitObject(System.Guid('a3940a4d-9015-411c-9ffa-e38ecc90d394'))
attractor=Grasshopper.Instances.ComponentServer.EmitObject(System.Guid(gh1ids[0]))
old.AddObject(voxel,False);old.AddObject(attractor,False)
from Grasshopper.Kernel.Parameters import Param_Number
reference_tap=Param_Number();reference_tap.CreateAttributes();old.AddObject(reference_tap,False);reference_tap.AddSource(attractor.Params.Output[2])
for i,value in ((1,4),(2,1),(3,1)):
    voxel.Params.Input[i].PersistentData.Clear();voxel.Params.Input[i].PersistentData.Append(GH_Integer(value))
attractor.Params.Input[0].AddSource(voxel.Params.Output[0])
for point in (Point3d(.5,.5,.5),Point3d(3.5,.5,.5)):attractor.Params.Input[1].PersistentData.Append(GH_Point(point))
for i,value in ((2,0),(3,5)):
    attractor.Params.Input[i].PersistentData.Clear();attractor.Params.Input[i].PersistentData.Append(GH_Number(value))
doc=convert.Invoke(None,System.Array[object]([IGH_Document(old),MigrationLevel.Total]))
newattr=next(o for o in doc.Objects.PrimaryAndSecondary if o.GetType().Name==types[0]);probe=tap(doc,list(newattr.Parameters.Outputs)[2])
Grasshopper.Instances.DocumentServer.AddDocument(old);old.Enabled=True;SolutionServer.EnableSolutions=True
result['distance_outputs']=[]
for index in range(3):
    for field,value in (('min',index==0),('max',index==1),('average',index==2)):setfield(attractor,field,System.Boolean(value))
    attractor.ExpireSolution(False);old.NewSolution(True)
    expected=[float(v.Value) for v in attractor.Params.Output[2].VolatileData.AllData(True)]
    choose(newattr,index);solution=solve2(doc,newattr);actual=tree_numbers(probe,solution)
    result['distance_diagnostic']={'gh1_voxel_count':int(voxel.Params.Output[0].VolatileDataCount),'gh1_points':int(attractor.Params.Input[1].VolatileDataCount),'gh1_expected':expected,'gh2_actual':actual,'phase':str(solution.Phase),
        'gh2_voxel_sources':[[str(p.Item.GetType()) for p in t.NonNullPears] for t in source_trees(list(newattr.Parameters.Inputs)[0],solution)],
        'gh2_point_count':sum(len(list(t.NonNullPears)) for t in source_trees(list(newattr.Parameters.Inputs)[1],solution)),
        'parameters':signature(newattr),
        'message_members':[str(m) for m in newattr.GetType().GetMembers(flags) if 'Message' in str(m.Name)]}
    if not expected or len(actual)!=len(expected) or any(abs(a-b)>1e-8 for a,b in zip(actual,expected)):raise Exception('Distance output mismatch '+str(index)+': '+str(expected)+' / '+str(actual))
    result['distance_outputs'].append({'choice':['Minimum','Maximum','Average'][index],'gh1':expected,'gh2':actual,'status':'pass'})
doc.Close();Grasshopper.Instances.DocumentServer.RemoveDocument(old);old.Dispose();SolutionServer.EnableSolutions=False

progress('GH1/GH2 merge arithmetic on differing fields')
result['merge_outputs']=[]
def field_values(value):
    while value is not None and hasattr(value,'Value'):value=value.Value
    method=value.GetType().GetMethod('GetScalarValue',flags)
    return [float(method.Invoke(value,System.Array[object]([System.Int32(2),System.Int32(i)]))) for i in range(4)]
for name,identifier in zip(types[3:],gh1ids[3:]):
    old=GH_Document();old.Enabled=False
    voxel=Grasshopper.Instances.ComponentServer.EmitObject(System.Guid('a3940a4d-9015-411c-9ffa-e38ecc90d394'))
    merge=Grasshopper.Instances.ComponentServer.EmitObject(System.Guid(identifier))
    setters=[Grasshopper.Instances.ComponentServer.EmitObject(System.Guid('6a35ef3b-11f7-4d48-8103-683e82b2dd5d')) for _ in range(2)]
    for obj in [voxel,merge]+setters:old.AddObject(obj,False)
    for i,value in ((1,4),(2,1),(3,1)):
        voxel.Params.Input[i].PersistentData.Clear();voxel.Params.Input[i].PersistentData.Append(GH_Integer(value))
    for i,(setter,value) in enumerate(zip(setters,[2,8])):
        setter.Params.Input[0].AddSource(voxel.Params.Output[0])
        setter.Params.Input[1].PersistentData.Clear();setter.Params.Input[1].PersistentData.Append(GH_Integer(2))
        setter.Params.Input[2].PersistentData.Clear();setter.Params.Input[2].PersistentData.Append(GH_Number(value))
        merge.Params.Input[i].AddSource(setter.Params.Output[0])
    doc=convert.Invoke(None,System.Array[object]([IGH_Document(old),MigrationLevel.Total]))
    newmerge=next(o for o in doc.Objects.PrimaryAndSecondary if o.GetType().Name==name);probe=tap(doc,list(newmerge.Parameters.Outputs)[0])
    Grasshopper.Instances.DocumentServer.AddDocument(old);old.Enabled=True;SolutionServer.EnableSolutions=True
    observed=[]
    for index in range(3):
        for field,value in (('min',index==0),('max',index==1),('average',index==2)):setfield(merge,field,System.Boolean(value))
        merge.ExpireSolution(False);old.NewSolution(True)
        values=list(merge.Params.Output[0].VolatileData.AllData(True))
        if not values:raise Exception('GH1 merge fixture empty')
        expected=field_values(values[0])
        choose(newmerge,index);solution=solve2(doc,newmerge)
        output=[p.Item for tree in source_trees(probe,solution) for p in tree.NonNullPears]
        if not output:raise Exception('GH2 merge fixture empty')
        actual=field_values(output[0])
        if any(abs(a-b)>1e-8 for a,b in zip(actual,expected)):raise Exception('Merge arithmetic mismatch: '+name)
        observed.append(expected[0]);result['merge_outputs'].append({'component':name,'choice':['Minimum','Maximum','Average'][index],'gh1':expected,'gh2':actual,'status':'pass'})
    if len(set(observed))!=3:raise Exception('Merge fixture did not exercise differing values')
    doc.Close();Grasshopper.Instances.DocumentServer.RemoveDocument(old);old.Dispose();SolutionServer.EnableSolutions=False

progress('grouped particle positions')
groups=[ParticleGroup(),ParticleGroup()];particles=ParticleList()
for group,indexes in zip(groups,([1,2],[9])):
    for i in indexes:
        particle=Particle(Plane(Point3d(i,0,0),Vector3d.ZAxis));particle.parentParticleGroup=group;particles.Add(particle)
particles.GetType().GetField('OrderedParticleGroups',flags).SetValue(particles,System.Array[ParticleGroup](groups))
from Grasshopper2.Data import Garden
doc=Document.NewInertDocument();source=GenericParameter();doc.Objects.Add(source,PointF(100,300))
source.PersistentDataWeak=Garden.TreeFromList[object](System.Array[object]([particles]),None,None)
extractor=create('Gh2ExtractParticlePositions');doc.Objects.Add(extractor,PointF(400,300));Connections.Connect(source,list(extractor.Parameters.Inputs)[0],None)
probe=tap(doc,list(extractor.Parameters.Outputs)[0]);SolutionServer.EnableSolutions=True
solution=solve2(doc,extractor);trees=source_trees(probe,solution)
branches=[{'path':[int(path[i]) for i in range(path.Length)],'count':int(twig.ItemCount)} for tree in trees for path,twig in zip(tree.Paths,tree.Twigs)]
raw_trees=[Garden.TreeFromList[Point3d](Grasshopper2.Data.Path(System.Array[System.Int32]([i])),System.Array[Point3d]([Point3d(i,0,0)]),None,None) for i in range(2)]
merged=Garden.MergeITrees(System.Array[Grasshopper2.Data.ITree](raw_trees))
raw_paths=[[int(path[i]) for i in range(path.Length)] for path in merged.Paths]
result['particle_tree_diagnostic']={'merged_paths':raw_paths,'output_branches':branches}
if [b['count'] for b in branches]!=[2,1] or [b['path'][-1] for b in branches]!=[0,1]:raise Exception('Particle group branches flattened: '+str(branches))
legacy=create('ParticlePositions')
if str(legacy.Nomen.Rank)!='Hidden':raise Exception('Legacy duplicate still visible in palette')
from Grasshopper2.Framework import ObjectProxies
proxy=ObjectProxies.FindById(System.Guid('d25a5652-df41-47e4-b330-59c5525376f7'))
if proxy is None or str(proxy.Nomen.Rank)!='Hidden':raise Exception('Registered legacy proxy is not hidden')
result['particle_groups']={'branches':branches,'legacy_rank':str(legacy.Nomen.Rank),'registered_proxy_rank':str(proxy.Nomen.Rank),'status':'pass'}
doc.Close();SolutionServer.EnableSolutions=False

progress('replace starter legacy extractor')
source_path=os.path.join(repo,'development/gh2-validation/scratch','menu-parity-20261202','baseline','Slime_Intro.ghz')
copy=os.path.join(root,'starter-original-copy.ghz');shutil.copyfile(source_path,copy);doc=reopen(copy)
legacy_objects=[o for o in doc.Objects.PrimaryAndSecondary if o.GetType().Name=='ParticlePositions']
if len(legacy_objects)!=1:raise Exception('Expected one legacy starter extractor')
legacy=legacy_objects[0];oldin=list(legacy.Parameters.Inputs)[0];oldout=list(legacy.Parameters.Outputs)[0]
incoming=list(oldin.Inputs);outgoing=list(oldout.Outputs);pivot=legacy.Attributes.Pivot
def edges(document):
    from Grasshopper2.Parameters import IParameter
    return sorted((str(source),str(p.InstanceId)) for p in document.Objects.PrimaryAndSecondary if clr.GetClrType(IParameter).IsInstanceOfType(p) for source in p.Inputs)
before=edges(doc);oldids=(str(oldin.InstanceId),str(oldout.InstanceId))
replacement=create('Gh2ExtractParticlePositions');doc.Objects.Add(replacement,pivot)
replacement.UserName=legacy.UserName
newin=list(replacement.Parameters.Inputs)[0];newout=list(replacement.Parameters.Outputs)[0]
Connections.DisconnectAllInputs(oldin,None)
Connections.DisconnectAllOutputs(oldout,None)
doc.Objects.Remove(legacy)
for identifier in incoming:Connections.Connect(doc.Objects.FindParameter(identifier),newin,None)
for identifier in outgoing:Connections.Connect(newout,doc.Objects.FindParameter(identifier),None)
mapping={oldids[0]:str(newin.InstanceId),oldids[1]:str(newout.InstanceId)}
expected=sorted((mapping.get(a,a),mapping.get(b,b)) for a,b in before)
if edges(doc)!=expected:raise Exception('Starter replacement changed unrelated wires')
doc.Notes='Reset restarts; Run on advances continuously and Run off holds. Solver Iterations supplies the limit. Extract Particle Positions preserves one branch per particle group.'
destination=os.path.join(root,'Slime_Intro.ghz');save(doc,destination);doc.Close();doc=reopen(destination)
if any(o.GetType().Name=='ParticlePositions' for o in doc.Objects.PrimaryAndSecondary):raise Exception('Legacy extractor remains in starter')
if edges(doc)!=expected:raise Exception('Starter replacement wires changed on reopen')
result['starter_replacement']={'path':destination,'incoming_wires':len(incoming),'outgoing_wires':len(outgoing),'topology_preserved':True,'status':'pass'}
doc.Close()

def check_component_parity(doc,old):
    for obj in doc.Objects.PrimaryAndSecondary:
        name=obj.GetType().Name
        if name in types and any('Mode' in p.Nomen.Name for p in obj.Parameters.Inputs):raise Exception('Mode port remains after conversion')
        if name=='ParticlePositions':raise Exception('GH1 conversion uses early duplicate extractor')

progress('menu checks finished')
