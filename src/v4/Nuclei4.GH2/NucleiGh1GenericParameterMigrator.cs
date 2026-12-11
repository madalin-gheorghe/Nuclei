using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

using Grasshopper2.Data;
using Grasshopper2.Doc;
using Grasshopper2.Doc.Migration;
using Grasshopper2.Interop;
using Grasshopper2.Parameters;
using Grasshopper2.Parameters.Standard;

namespace Nuclei4.GH2
{
    /// <summary>
    /// Reuses GH2's standard generic-parameter migration for Nuclei's GH1
    /// Particle and ParticleGroup parameter types. Their values are runtime
    /// objects already accepted by the GH2 generic workflow ports.
    /// </summary>
    public sealed class NucleiGh1GenericParameterMigrator : IMigrateParameter, IMigrateBase
    {
        readonly Guid grasshopper1Id;

        public NucleiGh1GenericParameterMigrator(string legacyParameterId)
        {
            if (!Guid.TryParse(legacyParameterId, out grasshopper1Id))
                throw new ArgumentException("A valid GH1 parameter id is required.", nameof(legacyParameterId));
        }

        public Guid Grasshopper1Id => grasshopper1Id;

        public IDocumentObject Migrate(IGH_Param parameter)
        {
            if (parameter == null) throw new ArgumentNullException(nameof(parameter));

            var genericMigrator = (IMigrateParameter)new GenericParameterMigrator();
            if (!(genericMigrator.Migrate(parameter) is GenericParameter migrated))
                throw new InvalidOperationException("The GH2 generic parameter migrator returned an incompatible object.");

            Access access = ReadAccess(parameter.UnderlyingObject);
            var result = new GenericParameter(parameter.Name, parameter.UserName, parameter.Info, access)
            {
                InstanceId = migrated.InstanceId,
                UserName = parameter.UserName,
                FallbackName = parameter.Name,
                AccessVariability = migrated.AccessVariability,
                Modifiers = parameter.Modifiers,
                PersistentDataWeak = ReadPersistentData(parameter.UnderlyingObject, migrated.PersistentDataWeak)
            };
            return result;
        }

        internal static ITree ReadPersistentData(object legacyParameter, ITree fallback) =>
            ReadPersistentData(legacyParameter, fallback, null);

        internal static ITree ReadPersistentData(
            object legacyParameter,
            ITree fallback,
            Func<object, object> transformValue)
        {
            if (legacyParameter == null) return fallback;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            object structure = legacyParameter.GetType().GetProperty("PersistentData", flags)?.GetValue(legacyParameter);
            if (structure == null) return fallback;

            IEnumerable paths = structure.GetType().GetProperty("Paths", flags)?.GetValue(structure) as IEnumerable;
            IEnumerable branches = structure.GetType().GetProperty("Branches", flags)?.GetValue(structure) as IEnumerable;
            if (paths == null || branches == null) return fallback;

            var trees = new List<ITree>();
            IEnumerator pathEnumerator = paths.GetEnumerator();
            IEnumerator branchEnumerator = branches.GetEnumerator();
            while (pathEnumerator.MoveNext() && branchEnumerator.MoveNext())
            {
                object legacyPath = pathEnumerator.Current;
                object legacyBranch = branchEnumerator.Current;
                if (!(legacyBranch is IEnumerable items)) continue;

                PropertyInfo indicesProperty = legacyPath?.GetType().GetProperty("Indices", flags);
                int[] indices = indicesProperty?.GetValue(legacyPath) as int[] ?? Array.Empty<int>();
                var values = new List<object>();
                foreach (object goo in items)
                {
                    if (goo == null) continue;
                    PropertyInfo valueProperty = goo.GetType().GetProperty("Value", flags);
                    object value = valueProperty != null ? valueProperty.GetValue(goo) : goo;
                    if (value is System.Drawing.Color gdiColour)
                        value = Grasshopper2.Types.Colour.Colour.FromGdi(gdiColour);
                    values.Add(transformValue != null ? transformValue(value) : value);
                }
                trees.Add(Garden.TreeFromList(new Path(indices), values, null, null));
            }

            return trees.Count > 0
                ? Garden.MergeITrees(trees.ToArray())
                : Garden.TreeFromList(Array.Empty<object>(), null, null);
        }

        static Access ReadAccess(object legacyParameter)
        {
            if (legacyParameter == null) return Access.Item;
            PropertyInfo property = legacyParameter.GetType().GetProperty(
                "Access", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            string value = property?.GetValue(legacyParameter)?.ToString();
            if (string.Equals(value, "Tree", StringComparison.OrdinalIgnoreCase)) return Access.Tree;
            if (string.Equals(value, "List", StringComparison.OrdinalIgnoreCase)) return Access.Twig;
            return Access.Item;
        }
    }
}
