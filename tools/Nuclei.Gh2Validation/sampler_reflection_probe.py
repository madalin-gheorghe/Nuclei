"""Read-only sampler API inventory and current script thread context."""
import os
with open(os.path.join(os.environ['NUCLEI_SAMPLER_GHIO_ROOT'], 'probe-entry.txt'), 'w') as f:
    f.write('entered reflection probe')
import json, traceback, System
from System.Reflection import BindingFlags
root = os.environ['NUCLEI_SAMPLER_GHIO_ROOT']
result = {'status':'blocked', 'scope':'GH1 sampler reflection and calling script thread'}
try:
    import Grasshopper
    from Grasshopper.Kernel.Special import GH_ImageSampler
    t = System.Type.GetType('Grasshopper.Kernel.Special.GH_ImageSampler, Grasshopper', True)
    flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static
    methods = []
    for m in t.GetMethods(flags):
        methods.append({'name':str(m.Name), 'declaring_type':str(m.DeclaringType.FullName),
                        'public':bool(m.IsPublic), 'static':bool(m.IsStatic),
                        'return_type':str(m.ReturnType.FullName),
                        'parameters':[{'name':str(p.Name),'type':str(p.ParameterType.FullName),
                                       'optional':bool(p.IsOptional)} for p in m.GetParameters()]})
    methods.sort(key=lambda x:(x['name'],x['declaring_type']))
    thread=System.Threading.Thread.CurrentThread
    result.update({'status':'observed','type':str(t.AssemblyQualifiedName),'methods':methods,
                   'thread':{'managed_id':int(thread.ManagedThreadId),
                             'apartment':str(thread.GetApartmentState()),
                             'is_thread_pool':bool(thread.IsThreadPoolThread)},
                   'limitations':['Reflection inventories signatures only; no API invocation or GH2 Process thread observed.',
                                  'Nonpublic members are not established supported APIs.']})
except:
    result['reason']=traceback.format_exc()
System.IO.File.WriteAllText(os.path.join(root,'sampler-reflection-result.json'),json.dumps(result,sort_keys=True))
