using System;
using System.Collections.Generic;
using Grasshopper2.Doc.Migration;

namespace Nuclei4.GH2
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
                "cffdbaf3-8d33-4b38-9cad-c264af9fc3f4", "e205fe77-7bf7-4d17-9cb8-4dc99c3b9884", 4, 1), IdentityInputMap(4)));

            // Same-ID components: schemas retain the leading ports. Counts are the
            // legacy schema widths, so new optional GH2 ports keep their component defaults.
            AddIdentity(rules, "2cc99696-1f20-4add-82d5-a317c252edb8", 7, 1); // GPU Volume to Mesh
            AddIdentity(rules, "117cfcd7-ca25-4b01-8d76-688e2661ebb6", 1, 1); // Iterations
            AddIdentity(rules, "d077c7a9-1db6-410c-87f9-917a0c3a353d", 1, 1); // Particle Neighbour Count
            AddIdentity(rules, "f11f6319-1d69-4c97-8734-17c3f6a13b4a", 1, 1); // Particle Positions
            AddIdentity(rules, "0a97c625-4da3-4143-89c6-d88249de8741", 1, 1); // Particle Trail Points
            AddIdentity(rules, "59e6dba6-2cec-4873-8b54-9f099d3599c2", 1, 1); // Particle Vectors
            AddIdentity(rules, "b8f690ec-1e23-46c8-8fa4-4d3369cacfdf", 6, 1); // Death Settings
            AddIdentity(rules, "7e505abb-dc4f-4226-a922-f92e25ab70da", 6, 1); // Division Settings
            AddIdentity(rules, "0224814f-9543-481b-9ec0-5f206c39b408", 5, 1); // Population Settings
            AddIdentity(rules, "f4f3534c-1921-448d-b785-dd0854bc8bed", 2, 1); // Parent Voxel
            rules.Add(WithPersistentInputs(new NucleiGh1VoxelAttractorMigrator(
                "59741edd-30fb-42a7-93cb-26f7dee3e03b",
                "59741edd-30fb-42a7-93cb-26f7dee3e03b"), IdentityInputMap(5))); // Curve Attractor
            rules.Add(WithPersistentInputs(new NucleiGh1VoxelAttractorMigrator(
                "6bb5c231-45a2-4fd8-8698-93da2b8631aa",
                "6bb5c231-45a2-4fd8-8698-93da2b8631aa"), IdentityInputMap(5))); // Mesh Attractor
            rules.Add(WithPersistentInputs(new NucleiGh1VoxelAttractorMigrator(
                "a0ac8ea3-c26e-4852-8e48-e507d0cc6132",
                "a0ac8ea3-c26e-4852-8e48-e507d0cc6132"), IdentityInputMap(5))); // Point Attractor
            AddIdentity(rules, "f02270d9-89f0-4465-93ac-750061478aed", 1, 1); // Voxel Box Extractor
            AddIdentity(rules, "deb55383-1cb3-4b17-8d01-cc05d1b9c635", 1, 1); // Voxel Point Extractor
            AddIdentity(rules, "9668d334-4d67-464e-9e19-c581c49c26a7", 2, 1); // Voxel Values Extractor
            AddIdentity(rules, "8f334745-181f-4bf2-a60f-4b11bbdfcc8b", 1, 1); // Voxel Vector Extractor
            const string imageMapperId = "d33e509c-f8ae-41b3-83e3-40e33685396f";
            rules.Add(new NucleiGh1ImageMapperMigrator(WithPersistentInputs(
                Gh1MigrationRule.Identity(imageMapperId, imageMapperId, 4, 1), IdentityInputMap(4)))); // Image Mapper
            AddIdentity(rules, "74684ab4-cbf5-4cc1-a75a-4253eb83599b", 2, 3); // Mesh Inclusion
            AddIdentity(rules, "99408ead-53f2-4ecb-8d3d-afd2f4dca58c", 7, 3); // Periodic Surface
            AddIdentity(rules, "0a968da4-646c-41fb-b48c-7e1d6c258d94", 6, 1); // Blend All Values
            AddIdentity(rules, "6a35ef3b-11f7-4d48-8103-683e82b2dd5d", 3, 1); // Define Voxel Values
            AddIdentity(rules, "ee2dadbd-e610-457d-8a08-e603062c4a45", 5, 1); // Blend All Vectors
            AddIdentity(rules, "c4f37772-d03a-44a5-bd50-755442b1c5f3", 1, 1); // Discretize Vectors
            AddIdentity(rules, "fd6a6fc7-5500-464d-9c1f-94de266ab994", 3, 1); // Define Voxel Vectors
            AddIdentity(rules, "9fb92daa-e99b-4ac3-985a-b985ad7bcf62", 2, 1); // Voxel Difference
            rules.Add(new NucleiGh1VoxelMergeMigrator(
                "e1c26fa2-35ea-4c83-8f1b-df7d90280196",
                "e1c26fa2-35ea-4c83-8f1b-df7d90280196")); // Voxel Intersection
            rules.Add(new NucleiGh1VoxelMergeMigrator(
                "0e3c0d1c-1057-4f08-9368-a0078a3d9d35",
                "0e3c0d1c-1057-4f08-9368-a0078a3d9d35")); // Voxel Union

            // Renamed GH2 components. Explicit maps document the legacy port order.
            rules.Add(Explicit("a3940a4d-9015-411c-9ffa-e38ecc90d394", "c1b9afbb-51b0-4856-8a06-e08f43e2aa11",
                new[] { (0, 0), (1, 1), (2, 2), (3, 3) }, new[] { (0, 0) })); // Voxel Constructor
            rules.Add(Explicit("24ede5e7-2957-4f98-8f83-80c6f5dfd31f", "e0d3ee8d-d46c-4cda-87c3-b6ced5f6ca4a",
                new[] { (0, 0), (1, 1), (2, 2), (3, 3), (4, 4), (5, 5), (6, 6), (7, 7), (8, 8), (9, 9) }, new[] { (0, 0) })); // Slime Particle Group
            rules.Add(Explicit("3eab04d8-68ed-476d-b33d-a8633418ab12", "82ed55bc-4631-483b-a60d-e6286f3c0873",
                new[] { (0, 0), (1, 1), (2, 2), (3, 3), (4, 4), (5, 5), (6, 6), (7, 7), (8, 8) }, new[] { (0, 0) })); // Ant Particle Group
            rules.Add(new NucleiGh1VoxelSettingsSlimeMigrator()); // Slime Voxel Settings, including legacy input schemas
            rules.Add(Explicit("3486cda4-b3f3-47a1-886b-f047d6d7a13a", "fcd9841f-29d5-4ad6-a761-e4ba23cbd358",
                new[] { (0, 0), (1, 1), (2, 2), (3, 3), (4, 4), (5, 5) }, new[] { (0, 0) })); // Ant Voxel Settings
            rules.Add(Explicit("43b61a51-6086-4cea-98f9-e482a7b6d57f", "2f58a84b-dcff-4baa-9dd5-9d3e0b68dcec",
                new[] { (0, 0) }, new[] { (0, 0) })); // Wrap Voxel Settings
            rules.Add(Explicit("9c28782b-f3db-40e3-8bd7-f099d8b62ae3", "6635fd68-8228-4c3d-9a23-55c33a79a02b",
                new[] { (0, 0), (1, 1), (2, 2) }, new[] { (0, 0) })); // Ant/Slime interaction settings
            rules.Add(Explicit("cd0bb03c-2b66-4dbb-864e-02015f0255e7", "2144bc9a-024c-49d7-a47e-4d1ac6db38ee",
                new[] { (0, 0) }, new[] { (0, 0) })); // Trail Settings
            rules.Add(Explicit("60649521-0784-4a2e-8dfa-27e4a04600ac", "47c50ef6-4d72-4b38-ad43-b961150cca79",
                new[] { (0, 0), (1, 1) }, Array.Empty<(int, int)>())); // Particle Preview
            rules.Add(Explicit("b17ecf97-0425-4ae2-a6b0-b3f869a5bc72", "4d0e0a86-c904-4736-b303-a008c8e86719",
                new[] { (0, 0), (1, 1), (2, 2) }, Array.Empty<(int, int)>())); // Trail Preview
            rules.Add(Explicit("fb2ea9fc-5963-4587-b09b-0422f61174db", "d49a5341-d18d-4ac8-a890-279fc65f38d0",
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
            rules.Add(new NucleiGh1GenericParameterMigrator("9247c2b8-6a33-4f72-b385-ddd1a1e25323")); // Particle parameter
            rules.Add(new NucleiGh1GenericParameterMigrator("e480f2e7-279f-4b31-a16e-ca5058446daa")); // ParticleGroup parameter

            // Hostless table checks verify the ids and migration API registration, but
            // parameter data and incoming/outgoing wires still need Rhino Convert1 checks.
            return rules;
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
