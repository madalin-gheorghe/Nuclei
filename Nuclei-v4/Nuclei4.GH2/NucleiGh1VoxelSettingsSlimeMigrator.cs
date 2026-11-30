using System;
using Grasshopper2.Doc;
using Grasshopper2.Doc.Migration;
using Grasshopper2.Interop;

namespace Nuclei4.GH2
{
    /// <summary>
    /// Keeps the historical GH1 Voxel Settings Slime port orders and the older
    /// Gradual value meaning when converting saved definitions.
    /// </summary>
    public sealed class NucleiGh1VoxelSettingsSlimeMigrator : IMigrateComponent, IMigrateBase
    {
        private static readonly Guid Gh1Id = new Guid("dc1f1c7b-2376-487d-a4ac-d14d9cad856d");
        private static readonly Guid Gh2Id = new Guid("72a80f2e-0bcf-4a87-ac17-c1decb2d20b6");

        public Guid Grasshopper1Id => Gh1Id;

        public IDocumentObject Migrate(IGH_Component component)
        {
            if (component == null)
                throw new ArgumentNullException(nameof(component));

            string[] names = new string[component.InputCount];
            for (int i = 0; i < names.Length; i++)
                names[i] = component.Input(i)?.Name ?? string.Empty;

            Gh1MigrationRule rule;
            if (Matches(names, "Diffuse Rate", "Diffuse Range", "Decay Rate", "Gradual"))
            {
                // Original V4 order. The legacy Gradual input means 1 - Falloff.
                rule = new Gh1MigrationRule(Gh1Id.ToString(), Gh2Id.ToString(),
                    new[] { (0, 0), (1, 3), (2, 1), (3, 2) }, new[] { (0, 0) });
                rule.WithExpression(2, "1-x");
            }
            else if (Matches(names, "Diffuse Rate", "Diffuse Range", "Decay Rate"))
            {
                // Pre-Gradual V4 archives preserve the default Falloff value of zero.
                rule = new Gh1MigrationRule(Gh1Id.ToString(), Gh2Id.ToString(),
                    new[] { (0, 0), (1, 3), (2, 1) }, new[] { (0, 0) });
            }
            else if (names.Length == 4 && names[2].StartsWith("Gradual", StringComparison.Ordinal))
            {
                // The current GH1 component normalizes legacy archives to modern
                // port order but retains the legacy meaning on input 2.
                rule = Gh1MigrationRule.Identity(Gh1Id.ToString(), Gh2Id.ToString(), 4, 1);
                rule.WithExpression(2, "1-x");
            }
            else
            {
                // Current schema: Diffuse, Decay, Falloff, Range.
                rule = Gh1MigrationRule.Identity(Gh1Id.ToString(), Gh2Id.ToString(),
                    Math.Min(names.Length, 4), 1);
            }

            (int LegacyInput, int Gh2Input)[] inputMap;
            Func<int, object, object> valueTransform = null;
            if (Matches(names, "Diffuse Rate", "Diffuse Range", "Decay Rate", "Gradual"))
            {
                inputMap = new[] { (0, 0), (1, 3), (2, 1), (3, 2) };
                valueTransform = (legacyIndex, value) => legacyIndex == 3 ? OneMinus(value) : value;
            }
            else if (names.Length == 4 && names[2].StartsWith("Gradual", StringComparison.Ordinal))
            {
                inputMap = new[] { (0, 0), (1, 1), (2, 2), (3, 3) };
                valueTransform = (legacyIndex, value) => legacyIndex == 2 ? OneMinus(value) : value;
            }
            else if (Matches(names, "Diffuse Rate", "Diffuse Range", "Decay Rate"))
            {
                inputMap = new[] { (0, 0), (1, 3), (2, 1) };
            }
            else
            {
                int count = Math.Min(names.Length, 4);
                inputMap = new (int, int)[count];
                for (int i = 0; i < count; i++) inputMap[i] = (i, i);
            }

            return new NucleiGh1ComponentDataMigrator((IMigrateComponent)rule, inputMap, valueTransform)
                .Migrate(component);
        }

        private static object OneMinus(object value) => 1.0 - Convert.ToDouble(value);

        private static bool Matches(string[] actual, params string[] expected)
        {
            if (actual.Length != expected.Length)
                return false;
            for (int i = 0; i < expected.Length; i++)
                if (!string.Equals(actual[i], expected[i], StringComparison.Ordinal))
                    return false;
            return true;
        }
    }
}
