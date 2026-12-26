"""User-authorized07 image mapper replacement, saved separately before layout."""
from Grasshopper2.Doc import FileContents,BackupMethod
SolutionServer.EnableSolutions=False
e=os.path.join(repo,'development/gh2-validation/scratch','layout-07-review-20261203')
rows=json.load(open(os.path.join(e,'native-conversion.json')))
doc=reopen(os.path.join(e,'07-conversion-before.ghz'))
objects={str(o.InstanceId):o for o in doc.Objects.PrimaryAndSecondary}
def item(i):return objects[rows[i]['id']]
mapper=System.Activator.CreateInstance(assembly.GetType('Nuclei4.GH2.Gh2VoxelImageMapper',True))
extractor=System.Activator.CreateInstance(assembly.GetType('Nuclei4.GH2.Gh2ExtractVoxelValues',True))
mapper.UserName='Image Mapper for Voxels';extractor.UserName='Mapped Values'
tree_paths=System.Activator.CreateInstance(item(159).GetType().Assembly.GetType('DataComponents.List.TreePaths',True))
tree_paths.UserName='Tree Paths'
doc.Objects.Add(tree_paths,item(161).Attributes.Pivot)
doc.Objects.Add(mapper,PointF(2302,338));doc.Objects.Add(extractor,PointF(4511,1600))
asset=os.path.join(repo,'development/gh2-layouts/scratch','07_Gradient_Map_Layout_Review','Assets','07-gradient-image.png')
mapper.GetType().GetMethod('ImportEmbeddedImage',flags).Invoke(mapper,System.Array[object]([System.IO.File.ReadAllBytes(asset),'07-gradient-image.png']))
removed=[100,101,102,103,104,105,107,108,112,161,186]
removed_ids=[str(item(i).InstanceId) for i in removed]
all_removed_ids=[]
for i in removed:
    o=item(i);all_removed_ids.append(str(o.InstanceId))
    if hasattr(o,'Parameters'):all_removed_ids.extend(str(p.InstanceId) for p in list(o.Parameters.Inputs)+list(o.Parameters.Outputs))
for o in list(doc.Objects.PrimaryAndSecondary):
    if o.GetType().Name=='GroupObject':
        for oid in removed_ids:o.RemoveContent(System.Guid(oid))
for i in removed:
    o=item(i)
    if hasattr(o,'Parameters'):
        for p in list(o.Parameters.Inputs):Connections.DisconnectAllInputs(p,None)
        for p in list(o.Parameters.Outputs):Connections.DisconnectAllOutputs(p,None)
    else:
        if hasattr(o,'Inputs'):Connections.DisconnectAllInputs(o,None)
        if hasattr(o,'Outputs'):Connections.DisconnectAllOutputs(o,None)
    doc.Objects.Remove(o)
added=[]
def connect(a,out,b,inp,replace=False):
    source=a if out is None else list(a.Parameters.Outputs)[out]
    target=list(b.Parameters.Inputs)[inp]
    if replace:Connections.DisconnectAllInputs(target,None)
    if not Connections.Connect(source,target,None):raise Exception('Connection failed')
    added.append({'source':str(source.InstanceId),'target':str(target.InstanceId)})
connect(item(184),0,mapper,0)
connect(item(187),None,mapper,1)
connect(item(111),None,mapper,2)
connect(item(110),None,mapper,3)
connect(mapper,0,item(192),2,True)
connect(mapper,0,extractor,0)
connect(item(187),None,extractor,1)
connect(extractor,0,item(123),2,True)
connect(item(159),0,tree_paths,0)
connect(tree_paths,0,item(162),0,True)
item(1).AddContent(mapper.InstanceId);item(28).AddContent(extractor.InstanceId)
item(28).AddContent(tree_paths.InstanceId);item(64).AddContent(tree_paths.InstanceId)
destination=os.path.join(e,'functional-before.ghz')
if not DocumentIO(doc,False,False,True,False).SaveCopy(destination,FileContents.All,getattr(BackupMethod,'None'),None):raise Exception('Functional baseline save failed')
doc.Close();doc=reopen(destination)
loaded=next(o for o in doc.Objects.PrimaryAndSecondary if o.GetType().Name=='Gh2VoxelImageMapper')
bytes1=loaded.GetType().GetField('embeddedImage',flags).GetValue(loaded)
sha=System.Security.Cryptography.SHA256.Create()
hash1=System.BitConverter.ToString(sha.ComputeHash(bytes1)).Replace('-','')
hash2=System.BitConverter.ToString(sha.ComputeHash(System.IO.File.ReadAllBytes(asset))).Replace('-','')
if hash1!=hash2:raise Exception('Embedded image changed on reopen')
result.update({'status':'pass','mapper':str(mapper.InstanceId),'extractor':str(extractor.InstanceId),'tree_paths':str(tree_paths.InstanceId),
 'removed_ids':removed_ids,'all_removed_ids':all_removed_ids,'added_connections':added,
 'group_additions':{rows[1]['id']:[str(mapper.InstanceId)],rows[28]['id']:[str(extractor.InstanceId),str(tree_paths.InstanceId)],rows[64]['id']:[str(tree_paths.InstanceId)]},
 'embedded_image_sha256':hash1,'functional_baseline':destination})
System.IO.File.WriteAllText(os.path.join(e,'migration-result.json'),json.dumps(result,indent=2))
doc.Close()
System.IO.File.WriteAllText(os.path.join(root,'result.json'),json.dumps(result,indent=2))
Rhino.RhinoApp.RunScript('_-Exit _Enter',False)
