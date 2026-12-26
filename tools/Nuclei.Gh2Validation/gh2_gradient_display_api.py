"""Read native script, cluster, and wire APIs without solving."""
SolutionServer.EnableSolutions=False
e=os.path.join(repo,'development/gh2-validation/scratch','gradient-display-fix-20261203')
doc=reopen(os.path.join(e,'gh2-before.ghz'))
script=next(o for o in doc.Objects.PrimaryAndSecondary if o.GetType().Name=='CSharpComponent')
context=get(script,'Context');code=context.GetType().GetProperty('Script',flags).GetValue(context,None)
def api(obj):return [str(m) for m in obj.GetType().GetMembers(flags)]
result['script_api']=api(script);result['context_api']=api(context);result['code_api']=api(code)
wrapper=next(o for o in doc.Objects.PrimaryAndSecondary if o.GetType().Name=='GH1InteropComponent')
result['interop_constructors']=[str(m) for m in wrapper.GetType().GetConstructors(flags)]
result['connections_api']=api(list(script.Parameters.Inputs)[0].Inputs)
result['wire_types']=[]
for asm in System.AppDomain.CurrentDomain.GetAssemblies():
    if asm.GetName().Name not in ('Grasshopper2','G2DataComponents'):continue
    for t in asm.GetTypes():
        if any(w in t.Name.lower() for w in ('wire','connectionappearance','visibility')):
            result['wire_types'].append({'type':str(t.FullName),'api':[str(m) for m in t.GetMembers(flags)]})
result['status']='pass'
System.IO.File.WriteAllText(os.path.join(root,'result.json'),json.dumps(result,indent=2,default=str))
doc.Close();Rhino.RhinoApp.RunScript('_-Exit _Enter',False)
