"""Correct gradient sampling before compacting the annotation branch."""
from Rhino.Geometry import Point3d,Vector3d
clr.AddReference('RhinoCodePlatform.GH')
from RhinoCodePlatform.GH import ScriptParam,ScriptParamSpec,ScriptParamAccess,ScriptParamKind
from Grasshopper2.Doc import ObjectActivity,ObjectDisplay,FileContents,BackupMethod
from Grasshopper2.UI import Editor
SolutionServer.EnableSolutions=False
e=os.path.join(repo,'development/gh2-validation/scratch','gradient-display-fix-20261203')
rows=json.load(open(os.path.join(repo,'development/gh2-validation/scratch','layout-07-review-20261203','native-conversion.json')))
doc=reopen(os.path.join(e,'gh2-before.ghz'));Editor.Instance.Documents.Push(doc,None)
original_solver_activity=solver(doc).Activity
byid={str(o.InstanceId):o for o in doc.Objects.PrimaryAndSecondary}
def item(i):return byid[rows[i]['id']]
old_script=item(196);script_type=old_script.GetType()
create=script_type.GetMethod('Create',System.Array[System.Type]([clr.GetClrType(System.String),clr.GetClrType(System.String)]))
sampler=create.Invoke(None,System.Array[object](['Gradient Tag Sampler',System.IO.File.ReadAllText(os.path.join(os.environ['NUCLEI_INTERFACE_TOOLS'],'GradientTagSampler.cs'))]))
doc.Objects.Add(sampler,PointF(2500,1700));sampler.Display=ObjectDisplay.Hidden;sampler.UserName='Gradient Tag Sampler'
context=get(sampler,'Context');code=context.GetType().GetProperty('Script',flags).GetValue(context,None)
code.LanguageSpec=get(old_script,'Context').GetType().GetProperty('Script',flags).GetValue(get(old_script,'Context'),None).LanguageSpec
def spec(name,t,access):
    return ScriptParam(name,clr.GetClrType(t),name,name,access,ScriptParamKind.Default,False,True,None,False,None)
inputs=[spec('points',Point3d,ScriptParamAccess.List),spec('values',System.Double,ScriptParamAccess.List),spec('colours',System.Object,ScriptParamAccess.List),
        spec('nx',System.Int32,ScriptParamAccess.Item),spec('ny',System.Int32,ScriptParamAccess.Item),spec('stride',System.Int32,ScriptParamAccess.Item),spec('offset',Vector3d,ScriptParamAccess.Item)]
outputs=[spec('locations',System.Object,ScriptParamAccess.List),spec('texts',System.Object,ScriptParamAccess.List),spec('contrasts',System.Object,ScriptParamAccess.List)]
code.GetType().GetMethod('SetInputsArray',flags).Invoke(code,System.Array[object]([System.Array[ScriptParam](inputs)]))
code.GetType().GetMethod('SetOutputsArray',flags).Invoke(code,System.Array[object]([System.Array[ScriptParam](outputs)]))
context.GetType().GetMethod('OnScriptChanged',flags).Invoke(context,None)
def apply_specs(name,parameters):
    specs=System.Array[ScriptParamSpec]([ScriptParamSpec(p.Name,p.ValueType,p.PrettyName,p.Description,System.Nullable[ScriptParamAccess](p.Access)) for p in parameters])
    sampler.GetType().GetMethod(name,flags).Invoke(sampler,System.Array[object]([code.LanguageSpec,specs]))
apply_specs('UpdateInputParameters',inputs);apply_specs('UpdateOutputParameters',outputs)
context.GetType().GetMethod('OnScriptObjectChanged',flags,System.Type.DefaultBinder,System.Array[System.Type]([]),None).Invoke(context,None)
deadline=System.DateTime.UtcNow.AddSeconds(5)
while System.DateTime.UtcNow<deadline and len(list(sampler.Parameters.Inputs))!=7:Rhino.RhinoApp.Wait();System.Threading.Thread.Sleep(20)
result['sampler_ports']={'inputs':[[str(p.Nomen.Name),str(p.UserName)] for p in sampler.Parameters.Inputs],'outputs':[[str(p.Nomen.Name),str(p.UserName)] for p in sampler.Parameters.Outputs]}
System.IO.File.WriteAllText(os.path.join(root,'effective-sampler.cs'),code.Text)
System.IO.File.WriteAllText(os.path.join(root,'sampler-created.json'),json.dumps(result,indent=2,default=str))
assert len(list(sampler.Parameters.Inputs))==7,'Script inputs not created'
def wire(src,out,target,inp,replace=False):
    s=src if out is None else list(src.Parameters.Outputs)[out];t=list(target.Parameters.Inputs)[inp]
    if replace:Connections.DisconnectAllInputs(t,None)
    assert Connections.Connect(s,t,None)
extractor=next(o for o in doc.Objects.PrimaryAndSecondary if o.GetType().Name=='Gh2ExtractVoxelValues')
for src,out,inp in [(item(124),0,0),(extractor,0,1),(item(123),0,2),(item(94),None,3),(item(95),None,4),(item(163),None,5),(item(178),0,6)]:wire(src,out,sampler,inp)
result['sampler_output_offset']=len(list(sampler.Parameters.Outputs))-3
for out,inp in [(0,0),(1,1),(2,5)]:wire(sampler,out+result['sampler_output_offset'],item(173),inp,True)
# The old partition/colour inversion subgraph is now superseded by direct sampling.
obsolete=[item(i) for i in [158,159,160,162,164,165,166,167,168,169,170,171,172,174,175,176,177]]
obsolete+=list(o for o in doc.Objects.PrimaryAndSecondary if o.ParentObject is None and o.GetType().Name=='TreePaths')
removed=set(str(o.InstanceId) for o in obsolete)
for g in list(doc.Objects.PrimaryAndSecondary):
    if g.GetType().Name=='GroupObject':
        for oid in removed:g.RemoveContent(System.Guid(oid))
for o in obsolete:
    for p in list(o.Parameters.Inputs):Connections.DisconnectAllInputs(p,None)
    for p in list(o.Parameters.Outputs):Connections.DisconnectAllOutputs(p,None)
    doc.Objects.Remove(o)
item(28).AddContent(sampler.InstanceId)
solver(doc).Activity=ObjectActivity.Disabled
SolutionServer.EnableSolutions=True;doc.Solution.StartWait(CancellationTokenSource(),SolutionMode.Regular)
result['sampler_phase']=str(sampler.State.Phase);result['sampler_fault']=str(sampler.State.FaultException)
result['sampler_values']=[]
for p in sampler.Parameters.Outputs:
    tree=p.State.Data.Tree();result['sampler_values'].append({'name':str(p.Nomen.Name),'count':tree.ItemCount,'values':[str(v.Item) for v in tree.NonNullPears]})
script_probe=os.path.join(os.environ['NUCLEI_INTERFACE_TOOLS'],'script_component_diagnostic.py')
ns={};exec(compile(open(script_probe).read(),script_probe,'exec'),ns)
result['script_diagnostics']=ns['inspect'](sampler)
result['tag_input_counts']=[int(p.State.Data.Tree().ItemCount) for p in item(173).Parameters.Inputs]
System.IO.File.WriteAllText(os.path.join(root,'sampler-check.json'),json.dumps(result,indent=2,default=str))
expected_count=((1000+99)//100)*((500+99)//100)
assert all(v['count']==expected_count for v in result['sampler_values'][result['sampler_output_offset']:]),'Incomplete sampled tag grid'
assert len(set(result['sampler_values'][result['sampler_output_offset']+1]['values']))>1,'Tag values are constant'
assert all(result['tag_input_counts'][i]==expected_count for i in [0,1,5]),'Tags lost positions, labels or contrast colours'
script=os.path.join(os.environ['NUCLEI_INTERFACE_TOOLS'],'gh2_gradient_display_compact.py')
exec(compile(open(script).read(),script,'exec'),globals())
result['status']='pass'
System.IO.File.WriteAllText(os.path.join(root,'result.json'),json.dumps(result,indent=2,default=str))
doc.Close();Rhino.RhinoApp.RunScript('_-Exit _Enter',False)
