"""Read the user's current display tree shape and native cluster/wire APIs."""
from Grasshopper2.Doc import ObjectActivity,ObjectDisplay,DocumentMethods
from Grasshopper2.Components.Standard import Cluster
from Grasshopper2.UI import Editor
SolutionServer.EnableSolutions=False
e=os.path.join(repo,'development/gh2-validation/scratch','gradient-display-fix-20261203')
doc=reopen(os.path.join(e,'gh2-before.ghz'));Editor.Instance.Documents.Push(doc,None)
solver(doc).Activity=ObjectActivity.Disabled
result['objects']=[]
for o in doc.Objects.PrimaryAndSecondary:
    if o.ParentObject is not None:continue
    o.Display=ObjectDisplay.Hidden
    row={'id':str(o.InstanceId),'type':str(o.GetType().FullName),'name':unicode(o.UserName),'pivot':[float(o.Attributes.Pivot.X),float(o.Attributes.Pivot.Y)]}
    if hasattr(o,'Parameters'):
        row['inputs']=[{'id':str(p.InstanceId),'name':unicode(p.Nomen.Name),'access':str(p.Access),'modifiers':str(p.Modifiers),'sources':[str(v) for v in p.Inputs]} for p in o.Parameters.Inputs]
    if o.GetType().Name=='GroupObject':row['members']=[str(v) for v in o.ContentIds]
    result['objects'].append(row)
result['cluster_api']=[str(m) for m in clr.GetClrType(DocumentMethods).GetMethods() if 'Cluster' in m.Name]
sample=next(o for o in doc.Objects.PrimaryAndSecondary if o.GetType().Name=='PartitionList')
param=list(sample.Parameters.Inputs)[0]
result['parameter_properties']=[str(m) for m in param.GetType().GetProperties()]
result['attribute_properties']=[str(m) for m in param.Attributes.GetType().GetProperties()]
result['modifier_api']=[str(m) for m in param.Modifiers.GetType().GetMembers()]
System.IO.File.WriteAllText(os.path.join(root,'metadata.json'),json.dumps(result,indent=2,default=str))
SolutionServer.EnableSolutions=True;doc.Solution.StartWait(CancellationTokenSource(),SolutionMode.Regular)
result['nodes']=[]
for o in doc.Objects.PrimaryAndSecondary:
    if o.ParentObject is not None or not hasattr(o,'Parameters'):continue
    if o.GetType().Name not in ('PartitionList','TwigFromPath','ItemFromIndex','DrawText3D','TreePaths'):continue
    row={'id':str(o.InstanceId),'type':o.GetType().Name,'outputs':[],'inputs':[]}
    for collection,name in [(o.Parameters.Outputs,'outputs'),(o.Parameters.Inputs,'inputs')]:
        for p in collection:
            tree=p.State.Data.Tree()
            values=[]
            for pear in tree.NonNullPears:
                values.append(str(pear.Item))
                if len(values)>=8:break
            data={'name':str(p.Nomen.Name),'count':tree.ItemCount,'examples':values}
            if hasattr(tree,'Paths'):data['paths']=[str(x) for x in list(tree.Paths)[:12]]
            if hasattr(tree,'TwigCount'):data['twigs']=tree.TwigCount
            row[name].append(data)
    result['nodes'].append(row)
result['tree_properties']=[str(p) for p in tree.GetType().GetProperties()]
result['status']='pass'
System.IO.File.WriteAllText(os.path.join(root,'result.json'),json.dumps(result,indent=2,default=str))
doc.Close();Rhino.RhinoApp.RunScript('_-Exit _Enter',False)
