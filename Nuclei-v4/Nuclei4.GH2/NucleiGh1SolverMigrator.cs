using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Grasshopper2.Doc;
using Grasshopper2.Doc.Migration;
using Grasshopper2.Interop;

namespace Nuclei4.GH2
{
    /// <summary>
    /// Maps the legacy GH1 SolverGPU ports and preserves its saved Reset value.
    /// </summary>
    public sealed class NucleiGh1SolverMigrator : IMigrateComponent, IMigrateBase
    {
        private static readonly Guid Gh1Id = new Guid("e794ab27-6d27-4107-929f-b88e16209976");
        private static readonly Guid Gh2Id = new Guid("9f63ca61-2b39-45d0-a00e-70d4dd7f391a");

        public Guid Grasshopper1Id => Gh1Id;

        public IDocumentObject Migrate(IGH_Component component)
        {
            if (component == null)
                throw new ArgumentNullException(nameof(component));

            var rule = new Gh1MigrationRule(
                Gh1Id.ToString("D"),
                Gh2Id.ToString("D"),
                new[] { (0, 0), (1, 2), (2, 3), (3, 4) },
                new[] { (0, 0), (1, 1), (2, 2) });
            bool activeTimer = HasActiveTimerTargetingSolver(component.UnderlyingObject);
            rule.WithValue(1, new object[] { activeTimer });

            bool? reset = ReadPersistentBoolean(component, 0);
            if (reset.HasValue)
                rule.WithValue(0, new object[] { reset.Value });

            string[] savedSettings = ReadPersistentStrings(component, 3);
            if (savedSettings.Length > 0)
            {
                var values = new object[savedSettings.Length];
                for (int i = 0; i < savedSettings.Length; i++) values[i] = savedSettings[i];
                rule.WithValue(4, values);
            }

            IDocumentObject migrated = ((IMigrateComponent)rule).Migrate(component);
            if (!(migrated is SolverGpu solver))
                throw new InvalidOperationException("The GH1 solver did not migrate to its GH2 counterpart.");
            solver.EnableGh1SolutionSemantics(!activeTimer);
            return migrated;
        }

        private static bool HasActiveTimerTargetingSolver(object legacySolver)
        {
            if (legacySolver == null)
                throw new InvalidOperationException("The GH1 solver is unavailable for timer migration.");
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            Type solverType = legacySolver.GetType();
            object solverId = solverType.GetProperty("InstanceGuid", flags)?.GetValue(legacySolver);
            object document = solverType.GetMethod("OnPingDocument", flags)?.Invoke(legacySolver, null);
            object objects = document?.GetType().GetProperty("Objects", flags)?.GetValue(document);
            if (!(solverId is Guid id) || !(objects is IEnumerable items))
                throw new InvalidOperationException("The GH1 solver's document or identity is unavailable for timer migration.");
            foreach (object item in items)
            {
                if (item?.GetType().FullName != "Grasshopper.Kernel.Special.GH_Timer") continue;
                Type timerType = item.GetType();
                if (!(timerType.GetProperty("TargetsRecursive", flags)?.GetValue(item) is IEnumerable targets))
                    throw new InvalidOperationException("A GH1 timer's targets are unavailable for solver migration.");
                foreach (object target in targets)
                {
                    if (!(target is Guid targetId) || targetId != id) continue;
                    object locked = timerType.GetProperty("Locked", flags)?.GetValue(item);
                    object manual = timerType.GetProperty("Manual", flags)?.GetValue(item);
                    if (!(locked is bool isLocked) || !(manual is bool isManual))
                        throw new InvalidOperationException("A targeting GH1 timer's state is unavailable for solver migration.");
                    if (!isLocked && !isManual) return true;
                    break;
                }
            }
            return false;
        }

        private static string[] ReadPersistentStrings(IGH_Component component, int inputIndex)
        {
            object persistentData = GetPersistentData(component, inputIndex);
            if (persistentData == null)
                return Array.Empty<string>();

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            MethodInfo flattenData = persistentData.GetType().GetMethod(
                "FlattenData", flags, binder: null, types: Type.EmptyTypes, modifiers: null);
            if (flattenData?.Invoke(persistentData, null) is not IEnumerable values)
                return Array.Empty<string>();

            var strings = new List<string>();
            foreach (object goo in values)
            {
                if (goo == null) continue;
                PropertyInfo valueProperty = goo.GetType().GetProperty("Value", flags);
                if (valueProperty?.PropertyType != typeof(string))
                    throw new InvalidOperationException(
                        "The legacy SolverGPU Settings input contains a non-text persistent value.");
                strings.Add((string)valueProperty.GetValue(goo));
            }
            return strings.ToArray();
        }

        private static bool? ReadPersistentBoolean(IGH_Component component, int inputIndex)
        {
            object persistentData = GetPersistentData(component, inputIndex);
            if (persistentData == null)
                return null;

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            MethodInfo flattenData = persistentData.GetType().GetMethod(
                "FlattenData", flags,
                binder: null, types: Type.EmptyTypes, modifiers: null);
            if (flattenData?.Invoke(persistentData, null) is not IEnumerable values)
                return null;

            foreach (object goo in values)
            {
                if (goo == null)
                    continue;

                PropertyInfo valueProperty = goo.GetType().GetProperty(
                    "Value", flags);
                if (valueProperty?.PropertyType != typeof(bool))
                {
                    throw new InvalidOperationException(
                        "The legacy SolverGPU Reset input contains a non-Boolean persistent value.");
                }

                return (bool)valueProperty.GetValue(goo);
            }

            return null;
        }

        private static object GetPersistentData(IGH_Component component, int inputIndex)
        {
            object legacyComponent = component?.UnderlyingObject;
            if (legacyComponent == null) return null;

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            PropertyInfo paramsProperty = legacyComponent.GetType().GetProperty("Params", flags);
            object parameterServer = paramsProperty?.GetValue(legacyComponent);
            PropertyInfo inputsProperty = parameterServer?.GetType().GetProperty("Input", flags);
            object inputs = inputsProperty?.GetValue(parameterServer);
            object input = inputs is IList inputList && inputIndex >= 0 && inputIndex < inputList.Count
                ? inputList[inputIndex]
                : null;
            return input?.GetType().GetProperty("PersistentData", flags)?.GetValue(input);
        }
    }
}
