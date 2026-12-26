using System.Runtime.CompilerServices;

internal static partial class Program
{
    static object FoodEngine(object input, object settings) => RequiredType("Nuclei4.GpuFullSlimeSolverEngine")
        .GetConstructors(Instance).Single(c => c.GetParameters().Length == 8)
        .Invoke(new[] { input, RuntimeHelpers.GetUninitializedObject(RequiredType("Nuclei4.Gh1GpuSolverOutputSink")), settings, false, false, false, 0, 1 });

    static void CheckLegacyFoodMaps()
    {
        object grid = RequiredType("Nuclei4.VoxelGridData").GetMethod("CreateFullDomain", Static)!
            .Invoke(null, new object[] { 2, 1, 1, 1d })!;
        foreach (bool legacyFirst in new[] { false, true })
        {
            object first = Invoke(grid, "WithScalarValues", legacyFirst ? 13 : 6, new double[] { 1, 4 })!;
            object merged = Invoke(first, "WithScalarValues", legacyFirst ? 6 : 13, new double[] { 3, 2 })!;
            foreach (int index in new[] { 6, 13 })
            {
                Assert((double)Invoke(merged, "GetScalarValue", index, 0)! == 3, "Legacy Food lost the larger first voxel.");
                Assert((double)Invoke(merged, "GetScalarValue", index, 1)! == 4, "Legacy Food lost the larger second voxel.");
            }
        }
        var inputs = Array.CreateInstance(grid.GetType(), 2);
        inputs.SetValue(Invoke(grid, "WithScalarValues", 6, new double[] { 1, 4 }), 0);
        inputs.SetValue(Invoke(grid, "WithScalarValues", 13, new double[] { 3, 2 }), 1);
        object average = Enum.Parse(RequiredType("Nuclei4.VoxelGridMergeMode"), "Average");
        object union = RequiredType("Nuclei4.VoxelGridCombiner").GetMethod("Union", Static)!.Invoke(null, new[] { inputs, average })!;
        Assert((double)Invoke(union, "GetScalarValue", 6, 0)! == 3 && (double)Invoke(union, "GetScalarValue", 6, 1)! == 4,
            "Combining separately authored legacy Food maps did not preserve their per-voxel maximum.");
        Console.WriteLine("PASS: saved Food indices 6 and 13 merge by per-voxel maximum in either order and across branches.");
    }

    static void CheckSlimeTrailAndAntFood()
    {
        const int size = 17, n = size * size;
        const int target = 6 * size + 6;
        var f = new Fixture("shared-food", size, size, 1, 0, true, 0, 0, 0, 0, Masks: false, Limits: false, Particles: false);
        object input = CreateInput(f), settings = CreateSettings(f);
        Set(input, "HasSlimeParticles", true);
        Set(input, "GroupCount", 2);
        Set(input, "ParticleCount", 2);
        Set(input, "ParticlePositionsXyz", new[] { 5.5f, 6.5f, .5f, 6.5f, 9.5f, .5f });
        Set(input, "ParticleDirectionsXyz", new[] { 1f, 0f, 0f, 0f, -1f, 0f });
        Set(input, "ParticleYAxesXyz", new[] { 0f, 1f, 0f, 1f, 0f, 0f });
        Set(input, "ParticleHomesXyz", new[] { 5.5f, 6.5f, .5f, 6.5f, 14.5f, .5f });
        Set(input, "ParticleParentIndices", new[] { 5 * size + 6, 6 * size + 9 });
        Set(input, "ParticleGroupIndices", new[] { 0, 1 });
        Set(input, "ParticleAges", new[] { 120, 120 });
        Set(input, "ParticleAntStates", new[] { 0u, 0u });
        Set(input, "ParticleAntLaunchBoundaryStates", new[] { 1u, 1u });
        Set(input, "GroupData0", new[] { 1f, 1f, 0f, 0f, 1f, 1f, 0f, 0f });
        Set(input, "GroupData1", new[] { 0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f });
        Set(input, "GroupColorData", new float[8]);
        foreach (string field in new[] { "VoxelDensity", "AntFoodPheromone", "AntBasePheromone" })
            Set(input, field, new float[n]);
        object dimension = RequiredType("Nuclei4.SolverGpuDimensionMode").GetMethod("FromResolution", Static)!
            .Invoke(null, new object[] { size, size, 1 })!;
        Set(input, "InitialFood", new float[n]);
        using (var empty = (IDisposable)FoodEngine(input, settings))
        {
            Invoke(empty, "Step", settings, dimension, 2, false, false, false);
            var afterSlime = Snapshot(empty);
            Assert(BitConverter.ToSingle(afterSlime["densityReadback"], target * sizeof(float)) > 0, "Slime did not deposit chemoattractant.");
            Assert(afterSlime["foodReadback"].All(value => value == 0), "Slime created Food in an empty field.");
        }

        var food = new float[n];
        food[target] = .5f;
        Set(input, "InitialFood", food);
        using var engine = (IDisposable)FoodEngine(input, settings);
        Invoke(engine, "Step", settings, dimension, 2, false, false, false);
        var beforeAnt = Snapshot(engine);
        uint initialFood = BitConverter.ToUInt32(beforeAnt["foodReadback"], target * sizeof(uint));
        Assert(initialFood == 512, "Slime changed the authored Food quantity.");
        for (int step = 3; step <= 5; step++)
            Invoke(engine, "Step", settings, dimension, step, false, false, false);
        var after = Snapshot(engine);
        int antState = Get<int>(engine, "particleAntStateOffset");
        Assert(BitConverter.ToUInt32(after["Deposits"], (antState + 1) * sizeof(uint)) == 1, "Ant did not pick up authored Food.");
        Assert(BitConverter.ToUInt32(after["foodReadback"], target * sizeof(uint)) == 0, "Ant pickup did not debit shared Food.");
        Console.WriteLine("PASS: slime deposits chemoattractant without creating or changing Food, then an ant consumes authored Food.");
    }

    static void RunFoodSourceEmission()
    {
        CheckLegacyFoodMaps();
        CheckSlimeTrailAndAntFood();
        int cases = 0;
        foreach (var shape in new[] { (9, 9, 9), (9, 9, 1), (9, 1, 9), (1, 9, 9) })
        foreach (bool mixed in new[] { false, true })
        foreach (bool wrap in new[] { false, true })
        foreach (double diffuse in new[] { 0d, .2d })
        {
            var f = new Fixture("food-emission", shape.Item1, shape.Item2, shape.Item3, 2, wrap, diffuse, .31,
                .031, .073, Masks: false, Limits: false, Particles: false);
            int n = f.X * f.Y * f.Z, center = ((f.X / 2) * f.Y + f.Y / 2) * f.Z + f.Z / 2;
            object settings = CreateSettings(f);
            // Isolate emission from unrelated species coupling.
            Set(settings, "AntSlime", 0d); Set(settings, "SlimeAntFood", 0d); Set(settings, "SlimeAntBase", 0d);
            object dimension = RequiredType("Nuclei4.SolverGpuDimensionMode").GetMethod("FromResolution", Static)!
                .Invoke(null, new object[] { f.X, f.Y, f.Z })!;
            object Input(bool reference)
            {
                object input = CreateInput(f);
                Set(input, "HasSlimeParticles", mixed);
                float[] food = new float[n], scent = new float[n], density = new float[n];
                food[center] = reference ? 0 : 3.25f;
                if (reference) { scent[center] = 3.25f; if (mixed) density[center] = 3.25f; }
                Set(input, "InitialFood", food);
                Set(input, "AntFoodPheromone", scent); Set(input, "AntBasePheromone", new float[n]);
                Set(input, "VoxelDensity", density);
                return input;
            }
            object input = Input(false), expectedInput = Input(true);
            using var actual = (IDisposable)FoodEngine(input, settings);
            using var expected = (IDisposable)FoodEngine(expectedInput, settings);
            Assert(Get<int>(actual, "foodSourceCount") == 1, "Incorrect projection coverage.");
            var initial = Snapshot(actual);
            Invoke(actual, "Step", settings, dimension, 0, false, false, false);
            Invoke(expected, "Step", settings, dimension, 0, false, false, false);
            var a = Snapshot(actual); var b = Snapshot(expected);
            foreach (string field in new[] { "antFoodReadback", "antBaseReadback", "densityReadback" })
                Assert(a[field].AsSpan().SequenceEqual(b[field]), $"Emission/settings mismatch {shape}/{mixed}/{wrap}/{diffuse}/{field}.");
            Assert(initial["foodReadback"].AsSpan().SequenceEqual(a["foodReadback"]), "Emission consumed or moved food.");
            if (diffuse > 0)
                Assert(Enumerable.Range(0, n).Any(i => i != center && BitConverter.ToSingle(a["antFoodReadback"], i * 4) > 0), "Scent did not spread.");
            // Exhaust Food to check that neither scent keeps emitting.
            Invoke(actual, "UploadFoodChannel", new float[n], Get<int>(actual, "foodOffset"));
            for (int step = 1; step <= 3; step++)
            {
                Invoke(actual, "Step", settings, dimension, step, false, false, false);
                Invoke(expected, "Step", settings, dimension, step, false, false, false);
                a = Snapshot(actual); b = Snapshot(expected);
                foreach (string field in new[] { "antFoodReadback", "antBaseReadback", "densityReadback" })
                    Assert(a[field].AsSpan().SequenceEqual(b[field]), "Exhausted food continued emitting: " + field);
            }
            // Reset must rebuild cached locations, including an empty map.
            float[] moved = new float[n]; moved[center + 1] = 2f;
            Set(input, "InitialFood", moved);
            Invoke(actual, "FastReset", input, settings);
            Assert(Get<int>(actual, "foodSourceCount") == 1, "Reset lost relocated source.");
            Invoke(actual, "DispatchFoodSourceProjection", settings, dimension, 0);
            a = Snapshot(actual);
            Assert(BitConverter.ToSingle(a["antFoodReadback"], center * 4) == 0
                && BitConverter.ToSingle(a["antFoodReadback"], (center + 1) * 4) == 2f, "Reset emitted from stale source location.");
            Set(input, "InitialFood", new float[n]);
            Invoke(actual, "FastReset", input, settings);
            Assert(Get<int>(actual, "foodSourceCount") == 0, "Incorrect projection coverage after reset.");
            cases++;
        }
        Console.WriteLine($"PASS: {cases} food-emission cases; 2D/3D, fixed/wrapped boundaries, independent field settings, shared sources, fixed edible quantities, depletion and reset.");
    }
}
