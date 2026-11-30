using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Grasshopper2.Doc;
using Grasshopper2.Doc.Migration;
using Grasshopper2.Interop;

namespace Nuclei4.GH2
{
    /// <summary>Preserves saved GH1 input trees for an explicit component migration map.</summary>
    public sealed class NucleiGh1ComponentDataMigrator : IMigrateComponent, IMigrateBase
    {
        private readonly IMigrateComponent _inner;
        private readonly (int LegacyInput, int Gh2Input)[] _inputMap;
        private readonly Func<int, object, object> _valueTransform;

        public NucleiGh1ComponentDataMigrator(
            IMigrateComponent inner,
            (int LegacyInput, int Gh2Input)[] inputMap,
            Func<int, object, object> valueTransform = null)
        {
            _inner = inner ?? throw new ArgumentNullException(nameof(inner));
            _inputMap = inputMap ?? throw new ArgumentNullException(nameof(inputMap));
            _valueTransform = valueTransform;
        }

        public Guid Grasshopper1Id => _inner.Grasshopper1Id;

        public IDocumentObject Migrate(IGH_Component component)
        {
            if (component == null) throw new ArgumentNullException(nameof(component));

            IDocumentObject migratedObject = _inner.Migrate(component);
            if (!(migratedObject is Component migrated))
                throw new InvalidOperationException("The GH1 component migration did not return a GH2 Component.");

            IList legacyInputs = GetLegacyInputs(component.UnderlyingObject);
            var destinationInputs = migrated.Parameters.Inputs.ToArray();
            foreach ((int legacyIndex, int gh2Index) in _inputMap)
            {
                if (legacyIndex < 0 || gh2Index < 0 || gh2Index >= destinationInputs.Length)
                    throw new InvalidOperationException("The GH1 component migration contains an invalid input map.");

                // Older GH1 archives may omit ports added in later V4 schemas.
                if (legacyIndex >= legacyInputs.Count) continue;

                object legacyInput = legacyInputs[legacyIndex];
                if (!HasPersistentTree(legacyInput)) continue;

                var destination = destinationInputs[gh2Index];
                ITree fallback = destination.PersistentDataWeak;
                if (_valueTransform == null)
                {
                    destination.PersistentDataWeak =
                        NucleiGh1GenericParameterMigrator.ReadPersistentData(legacyInput, fallback);
                }
                else
                {
                    int capturedLegacyIndex = legacyIndex;
                    destination.PersistentDataWeak =
                        NucleiGh1GenericParameterMigrator.ReadPersistentData(
                            legacyInput,
                            fallback,
                            value => _valueTransform(capturedLegacyIndex, value));
                }
            }

            return migratedObject;
        }

        private static IList GetLegacyInputs(object legacyComponent)
        {
            if (legacyComponent == null) return Array.Empty<object>();

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            object parameterServer = legacyComponent.GetType().GetProperty("Params", flags)?.GetValue(legacyComponent);
            object inputs = parameterServer?.GetType().GetProperty("Input", flags)?.GetValue(parameterServer);
            return inputs as IList ?? Array.Empty<object>();
        }

        private static bool HasPersistentTree(object legacyInput)
        {
            if (legacyInput == null) return false;

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            object persistentData = legacyInput.GetType().GetProperty("PersistentData", flags)?.GetValue(legacyInput);
            if (persistentData == null) return false;

            object dataCount = persistentData.GetType().GetProperty("DataCount", flags)?.GetValue(persistentData);
            if (dataCount != null && Convert.ToInt32(dataCount) > 0) return true;

            if (!(persistentData.GetType().GetProperty("Paths", flags)?.GetValue(persistentData) is IEnumerable paths))
                return false;

            IEnumerator enumerator = paths.GetEnumerator();
            try { return enumerator.MoveNext(); }
            finally { (enumerator as IDisposable)?.Dispose(); }
        }
    }
}
