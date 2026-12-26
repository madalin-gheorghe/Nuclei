r"""Instrument a separate task-owned GH2 candidate; never modifies product source.

Usage: python instrument_timer_migrator.py C:\Nuclei\development/gh2-validation/scratch\timer-instrument-candidate-NAME
The target must already be a copy of the complete task-owned candidate tree.
Only its Nuclei4.GH2/NucleiGh1SolverMigrator.cs is changed. No build or Rhino
launch occurs here. The tracing is diagnostic-only and cannot count as final
candidate evidence.
"""
import sys
from pathlib import Path

ROOT = (Path(__file__).resolve().parents[2] / 'development/gh2-validation/scratch').resolve()
TRACE = r'''
        // Diagnostic build only: observe the actual migration callback. This
        // must never influence the migration result or the original document.
        private static readonly object TimerTraceGate = new object();
        private static void TraceTimerContext(IGH_Component component, string phase)
        {
            try
            {
                string root = Environment.GetEnvironmentVariable("NUCLEI_TIMER_CONTEXT_ROOT");
                if (string.IsNullOrEmpty(root)) return;
                var record = new Dictionary<string, object>();
                record["phase"] = phase;
                string progress = System.IO.Path.Combine(root, "progress.txt");
                record["stage"] = System.IO.File.Exists(progress) ? System.IO.File.ReadAllText(progress) : "unknown";
                record["wrapper_type"] = component.GetType().FullName;
                object solver = component.UnderlyingObject;
                record["underlying_type"] = solver?.GetType().FullName;
                record["underlying_id"] = TraceProperty(solver, "InstanceGuid");
                object document = null;
                try
                {
                    document = solver?.GetType().GetMethod("OnPingDocument", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.Invoke(solver, null);
                }
                catch (Exception ex) { record["owner_error"] = ex.ToString(); }
                record["owner_null"] = document == null;
                record["owner_type"] = document?.GetType().FullName;
                var timerRows = new List<object>();
                bool inOwner = false;
                object objects = null;
                try { objects = document?.GetType().GetProperty("Objects")?.GetValue(document); }
                catch (Exception ex) { record["objects_error"] = ex.ToString(); }
                if (objects is IEnumerable items)
                {
                    foreach (object item in items)
                    {
                        if (ReferenceEquals(item, solver)) inOwner = true;
                        if (item?.GetType().FullName != "Grasshopper.Kernel.Special.GH_Timer") continue;
                        var timer = new Dictionary<string, object>();
                        foreach (string key in new[] { "InstanceGuid", "Locked", "Manual", "Interval", "LockTargets" })
                            timer[key] = TraceProperty(item, key);
                        timer["Targets"] = TraceSequence(item, "Targets");
                        timer["TargetsRecursive"] = TraceSequence(item, "TargetsRecursive");
                        timerRows.Add(timer);
                    }
                }
                else if (document != null) record["objects_error"] = "GH1 Objects unavailable or not enumerable";
                record["solver_in_owner"] = inOwner;
                record["timers"] = timerRows;
                string line = System.Text.Json.JsonSerializer.Serialize(record) + Environment.NewLine;
                lock (TimerTraceGate) System.IO.File.AppendAllText(System.IO.Path.Combine(root, "timer-migration-callback.jsonl"), line);
            }
            catch { /* Probe logging must not change migration behavior. */ }
        }

        private static object TraceProperty(object target, string name)
        {
            try
            {
                object value = target?.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(target);
                return value == null ? null : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture);
            }
            catch (Exception ex) { return "ERROR:" + ex.GetType().Name + ":" + ex.Message; }
        }

        private static object TraceSequence(object target, string name)
        {
            try
            {
                object value = target?.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(target);
                if (!(value is IEnumerable sequence)) return "UNAVAILABLE";
                var items = new List<string>();
                foreach (object item in sequence) items.Add(Convert.ToString(item, System.Globalization.CultureInfo.InvariantCulture));
                return items;
            }
            catch (Exception ex) { return "ERROR:" + ex.GetType().Name + ":" + ex.Message; }
        }

'''


def main(path):
    target = Path(path).resolve()
    if target.parent != ROOT or not target.name.startswith('timer-instrument-candidate-'):
        raise ValueError('target must be an immediate task-owned timer-instrument-candidate-* directory')
    source = target / 'Nuclei4.GH2' / 'NucleiGh1SolverMigrator.cs'
    if not source.is_file(): raise ValueError('copied candidate migrator not found')
    text = source.read_text(encoding='utf-8-sig')
    if 'TraceTimerContext' in text: raise ValueError('candidate is already instrumented')
    anchor = '            var rule = new Gh1MigrationRule('
    original_return = '            return ((IMigrateComponent)rule).Migrate(component);'
    method_anchor = '        private static string[] ReadPersistentStrings('
    if any(text.count(x) != 1 for x in (anchor, original_return, method_anchor)):
        raise ValueError('candidate migrator shape differs; no files modified')
    text = text.replace(anchor, '            TraceTimerContext(component, "entry");\n\n' + anchor, 1)
    text = text.replace(original_return, '            IDocumentObject migrated = ((IMigrateComponent)rule).Migrate(component);\n'
                        '            TraceTimerContext(component, "return");\n'
                        '            return migrated;', 1)
    text = text.replace(method_anchor, TRACE + method_anchor, 1)
    source.write_text(text, encoding='utf-8')
    print('Instrumented only: ' + str(source))
    print('Diagnostic log: <NUCLEI_TIMER_CONTEXT_ROOT>/timer-migration-callback.jsonl')


if __name__ == '__main__':
    main(sys.argv[1])
