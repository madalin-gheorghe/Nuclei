"""Run a passive GH2 component and record its thread and solution phase."""
import os
with open(os.path.join(os.environ['NUCLEI_SAMPLER_GHIO_ROOT'], 'probe-entry.txt'), 'w') as f: f.write('entered')
import clr, json, traceback, System
root=os.environ['NUCLEI_SAMPLER_GHIO_ROOT']
result={'status':'blocked','scope':'passive GH2 Process context in inert document'}
doc=None
try:
    clr.AddReference('Grasshopper2')
    from Grasshopper2.Doc import Document, SolutionMode
    from Eto.Drawing import PointF
    from System.Threading import CancellationTokenSource
    assembly=next(a for a in System.AppDomain.CurrentDomain.GetAssemblies() if a.GetName().Name=='SamplerThreadProbe')
    t=assembly.GetType('SamplerThreadProbe.ContextComponent',True)
    component=System.Activator.CreateInstance(t)
    doc=Document.NewInertDocument()
    if not doc.Objects.Add(component,PointF(100,100)): raise Exception('component add failed')
    current=System.Threading.Thread.CurrentThread
    result['caller_thread']={'id':int(current.ManagedThreadId),'apartment':str(current.GetApartmentState()),'pool':bool(current.IsThreadPoolThread)}
    solution=doc.Solution.StartWait(CancellationTokenSource(),SolutionMode.Regular)
    result['solution_phase']=str(solution.Phase)
    result['process_context']=str(t.GetField('LastContext').GetValue(None))
    if result['solution_phase']!='Completed' or not result['process_context'] or result['process_context']=='None': raise Exception('component did not execute')
    result['status']='observed'
    result['limitations']=['Inert document and one passive component only; no GH1 evaluation or threading safety assertion.']
except: result['reason']=traceback.format_exc()
finally:
    if doc is not None:
        try: doc.Close()
        except: result['status']='blocked'; result['cleanup_error']=traceback.format_exc()
    System.IO.File.WriteAllText(os.path.join(root,'sampler-thread-result.json'),json.dumps(result,sort_keys=True))
