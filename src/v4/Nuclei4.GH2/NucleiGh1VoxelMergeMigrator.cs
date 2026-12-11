using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using Grasshopper2.Components;
using Grasshopper2.Doc;
using Grasshopper2.Doc.Migration;
using Grasshopper2.Interop;

namespace Nuclei4.GH2
{
    /// <summary>
    /// Preserves the variable voxel inputs and menu mode of the GH1 Union and
    /// Intersection components with the same menu choice in GH2.
    /// </summary>
    public sealed class NucleiGh1VoxelMergeMigrator : IMigrateComponent, IMigrateBase
    {
        private readonly Guid _grasshopper1Id;
        private readonly Guid _grasshopper2Id;

        public NucleiGh1VoxelMergeMigrator(string grasshopper1Id, string grasshopper2Id)
        {
            _grasshopper1Id = new Guid(grasshopper1Id);
            _grasshopper2Id = new Guid(grasshopper2Id);
        }

        public Guid Grasshopper1Id => _grasshopper1Id;

        public IDocumentObject Migrate(IGH_Component component)
        {
            if (component == null)
                throw new ArgumentNullException(nameof(component));

            int inputCount = component.InputCount;
            if (inputCount < 2)
                throw new InvalidOperationException("A V4 voxel merge component must retain at least two inputs.");

            var rule = new Gh1MigrationRule(
                _grasshopper1Id.ToString("D"),
                _grasshopper2Id.ToString("D"),
                new[] { (0, 0), (1, 1) },
                new[] { (0, 0) });

            // The destination starts as V1, V2. Permit each legacy
            // variable input through the base migration, then restore it after
            // inserting the matching GH2 Voxel input.
            for (int i = 2; i < inputCount; i++)
                rule.Dropping(i);

            if (!(((IMigrateComponent)rule).Migrate(component) is Component migrated))
                throw new InvalidOperationException("The GH2 voxel merge component could not be created.");
            if (migrated is not Gh2VoxelMergeComponent merge)
                throw new InvalidOperationException("The GH2 voxel merge menu is unavailable.");
            merge.SetMergeMode(ReadMergeMode(component));

            for (int i = 2; i < inputCount; i++)
                migrated.DoCreateParameter(Side.Input, i, null);

            if (inputCount > 2)
            {
                var extraInputs = new (int, int)[inputCount - 2];
                for (int i = 2; i < inputCount; i++)
                    extraInputs[i - 2] = (i, i);

                component.TransferInputs(migrated, extraInputs);
            }

            // Preserve labels from saved GH1 parameters. The migration rule and
            // TransferInputs move the component's schema and connections, but
            // GH2's generated V1/V2/... names otherwise replace user nicknames.
            object legacyComponent = component.UnderlyingObject;
            IList legacyInputs = ReadLegacyInputs(legacyComponent);
            var destinationInputs = migrated.Parameters.Inputs.ToArray();
            int labelCount = Math.Min(inputCount, Math.Min(legacyInputs.Count, destinationInputs.Length));
            for (int i = 0; i < labelCount; i++)
            {
                object legacyInput = legacyInputs[i];
                PropertyInfo nickname = legacyInput?.GetType().GetProperty("NickName");
                string label = nickname?.GetValue(legacyInput) as string;
                if (!string.IsNullOrEmpty(label))
                    destinationInputs[i].UserName = label;

                destinationInputs[i].PersistentDataWeak =
                    NucleiGh1GenericParameterMigrator.ReadPersistentData(
                        legacyInput, destinationInputs[i].PersistentDataWeak);
            }

            return migrated;
        }

        private static IList ReadLegacyInputs(object legacyComponent)
        {
            if (legacyComponent == null)
                return Array.Empty<object>();

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            object parameterServer = legacyComponent.GetType().GetProperty("Params", flags)?.GetValue(legacyComponent);
            object inputs = parameterServer?.GetType().GetProperty("Input", flags)?.GetValue(parameterServer);
            return inputs as IList ?? Array.Empty<object>();
        }

        private static int ReadMergeMode(IGH_Component component)
        {
            object legacyComponent = component.UnderlyingObject;
            if (legacyComponent == null)
                throw new InvalidOperationException("The GH1 voxel merge component is unavailable.");

            Type type = legacyComponent.GetType();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            FieldInfo minimumField = type.GetField("min", flags);
            FieldInfo maximumField = type.GetField("max", flags);
            if (minimumField == null || maximumField == null ||
                minimumField.FieldType != typeof(bool) || maximumField.FieldType != typeof(bool))
            {
                throw new InvalidOperationException("The GH1 voxel merge mode fields were not found.");
            }

            // Match V4's currentMergeMode priority if a legacy archive contains
            // inconsistent flags: Minimum, then Maximum, otherwise Average.
            if ((bool)minimumField.GetValue(legacyComponent))
                return 1;
            if ((bool)maximumField.GetValue(legacyComponent))
                return 2;
            return 0;
        }
    }
}
