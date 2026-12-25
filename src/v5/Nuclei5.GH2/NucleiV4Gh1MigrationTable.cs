using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Grasshopper2.Doc.Migration;

namespace Nuclei5.GH2
{
    /// <summary>
    /// Migration ledger for the reviewed Nuclei V4 GH1 component and parameter IDs.
    /// GH1 IDs are component/parameter GUIDs; GH2 IDs are IoIds. Port indices are zero-based.
    /// GH2's plug-in scanner harvests this table because it is a public exported type.
    /// </summary>
    public sealed class NucleiV4Gh1MigrationTable : IMigrationTable
    {
        public IEnumerable<IMigrateBase> CreateMigrators()
        {
            var rules = new List<IMigrateBase>();

            // GH1 Point Charge requires a real GH2 field rather than generic interop.
            rules.Add(WithPersistentInputs(Gh1MigrationRule.Identity(
                "cffdbaf3-8d33-4b38-9cad-c264af9fc3f4", "2e612043-43d1-4103-5fc3-d7417dc4e0aa", 4, 1), IdentityInputMap(4)));

            // Same-ID components: schemas retain the leading ports. Counts are the
            // legacy schema widths, so new optional GH2 ports keep their component defaults.
            AddIdentity(rules, "f5804c37-e777-9df5-352c-50102cbfa311", 7, 1); // GPU Volume to Mesh
            AddIdentity(rules, "1236c090-2260-79e0-c8dd-0d92f83b4f49", 1, 1); // Iterations
            AddIdentity(rules, "904e7007-860e-c0d6-84cc-ea988d89c8c1", 1, 1); // Particle Neighbour Count
            AddIdentity(rules, "20367c30-6dff-c34b-a5e1-673bfafb4d40", 1, 1); // Particle Positions
            AddIdentity(rules, "5ad0af39-27dc-2c6b-51cf-cc38e9c23ebd", 1, 1); // Particle Trail Points
            AddIdentity(rules, "805f9a3a-d26d-5de8-a871-40497f1cf855", 1, 1); // Particle Vectors
            AddIdentity(rules, "d46e54cb-e467-63be-ce4b-0c0952a97408", 6, 1); // Death Settings
            AddIdentity(rules, "bc5cf393-5925-438d-d1ba-79f5894f1b90", 6, 1); // Division Settings
            AddIdentity(rules, "d1e2a12e-8021-6422-1f14-1badbdf849e3", 5, 1); // Population Settings
            AddIdentity(rules, "81aa4f89-1cc4-5e92-8cec-296de544d896", 2, 1); // Parent Voxel
            rules.Add(WithPersistentInputs(new NucleiGh1VoxelAttractorMigrator(
                "37950684-dd6e-9466-2d1e-8d3ae917dc5d",
                "37950684-dd6e-9466-2d1e-8d3ae917dc5d"), IdentityInputMap(5))); // Curve Attractor
            rules.Add(WithPersistentInputs(new NucleiGh1VoxelAttractorMigrator(
                "6461d599-13fc-e86e-ad18-019e89fce368",
                "6461d599-13fc-e86e-ad18-019e89fce368"), IdentityInputMap(5))); // Mesh Attractor
            rules.Add(WithPersistentInputs(new NucleiGh1VoxelAttractorMigrator(
                "6f039cbf-7d8c-1f51-403f-2ebf7d8c0a71",
                "6f039cbf-7d8c-1f51-403f-2ebf7d8c0a71"), IdentityInputMap(5))); // Point Attractor
            AddIdentity(rules, "9b5aab33-6f52-93e8-29a3-8c4c5d8849ef", 1, 1); // Voxel Box Extractor
            AddIdentity(rules, "a6f8acaa-c535-a984-7189-af603ef4f85a", 1, 1); // Voxel Point Extractor
            AddIdentity(rules, "19915995-a902-2139-b49b-d04f5102f5d0", 2, 1); // Voxel Values Extractor
            AddIdentity(rules, "9aaa15a4-b763-64ab-3d8c-b8f505771c94", 1, 1); // Voxel Vector Extractor
            const string imageMapperId = "3ad9a0ca-429b-038b-5fe0-f8068230078f";
            rules.Add(new NucleiGh1ImageMapperMigrator(WithPersistentInputs(
                Gh1MigrationRule.Identity(imageMapperId, imageMapperId, 4, 1), IdentityInputMap(4)))); // Image Mapper
            AddIdentity(rules, "625c243f-0d94-5b3e-aef7-b81a518b1113", 2, 3); // Mesh Inclusion
            AddIdentity(rules, "a2301b39-4431-6282-aeb3-dbcb8dcc4113", 7, 3); // Periodic Surface
            AddIdentity(rules, "49c3776b-e1ec-315c-968f-db006acbf91f", 6, 1); // Blend All Values
            AddIdentity(rules, "c919a979-b818-e701-3b25-ef0b983d8940", 3, 1); // Define Voxel Values
            AddIdentity(rules, "59186bda-efa5-5de4-c7f8-6caf7a85f628", 5, 1); // Blend All Vectors
            AddIdentity(rules, "86b0ef45-4dec-a1c0-08ea-ce430283e93e", 1, 1); // Discretize Vectors
            AddIdentity(rules, "b7f23ad2-b578-c28a-ed0f-d706fac19610", 3, 1); // Define Voxel Vectors
            AddIdentity(rules, "a62c4c70-295e-6ffa-53ef-7aad7860fcd1", 2, 1); // Voxel Difference
            rules.Add(new NucleiGh1VoxelMergeMigrator(
                "6cc1e54d-d514-0dd9-a79a-678fa21c3843",
                "6cc1e54d-d514-0dd9-a79a-678fa21c3843")); // Voxel Intersection
            rules.Add(new NucleiGh1VoxelMergeMigrator(
                "c15e2ca4-dd77-ac8a-31ce-67603d65fcdb",
                "c15e2ca4-dd77-ac8a-31ce-67603d65fcdb")); // Voxel Union

            // Renamed GH2 components. Explicit maps document the legacy port order.
            rules.Add(Explicit("57e1adeb-d6de-6d29-dc96-6d876f995468", "181b1549-cb8a-9f84-ab2c-fa09d3a6449e",
                new[] { (0, 0), (1, 1), (2, 2), (3, 3) }, new[] { (0, 0) })); // Voxel Constructor
            rules.Add(Explicit("5dbcbb21-8e6a-c3f4-101a-7811d7162381", "c81c1e99-0318-8510-e1f8-d8c716a1e791",
                new[] { (0, 0), (1, 1), (2, 2), (3, 3), (4, 4), (5, 5), (6, 6), (7, 7), (8, 8), (9, 9) }, new[] { (0, 0) })); // Slime Particle Group
            rules.Add(Explicit("a192d664-f9c8-50d8-024c-8d0a54c960d1", "0396cec1-a8f4-6049-a179-aae0d30515b7",
                new[] { (0, 0), (1, 1), (2, 2), (3, 3), (4, 4), (5, 5), (6, 6), (7, 7), (8, 8) }, new[] { (0, 0) })); // Ant Particle Group
            rules.Add(new NucleiGh1VoxelSettingsSlimeMigrator()); // Slime Voxel Settings, including legacy input schemas
            rules.Add(Explicit("beb22ccf-967a-a026-939f-21af938b895a", "60a2519d-4aa1-264d-3091-ab18e00fba9f",
                new[] { (0, 0), (1, 1), (2, 2), (3, 3), (4, 4), (5, 5) }, new[] { (0, 0) })); // Ant Voxel Settings
            rules.Add(Explicit("5ec80293-7cf9-9b30-311b-0761fe728a25", "a6fc2bba-3b14-89b9-effc-1bac514a1a71",
                new[] { (0, 0) }, new[] { (0, 0) })); // Wrap Voxel Settings
            rules.Add(Explicit("df3792de-6dd0-ffbd-44d7-5ebb999cebc6", "1f8d25a7-4d42-1075-4dd0-c244ecf5db72",
                new[] { (0, 0), (1, 1), (2, 2) }, new[] { (0, 0) })); // Ant/Slime interaction settings
            rules.Add(Explicit("3883dcd9-93d1-13dc-e859-cddbcedaf2e1", "8dcef362-d295-63ea-275d-ba153aaa6a3a",
                new[] { (0, 0) }, new[] { (0, 0) })); // Trail Settings
            rules.Add(Explicit("0a6582cb-fc0f-3380-370d-7f143c320a73", "4bcac054-a5ae-a631-71b7-b3e52bd85787",
                new[] { (0, 0), (1, 1) }, Array.Empty<(int, int)>())); // Particle Preview
            rules.Add(Explicit("f7d814d5-b46b-cf9a-85a0-e6c60aceae91", "e85d5572-c43c-08f0-5819-d3883a6df0c4",
                new[] { (0, 0), (1, 1), (2, 2) }, Array.Empty<(int, int)>())); // Trail Preview
            rules.Add(Explicit("72985250-41cd-2dd4-7db0-57828a1ca248", "9c86a280-4d21-8891-d310-5e4633a850a9",
                new[] { (0, 0), (1, 1), (2, 2), (3, 3), (4, 4) }, Array.Empty<(int, int)>())); // Voxel Preview

            // Legacy SolverGPU: Reset,Voxels,Particles,Settings. GH2 inserts Run
            // after Reset. Keep saved data on those same semantic endpoints.
            rules.Add(WithPersistentInputs(new NucleiGh1SolverMigrator(),
                new[] { (0, 0), (1, 2), (2, 3), (3, 4) }));

            // Hostless tests may invoke these rules directly to verify component schemas,
            // mapped values, defaults, and dynamic-port construction. They do not execute
            // GH2 DocumentIO's whole-document wire reconstruction. Complete archive
            // migration checks must run inside Rhino 9 using DocumentIO.Convert1 and should
            // assert mapped wire endpoints, saved values, and dynamic-port order/access.
            // The full converted slime workflow must then be compared against GH1 at a fixed
            // simulation iteration. GH_Document creation currently crosses Rhino native
            // initialization, so whole-archive conversion is not a hostless fixture here.
            //
            // GH1's custom Particle and ParticleGroup parameter GUIDs are not components;
            // the GH2 generic parameter accepts both legacy runtime values and the GH2
            // built-in migrator preserves the standard parameter metadata and data.
            rules.Add(new NucleiGh1GenericParameterMigrator("48606ea7-fef5-b36e-997e-c2521913cc10")); // Particle parameter
            rules.Add(new NucleiGh1GenericParameterMigrator("0825e87c-5048-519b-bb28-9df51012ecb9")); // ParticleGroup parameter

            // Hostless table checks verify the ids and migration API registration, but
            // parameter data and incoming/outgoing wires still need Rhino Convert1 checks.
            AddIdentity(rules, "d20d11cb-3c61-eaa3-57fc-2ec439048d3c", 3, 1);
            AddIdentity(rules, "4af2a011-5a66-a98d-4f25-a15499f8d759", 2, 1);
            AddIdentity(rules, "833a8716-e845-8897-8689-a8604ce34739", 2, 1);
            AddIdentity(rules, "33b64abb-a508-8f3e-f78b-e333a559a7fd", 4, 1);
            AddIdentity(rules, "c56e7ff3-b896-abec-ba19-0a717692c5d5", 3, 4);
            using var manifest = typeof(NucleiV4Gh1MigrationTable).Assembly.GetManifestResourceStream("Nuclei5.GH2.Gh1Ids.json")
                ?? throw new InvalidOperationException("N5 GH1 migration IDs are missing.");
            var n5 = JsonSerializer.Deserialize<Dictionary<string, Guid>>(manifest).Values.ToHashSet();
            return rules.Where(rule => rule switch
            {
                IMigrateComponent component => n5.Contains(component.Grasshopper1Id),
                IMigrateParameter parameter => n5.Contains(parameter.Grasshopper1Id),
                _ => false
            }).ToArray();
        }

        private static void AddIdentity(List<IMigrateBase> rules, string id, int inputs, int outputs) =>
            rules.Add(WithPersistentInputs(
                Gh1MigrationRule.Identity(id, id, inputs, outputs), IdentityInputMap(inputs)));

        private static IMigrateBase Explicit(string gh1, string gh2, (int, int)[] inputs, (int, int)[] outputs) =>
            WithPersistentInputs(new Gh1MigrationRule(gh1, gh2, inputs, outputs), inputs);

        private static NucleiGh1ComponentDataMigrator WithPersistentInputs(
            IMigrateComponent inner,
            (int LegacyInput, int Gh2Input)[] inputs,
            Func<int, object, object> valueTransform = null) =>
            new NucleiGh1ComponentDataMigrator(inner, inputs, valueTransform);

        private static (int LegacyInput, int Gh2Input)[] IdentityInputMap(int count)
        {
            var map = new (int LegacyInput, int Gh2Input)[count];
            for (int i = 0; i < count; i++) map[i] = (i, i);
            return map;
        }
    }
}
