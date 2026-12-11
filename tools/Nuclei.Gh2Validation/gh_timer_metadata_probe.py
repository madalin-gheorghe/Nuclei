"""Inspect GH1 ownership and timer metadata before/after real GH2 Convert1.

Run only in an isolated Rhino process with NUCLEI_TIMER_CONTEXT_ROOT set to
a task-owned directory containing a copied 01_Slime Intro.gh. The control
variants mutate only separately opened in-memory documents. This observes
outside Convert1, not the actual callback inside the migration rule.
"""
import json
import os
import traceback
import clr
import System
from System.Reflection import BindingFlags

root = System.Environment.GetEnvironmentVariable('NUCLEI_TIMER_CONTEXT_ROOT')
result = {'status':'blocked', 'scope':'GH1 owner/timer metadata immediately before and after Convert1',
          'during_migrate':'unobserved: no instrumentation inside IMigrateComponent.Migrate', 'cases':[]}

try:
    import Grasshopper
    clr.AddReference('Grasshopper2')
    clr.AddReference('GH_IO')
    from GH_IO.Serialization import GH_Archive
    from Grasshopper.Kernel import GH_Document, GH_DocumentIO
    from Grasshopper.Kernel.Special import GH_Timer
    from Grasshopper2.Doc import DocumentIO
    from Grasshopper2.Doc.Migration import MigrationLevel
    from Grasshopper2.Interop import IGH_Document, IGH_Component

    path = os.path.join(root, '01_Slime Intro.gh')
    convert = clr.GetClrType(DocumentIO).GetMethod('Convert1', BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
    def safe(fn):
        try: return fn()
        except: return {'error':traceback.format_exc()}
    def owner_record(obj, doc):
        owner = obj.OnPingDocument()
        objects = list(doc.Objects)
        return {'object_id':str(obj.InstanceGuid), 'underlying_type':obj.GetType().FullName,
                'assembly':obj.GetType().Assembly.FullName,
                'in_document_objects':any(System.Object.ReferenceEquals(x,obj) for x in objects),
                'owner_is_null':owner is None,
                'owner_is_source_document':owner is not None and System.Object.ReferenceEquals(owner,doc),
                'owner_type':None if owner is None else owner.GetType().FullName}
    def view(doc, solver):
        wrapper = IGH_Component(solver)
        underlying = wrapper.UnderlyingObject
        record = {'solver':safe(lambda:owner_record(solver,doc)),
                  'wrapper':{'type':wrapper.GetType().FullName, 'underlying_is_null':underlying is None,
                             'underlying_is_solver':underlying is not None and System.Object.ReferenceEquals(underlying,solver),
                             'underlying_type':None if underlying is None else underlying.GetType().FullName},
                  'timer_count':0, 'timers':[]}
        for obj in doc.Objects:
            if not isinstance(obj, GH_Timer): continue
            direct = safe(lambda:[str(x) for x in obj.Targets])
            recursive = safe(lambda:[str(x) for x in obj.TargetsRecursive])
            record['timers'].append({'id':str(obj.InstanceGuid), 'locked':bool(obj.Locked),
                'manual':bool(obj.Manual), 'interval_ms':int(obj.Interval), 'lock_targets':bool(obj.LockTargets),
                'targets':direct, 'targets_recursive':recursive,
                'direct_targets_solver':str(solver.InstanceGuid) in direct if isinstance(direct,list) else None,
                'recursive_targets_solver':str(solver.InstanceGuid) in recursive if isinstance(recursive,list) else None,
                'target_objects':safe(lambda:[{'id':str(x.InstanceGuid), 'type':x.GetType().FullName} for x in obj.TargetObjects]),
                'owner':safe(lambda:owner_record(obj,doc))})
        record['timer_count'] = len(record['timers'])
        return record
    def gh2_run_step(converted):
        matches = [o for o in converted.Objects.PrimaryAndSecondary if o.GetType().FullName == 'Nuclei4.GH2.SolverGpu']
        if len(matches) != 1: raise Exception('converted GH2 solver is missing or ambiguous')
        inputs = list(matches[0].Parameters.Inputs)
        def capture(index):
            port = inputs[index]; tree = port.PersistentDataWeak
            return {'sources':[str(s) for s in port.Inputs], 'tree_missing':tree is None,
                    'items':[] if tree is None else [str(p.Item) for p in tree.NonNullPears if p is not None and p.Item is not None]}
        return {'run':capture(2), 'step':capture(3), 'reset':capture(4), 'pause':capture(6)}

    for mode in ('opened_original', 'direct_original', 'direct_unlocked_control', 'direct_no_timer_control'):
        item = {'name':mode, 'status':'blocked'}; result['cases'].append(item)
        old = converted = None
        try:
            System.IO.File.WriteAllText(os.path.join(root,'progress.txt'), mode + ' | opening copied GH1 archive')
            if mode == 'opened_original':
                io = GH_DocumentIO()
                if not io.Open(path): raise Exception('GH_DocumentIO.Open returned false')
                old = io.Document
            else:
                archive = GH_Archive()
                if not archive.ReadFromFile(path): raise Exception('GH_IO could not read copy')
                old = GH_Document()
                if not archive.ExtractObject(old, 'Definition'): raise Exception('GH_IO extraction failed')
            if old is None: raise Exception('GH1 source document missing')
            # Prevent control variant timers from scheduling work while inspected.
            old.Enabled = False
            solver = next(o for o in old.Objects if o.GetType().FullName == 'Nuclei4.SolverGPU')
            timers = [o for o in old.Objects if isinstance(o, GH_Timer)]
            if len(timers) != 1: raise Exception('expected exactly one source timer')
            if mode == 'direct_unlocked_control': timers[0].Locked = False
            if mode == 'direct_no_timer_control':
                if not old.RemoveObject(timers[0], False): raise Exception('cannot remove timer from disposable document')
            item['before'] = view(old, solver)
            System.IO.File.WriteAllText(os.path.join(root,'progress.txt'), mode + ' | Convert1')
            converted = convert.Invoke(None, System.Array[object]([IGH_Document(old), MigrationLevel.Total]))
            if converted is None: raise Exception('Convert1 returned null')
            item['after'] = view(old, solver)
            item['converted_controls'] = gh2_run_step(converted)
            item['status'] = 'observed'
        except:
            item['reason'] = traceback.format_exc()
        finally:
            if converted is not None:
                try: converted.Close()
                except: item['gh2_cleanup_error'] = traceback.format_exc()
            if old is not None:
                try: old.Dispose()
                except: item['gh1_cleanup_error'] = traceback.format_exc()
    result['status'] = 'observed' if all(c['status']=='observed' for c in result['cases']) else 'blocked'
except:
    result['reason'] = traceback.format_exc()
System.IO.File.WriteAllText(os.path.join(root,'timer-context-result.json'), json.dumps(result,sort_keys=True))
