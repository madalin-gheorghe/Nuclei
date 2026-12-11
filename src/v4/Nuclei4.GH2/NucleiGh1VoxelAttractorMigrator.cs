using System;
using System.Reflection;
using Grasshopper2.Doc;
using Grasshopper2.Doc.Migration;
using Grasshopper2.Interop;

namespace Nuclei4.GH2
{
    /// <summary>
    /// Preserves GH1's serialized Minimum/Maximum/Average menu selection in the
    /// GH2 context menu for point, curve and mesh attractors.
    /// </summary>
    public sealed class NucleiGh1VoxelAttractorMigrator : IMigrateComponent, IMigrateBase
    {
        private readonly Guid _grasshopper1Id;
        private readonly Guid _grasshopper2Id;

        public NucleiGh1VoxelAttractorMigrator(string grasshopper1Id, string grasshopper2Id)
        {
            _grasshopper1Id = new Guid(grasshopper1Id);
            _grasshopper2Id = new Guid(grasshopper2Id);
        }

        public Guid Grasshopper1Id => _grasshopper1Id;

        public IDocumentObject Migrate(IGH_Component component)
        {
            if (component == null)
                throw new ArgumentNullException(nameof(component));
            if (component.InputCount != 5 || component.OutputCount != 4)
                throw new InvalidOperationException("A V4 voxel attractor must have five inputs and four outputs.");

            var rule = new Gh1MigrationRule(
                _grasshopper1Id.ToString("D"),
                _grasshopper2Id.ToString("D"),
                new[] { (0, 0), (1, 1), (2, 2), (3, 3), (4, 4) },
                new[] { (0, 0), (1, 1), (2, 2), (3, 3) });
            var migrated = ((IMigrateComponent)rule).Migrate(component);
            if (migrated is not Gh2VoxelAttractorComponent attractor)
                throw new InvalidOperationException("The GH1 attractor did not migrate to a Nuclei attractor.");
            attractor.SetDistanceMode(ReadDistanceMode(component));
            return migrated;
        }

        private static int ReadDistanceMode(IGH_Component component)
        {
            object legacyComponent = component.UnderlyingObject;
            if (legacyComponent == null)
                throw new InvalidOperationException("The GH1 voxel attractor is unavailable.");

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            Type type = legacyComponent.GetType();
            FieldInfo minimumField = type.GetField("min", flags);
            FieldInfo maximumField = type.GetField("max", flags);
            FieldInfo averageField = type.GetField("average", flags);
            if (!IsBoolean(minimumField) || !IsBoolean(maximumField) || !IsBoolean(averageField))
                throw new InvalidOperationException("The GH1 voxel attractor distance mode fields were not found.");

            return MapDistanceMode(
                (bool)minimumField.GetValue(legacyComponent),
                (bool)maximumField.GetValue(legacyComponent),
                (bool)averageField.GetValue(legacyComponent));
        }

        internal static int MapDistanceMode(bool minimum, bool maximum, bool average)
        {
            // V4 menu commands select one mode exclusively; -1 preserves an
            // older or edited archive where none of the three flags is set.
            if (minimum) return 0;
            if (maximum) return 1;
            if (average) return 2;
            return -1;
        }

        private static bool IsBoolean(FieldInfo field) =>
            field != null && field.FieldType == typeof(bool);
    }
}
