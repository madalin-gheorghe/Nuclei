"""Small disposable legend diagnostic; no simulation or document save."""
from Grasshopper2.Doc import ObjectActivity,ObjectDisplay
from Grasshopper2.UI import Editor
from Grasshopper2.Parameters.Standard import IntegerParameter
import shutil
e=os.path.join(repo,'development/gh2-validation/scratch','layout-07-review-20261203')
rows=json.load(open(os.path.join(e,'native-conversion.json')))
path=os.path.join(root,'legend-probe.ghz');shutil.copyfile(os.path.join(repo,'development/gh2-layouts/scratch','07_Gradient_Map_Layout_Review','07_Gradient Map.ghz'),path)
SolutionServer.EnableSolutions=False;doc=reopen(path);Editor.Instance.Documents.Push(doc,None)
byid={str(o.InstanceId):o for o in doc.Objects.PrimaryAndSecondary}
solver(doc).Activity=ObjectActivity.Disabled
for o in doc.Objects.PrimaryAndSecondary:
    if o.ParentObject is None:o.Display=ObjectDisplay.Hidden
for index,value in [(94,100),(95,50),(190,500)]:
    old=byid[rows[index]['id']];targets=[doc.Objects.FindParameter(v) for v in old.Outputs]
    replacement=IntegerParameter();doc.Objects.Add(replacement,PointF(0,0))
    Connections.DisconnectAllOutputs(old,None);integer(replacement,value)
    for target in targets:Connections.Connect(replacement,target,None)
if result['mode']=='gradientlegendnative':
    old=byid[rows[161]['id']];source=doc.Objects.FindParameter(list(list(old.Parameters.Inputs)[0].Inputs)[0])
    targets=[doc.Objects.FindParameter(v) for v in list(old.Parameters.Outputs)[0].Outputs]
    native_type=byid[rows[159]['id']].GetType().Assembly.GetType('DataComponents.List.TreePaths',True)
    replacement=System.Activator.CreateInstance(native_type);doc.Objects.Add(replacement,old.Attributes.Pivot)
    for p in list(old.Parameters.Inputs):Connections.DisconnectAllInputs(p,None)
    for p in list(old.Parameters.Outputs):Connections.DisconnectAllOutputs(p,None)
    doc.Objects.Remove(old)
    Connections.Connect(source,list(replacement.Parameters.Inputs)[0],None)
    for target in targets:Connections.Connect(list(replacement.Parameters.Outputs)[0],target,None)
    byid[rows[161]['id']]=replacement
SolutionServer.EnableSolutions=True
doc.Solution.StartWait(CancellationTokenSource(),SolutionMode.Regular)
result['nodes']=[]
for index in [122,123,158,159,161,162,164,160,165,166,167,168,169,170,171,172,174,175,176,177,178,173]:
    o=byid[rows[index]['id']];row={'index':index,'type':o.GetType().Name,'phase':str(o.State.Phase),'fault':str(o.State.FaultException),'outputs':[]}
    for p in o.Parameters.Outputs:
        tree=p.State.Data.Tree();types=[];values=[]
        for pear in tree.NonNullPears:
            types.append(str(pear.Item.GetType().FullName));values.append(str(pear.Item))
            if len(types)>=2:break
        row['outputs'].append({'name':str(p.Nomen.Name),'count':int(tree.ItemCount),'types':types,'examples':values})
    row['inputs']=[{'name':str(p.Nomen.Name),'count':int(p.State.Data.Tree().ItemCount)} for p in o.Parameters.Inputs]
    result['nodes'].append(row)
result['candidates']=[]
for asm in System.AppDomain.CurrentDomain.GetAssemblies():
    if 'DataComponents' not in asm.GetName().Name:continue
    for t in asm.GetExportedTypes():
        if t.IsAbstract or not any(word in t.Name.lower() for word in ('path','statistic')):continue
        try:
            obj=System.Activator.CreateInstance(t)
            if not hasattr(obj,'Parameters'):continue
            result['candidates'].append({'type':str(t.FullName),'name':str(obj.Nomen.Name),'inputs':[str(p.Nomen.Name) for p in obj.Parameters.Inputs],'outputs':[str(p.Nomen.Name) for p in obj.Parameters.Outputs]})
        except:pass
result['status']='pass'
System.IO.File.WriteAllText(os.path.join(root,'result.json'),json.dumps(result,indent=2))
doc.Close();Rhino.RhinoApp.RunScript('_-Exit _Enter',False)
