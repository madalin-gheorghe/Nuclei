using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Data;
using Grasshopper.Kernel.Parameters;
using Grasshopper.Kernel.Special;
using Grasshopper.Kernel.Types;
using Rhino.Geometry;
using Rhino.Runtime.InProcess;

namespace Nuclei.DefinitionValidationHost;

/// <summary>Creates a task-owned GH1 canvas using the exact staged experiment GHA.</summary>
internal static class SlimeAntFixtureStage
{
    static void SetOddSwapSettings(GH_Document doc)
    {
        if (Environment.GetEnvironmentVariable("NUCLEI_SA_ODD_SWAP") != "1") return;
        var field = doc.Objects.OfType<GH_Component>().Single(c => c.GetType().Name == "SlimeAntFieldReference");
        Guid sourceOutputId = field.Params.Input[0].Sources.Single().InstanceGuid;
        var setup = doc.Objects.OfType<GH_Component>().Single(c => c.GetType().Name == "SlimeAntSetup"
            && c.Params.Output[0].InstanceGuid == sourceOutputId);
        var settings = (Param_String)setup.Params.Input[2];
        settings.RemoveAllSources();
        settings.PersistentData.Clear();
        settings.PersistentData.Append(new GH_String("VoxelSettingsSlime 0 0 0.1 1"));
    }
    public static void Execute(HostOptions options, string isolatedProfile, RhinoCore core)
    {
        string root = Environment.GetEnvironmentVariable("NUCLEI_SA_FIXTURE_ROOT")
            ?? throw new InvalidOperationException("NUCLEI_SA_FIXTURE_ROOT is required.");
        Directory.CreateDirectory(root);
        GrasshopperStage.PreloadForValidator(options, isolatedProfile, core);
        Assembly library = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == Path.GetFileNameWithoutExtension(options.V4Gha));
        if (!Path.GetFullPath(library.Location).Equals(Path.GetFullPath(options.V4Gha), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Fixture host loaded the wrong Nuclei GHA.");
        if (Environment.GetCommandLineArgs().Contains("--slime-ants-run"))
        {
            RunFixture(root, options);
            return;
        }
        if (Environment.GetCommandLineArgs().Contains("--slime-ants-diagnostic"))
        {
            RunDiagnostic(root, options);
            return;
        }
        if (Environment.GetCommandLineArgs().Contains("--slime-ants-interactive-fixture"))
        {
            BuildInteractiveFixture(library, root, options);
            return;
        }
        if (Environment.GetCommandLineArgs().Contains("--slime-ants-interactive-run"))
        {
            RunInteractiveFixture(root, options);
            return;
        }
        if (Environment.GetCommandLineArgs().Contains("--slime-ants-output-inventory"))
        {
            if (File.Exists(Path.Combine(root, "Slime_to_Ants_Nuclei5.gh")) || File.Exists(Path.Combine(root, "canvas-n5.ghx"))) VerifyV5Canvas(root);
            else InspectSavedOutputs(root);
            return;
        }
        if (Environment.GetCommandLineArgs().Contains("--slime-ants-v5-migrate"))
        {
            MigrateBrainCanvas(root, library);
            return;
        }
        if (Environment.GetCommandLineArgs().Contains("--slime-ants-export-n5"))
        {
            ExportN5Canvas(root);
            return;
        }
        if (Environment.GetCommandLineArgs().Contains("--slime-ants-pickup"))
        {
            RunPickup(root, options);
            return;
        }
        if (Environment.GetCommandLineArgs().Contains("--slime-ants-capture"))
        {
            RunCapture(root, options);
            return;
        }

        GH_Component Make(string type, GH_Document document, float x, float y)
        {
            Console.WriteLine("Fixture creating " + type); Console.Out.Flush();
            var value = (GH_Component)Activator.CreateInstance(library.GetType("Nuclei4." + type, true)!)!;
            Console.WriteLine("Fixture constructed " + type); Console.Out.Flush();
            value.CreateAttributes();
            Console.WriteLine("Fixture attributes " + type + " id=" + value.InstanceGuid + " current=" + document.Objects.Count); Console.Out.Flush();
            value.Attributes.Pivot = new PointF(x, y);
            document.AddObject(value, false);
            Console.WriteLine("Fixture added " + type); Console.Out.Flush();
            return value;
        }
        void SetInt(GH_Component c, int index, int value)
        {
            var p = (Param_Integer)c.Params.Input[index];
            p.PersistentData.Clear();
            p.PersistentData.Append(new GH_Integer(value));
        }
        void SetNumber(GH_Component c, int index, double value)
        {
            var p = (Param_Number)c.Params.Input[index];
            p.PersistentData.Clear();
            p.PersistentData.Append(new GH_Number(value));
        }

        string fixture = Path.Combine(root, "Slime_to_Ants_MVP.gh");
        using (var doc = new GH_Document())
        {
            Console.WriteLine("Fixture document created"); Console.Out.Flush();
            doc.Enabled = false;
            var slimeVoxels = Make("VoxelConstructor", doc, 120, 180);
            var antVoxels = slimeVoxels;
            SetNumber(slimeVoxels, 0, 1);
            SetInt(slimeVoxels, 1, 23);
            SetInt(slimeVoxels, 2, 13);
            SetInt(slimeVoxels, 3, 1);

            var density = Make("Voxel_Values", doc, 390, 180);
            density.Params.Input[0].AddSource(slimeVoxels.Params.Output[0]);
            var densityType = new Param_Integer();
            densityType.CreateAttributes();
            densityType.Attributes.Pivot = new PointF(150, 100);
            densityType.PersistentData.Append(new GH_Integer(7));
            doc.AddObject(densityType, false);
            density.Params.Input[1].AddSource(densityType);
            var values = (Param_Number)density.Params.Input[2];
            for (int i = 0; i < 299; i++)
            {
                int x = i / 13, y = i % 13;
                bool patch = (x == 3 || x == 4) && (y == 8 || y == 9);
                values.PersistentData.Append(new GH_Number(patch ? 1 : 0), new GH_Path(0));
            }

            var slimeParticles = Make("ParticleGroup_Constructor_Slime", doc, 680, 130);
            slimeParticles.Params.Input[0].AddSource(density.Params.Output[0]);
            var slimePoints = (Param_Point)slimeParticles.Params.Input[1];
            foreach (var x in new[] { 3.5, 4.5 })
                foreach (var y in new[] { 8.5, 9.5 })
                    slimePoints.PersistentData.Append(new GH_Point(new Point3d(x, y, 0.5)));
            SetInt(slimeParticles, 2, 0);

            var antParticles = Make("ParticleGroup_Constructor_Ant", doc, 680, 470);
            antParticles.Params.Input[0].AddSource(antVoxels.Params.Output[0]);
            ((Param_Point)antParticles.Params.Input[1]).PersistentData.Append(
                new GH_Point(new Point3d(10.5, 8.5, 0.5)));

            var slimeSetup = Make("SlimeAntSetup", doc, 960, 150);
            var antSetup = Make("SlimeAntSetup", doc, 960, 470);
            slimeSetup.Params.Input[0].AddSource(density.Params.Output[0]);
            slimeSetup.Params.Input[1].AddSource(slimeParticles.Params.Output[0]);
            antSetup.Params.Input[0].AddSource(antVoxels.Params.Output[0]);
            antSetup.Params.Input[1].AddSource(antParticles.Params.Output[0]);

            var field = Make("SlimeAntFieldReference", doc, 1230, 100);
            field.Params.Input[0].AddSource(slimeSetup.Params.Output[0]);
            var formula = Make("SlimeAntGpuFormula", doc, 1480, 100);
            formula.Params.Input[0].AddSource(field.Params.Output[0]);
            var gain = new Param_Number();
            gain.CreateAttributes();
            gain.Attributes.Pivot = new PointF(1220, 270);
            gain.PersistentData.Append(new GH_Number(0.1));
            doc.AddObject(gain, false);
            formula.Params.Input[1].AddSource(gain);
            var apply = Make("SlimeAntApplyField", doc, 1730, 180);
            apply.Params.Input[0].AddSource(formula.Params.Output[0]);
            apply.Params.Input[1].AddSource(antSetup.Params.Output[0]);
            var brain = Make("SlimeAntBrainSolver", doc, 2020, 350);
            brain.Params.Input[0].AddSource(slimeSetup.Params.Output[0]);
            brain.Params.Input[0].AddSource(antSetup.Params.Output[0]);
            brain.Params.Input[1].AddSource(apply.Params.Output[0]);
            var step = new GH_BooleanToggle();
            step.CreateAttributes();
            step.Attributes.Pivot = new PointF(1720, 450);
            step.Value = false;
            doc.AddObject(step, false);
            brain.Params.Input[2].AddSource(step);
            var reset = new GH_BooleanToggle();
            reset.CreateAttributes();
            reset.Attributes.Pivot = new PointF(1720, 530);
            reset.Value = false;
            doc.AddObject(reset, false);
            brain.Params.Input[3].AddSource(reset);

            Console.WriteLine("Fixture saving"); Console.Out.Flush();
            if (!new GH_DocumentIO(doc).SaveQuiet(fixture))
                throw new InvalidOperationException("Could not save coupled GH1 fixture.");
        }

        var reopened = new GH_DocumentIO();
        Console.WriteLine("Fixture reopening"); Console.Out.Flush();
        if (!reopened.Open(fixture)) throw new InvalidOperationException("Could not reopen coupled GH1 fixture.");
        using (var doc = reopened.Document)
        {
            doc.Enabled = false;
            var setups = doc.Objects.OfType<GH_Component>()
                .Where(c => c.GetType().Name == "SlimeAntSetup").ToArray();
            var brain = doc.Objects.OfType<GH_Component>()
                .Single(c => c.GetType().Name == "SlimeAntBrainSolver");
            var field = doc.Objects.OfType<GH_Component>()
                .Single(c => c.GetType().Name == "SlimeAntFieldReference");
            var apply = doc.Objects.OfType<GH_Component>()
                .Single(c => c.GetType().Name == "SlimeAntApplyField");
            if (setups.Length != 2 || setups[0].InstanceGuid == setups[1].InstanceGuid
                || brain.Params.Input[0].SourceCount != 2
                || brain.Params.Input[1].SourceCount != 1
                || field.Params.Input[0].SourceCount != 1
                || apply.Params.Input[1].SourceCount != 1)
                throw new InvalidOperationException("Saved fixture lost setup identities or recipe bindings.");
            var report = new
            {
                success = true,
                fixture,
                fixtureSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(fixture))),
                gha = options.V4Gha,
                ghaSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(options.V4Gha))),
                rhinoVersion = Rhino.RhinoApp.Version.ToString(),
                setupIds = setups.Select(c => c.InstanceGuid).ToArray(),
                sourceSetupId = setups.Single(c => c.Params.Output[0].InstanceGuid == field.Params.Input[0].Sources.Single().InstanceGuid).InstanceGuid,
                targetSetupId = setups.Single(c => c.Params.Output[0].InstanceGuid == apply.Params.Input[1].Sources.Single().InstanceGuid).InstanceGuid,
                objectCount = doc.Objects.Count
            };
            File.WriteAllText(Path.Combine(root, "fixture-report.json"),
                JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine(JsonSerializer.Serialize(report));
        }
    }

    static void BuildInteractiveFixture(Assembly library, string root, HostOptions options)
    {
        string fixture = Path.Combine(root, "Slime_to_Ants_MVP.gh");
        using (var doc = new GH_Document())
        {
            doc.Enabled = false;
            GH_Component Make(string type, float x, float y)
            {
                var component = (GH_Component)Activator.CreateInstance(library.GetType("Nuclei4." + type, true)!)!;
                component.CreateAttributes();
                component.Attributes.Pivot = new PointF(x, y);
                doc.AddObject(component, false);
                return component;
            }
            var slimeParticles = Make("ParticleGroup_Constructor_Slime", 120, 180);
            slimeParticles.Params.Input[0].Optional = true;
            var slimePoints = (Param_Point)slimeParticles.Params.Input[1];
            int slimeCount = int.TryParse(Environment.GetEnvironmentVariable("NUCLEI_SA_SLIME_COUNT"), out int sc) ? sc : 1000;
            int antCount = int.TryParse(Environment.GetEnvironmentVariable("NUCLEI_SA_ANT_COUNT"), out int ac) ? ac : 500;
            if (slimeCount < 1 || antCount < 1 || slimeCount > 10000 || antCount > 10000)
                throw new InvalidOperationException("Interactive particle counts must be between 1 and 10000.");
            for (int i = 0; i < slimeCount; i++)
                slimePoints.PersistentData.Append(new GH_Point(new Point3d(3.5 + 2 * (i % 40), 8.5 + 2 * (i / 40), 0.5)));

            var antParticles = Make("ParticleGroup_Constructor_Ant", 120, 580);
            antParticles.Params.Input[0].Optional = true;
            var interactiveAntPoints = (Param_Point)antParticles.Params.Input[1];
            for (int i = 0; i < antCount; i++)
                interactiveAntPoints.PersistentData.Append(new GH_Point(new Point3d(30.5 + i % 25, 30.5 + i / 25, 0.5)));

            var slimeSetup = Make("SlimeAntSetup", 380, 210);
            var antSetup = Make("SlimeAntSetup", 380, 610);
            slimeSetup.Params.Input[1].AddSource(slimeParticles.Params.Output[0]);
            antSetup.Params.Input[1].AddSource(antParticles.Params.Output[0]);

            var field = Make("SlimeAntFieldReference", 640, 130);
            field.Params.Input[0].AddSource(slimeSetup.Params.Output[0]);
            var formula = Make("SlimeAntGpuFormula", 850, 130);
            formula.Params.Input[0].AddSource(field.Params.Output[0]);
            var gain = new Param_Number();
            gain.CreateAttributes();
            gain.Attributes.Pivot = new PointF(740, 320);
            gain.PersistentData.Append(new GH_Number(0.1));
            doc.AddObject(gain, false);
            formula.Params.Input[1].AddSource(gain);
            var apply = Make("SlimeAntApplyField", 1060, 250);
            apply.Params.Input[0].AddSource(formula.Params.Output[0]);
            apply.Params.Input[1].AddSource(antSetup.Params.Output[0]);
            var brain = Make("SlimeAntBrainSolver", 1300, 430);
            brain.Params.Input[0].AddSource(slimeSetup.Params.Output[0]);
            brain.Params.Input[0].AddSource(antSetup.Params.Output[0]);
            brain.Params.Input[1].AddSource(apply.Params.Output[0]);
            var step = new GH_BooleanToggle();
            step.CreateAttributes();
            step.Attributes.Pivot = new PointF(1060, 560);
            step.Value = false;
            doc.AddObject(step, false);
            brain.Params.Input[2].AddSource(step);
            ((Param_Boolean)brain.Params.Input[4]).PersistentData.Clear();
            ((Param_Boolean)brain.Params.Input[4]).SetPersistentData(new GH_Boolean(true));
            var trigger = new GH_Timer { Interval = 100, Locked = true };
            trigger.CreateAttributes();
            trigger.Attributes.Pivot = new PointF(1060, 730);
            doc.AddObject(trigger, false);
            trigger.AddTarget(brain.InstanceGuid);
            var reset = new GH_BooleanToggle();
            reset.CreateAttributes();
            reset.Attributes.Pivot = new PointF(1060, 640);
            reset.Value = false;
            doc.AddObject(reset, false);
            brain.Params.Input[3].AddSource(reset);

            var slimePreview = Make("Preview_Particle", 1530, 160);
            var antPreview = Make("Preview_Particle", 1530, 530);
            slimePreview.Params.Input[0].AddSource(brain.Params.Output[2]);
            antPreview.Params.Input[0].AddSource(brain.Params.Output[3]);
            var slimeMap = Make("SlimeAntMapPreview", 1740, 160);
            var antMap = Make("SlimeAntMapPreview", 1740, 530);
            slimeMap.Params.Input[0].AddSource(brain.Params.Output[4]);
            antMap.Params.Input[0].AddSource(brain.Params.Output[5]);
            ((Param_Integer)slimeMap.Params.Input[1]).PersistentData.Clear();
            ((Param_Integer)slimeMap.Params.Input[1]).SetPersistentData(new GH_Integer(7));
            ((Param_Integer)antMap.Params.Input[1]).PersistentData.Clear();
            ((Param_Integer)antMap.Params.Input[1]).SetPersistentData(new GH_Integer(13));
            ((Param_Point)antMap.Params.Input[2]).PersistentData.Clear();
            ((Param_Point)antMap.Params.Input[2]).SetPersistentData(new GH_Point(new Point3d(110, 0, 0)));
            ((Param_Colour)slimeMap.Params.Input[3]).SetPersistentData(new GH_Colour(Color.Gold));
            ((Param_Colour)antMap.Params.Input[3]).SetPersistentData(new GH_Colour(Color.DeepSkyBlue));

            foreach (var component in doc.Objects.OfType<GH_Component>())
                component.Hidden = component != slimePreview && component != antPreview
                    && component != slimeMap && component != antMap;

            if (!new GH_DocumentIO(doc).SaveQuiet(fixture))
                throw new InvalidOperationException("Could not save particle-only interactive fixture.");
        }
        var reopened = new GH_DocumentIO();
        if (!reopened.Open(fixture)) throw new InvalidOperationException("Could not reopen interactive fixture.");
        using (var doc = reopened.Document)
        {
            var setups = doc.Objects.OfType<GH_Component>().Where(c => c.GetType().Name == "SlimeAntSetup").ToArray();
            var brain = doc.Objects.OfType<GH_Component>().Single(c => c.GetType().Name == "SlimeAntBrainSolver");
            int voxelConstructors = doc.Objects.OfType<GH_Component>().Count(c => c.GetType().Name == "VoxelConstructor");
            if (setups.Length != 2 || voxelConstructors != 0 || brain.Params.Output.Count != 6
                || setups.Any(c => c.Params.Input[0].SourceCount != 0))
                throw new InvalidOperationException("Interactive fixture lost particle-only structure or preview outputs.");
            File.WriteAllText(Path.Combine(root, "interactive-fixture-report.json"),
                JsonSerializer.Serialize(new { fixture, sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(fixture))),
                    objectCount = doc.Objects.Count, voxelConstructors, previewOutputs = 4,
                    gha = options.V4Gha }, new JsonSerializerOptions { WriteIndented = true }));
        }
    }

    static void RunInteractiveFixture(string root, HostOptions options)
    {
        string fixture = Path.Combine(root, "Slime_to_Ants_MVP.gh");
        var io = new GH_DocumentIO();
        if (!io.Open(fixture)) throw new InvalidOperationException("Cannot open interactive fixture.");
        using var doc = io.Document;
        GH_Document.EnableSolutions = true;
        doc.Enabled = true;
        var brain = doc.Objects.OfType<GH_Component>().Single(c => c.GetType().Name == "SlimeAntBrainSolver");
        var voxelPreviews = doc.Objects.OfType<GH_Component>().Where(c => c.GetType().Name == "SlimeAntMapPreview").OrderBy(c => c.Attributes.Pivot.Y).ToArray();
        var particlePreviews = doc.Objects.OfType<GH_Component>().Where(c => c.GetType().Name == "Preview_Particle").OrderBy(c => c.Attributes.Pivot.Y).ToArray();
        var step = (GH_BooleanToggle)brain.Params.Input[2].Sources.Single();
        var reset = (GH_BooleanToggle)brain.Params.Input[3].Sources.Single();
        var trigger = doc.Objects.OfType<GH_Timer>().Single();
        if (!trigger.Targets.Contains(brain.InstanceGuid) || !trigger.Locked)
            throw new InvalidOperationException("Auto trigger is not saved paused and targeting Brain.");
        var auto = (Param_Boolean)brain.Params.Input[4];
        auto.PersistentData.Clear();
        auto.SetPersistentData(new GH_Boolean(false));
        var observations = new List<object>();
        void Observe(string label)
        {
            step.ExpireSolution(false);
            doc.NewSolution(true);
            int? count = brain.Params.Output[1].VolatileData.AllData(true).OfType<GH_Integer>().FirstOrDefault()?.Value;
            int[] outputItemCounts = Enumerable.Range(0, brain.Params.Output.Count)
                .Select(i => brain.Params.Output[i].VolatileData.AllData(true).Count()).ToArray();
            int[] outputBranchCounts = Enumerable.Range(0, brain.Params.Output.Count)
                .Select(i => brain.Params.Output[i].VolatileData.PathCount).ToArray();
            string? status = brain.Params.Output[0].VolatileData.AllData(true).OfType<GH_String>().FirstOrDefault()?.Value;
            string[] errors = doc.Objects.OfType<GH_Component>().SelectMany(c => c.RuntimeMessages(GH_RuntimeMessageLevel.Error)).ToArray();
            object? Output(int index)
            {
                IGH_Goo? goo = brain.Params.Output[index].VolatileData.AllData(true).FirstOrDefault();
                return goo is GH_ObjectWrapper wrapper ? wrapper.Value : goo?.ScriptVariable();
            }
            Point3d? FirstParticle(int index)
            {
                object? value = Output(index);
                if (value is not System.Collections.IList list || list.Count == 0) return null;
                object? particle = list[0];
                object? plane = particle?.GetType().GetField("pPlane")?.GetValue(particle);
                return plane is Plane p ? p.Origin : null;
            }
            Point3d[] ParticlePoints(int index)
            {
                if (Output(index) is not System.Collections.IList list) return Array.Empty<Point3d>();
                return list.Cast<object>().Select(p => p.GetType().GetField("pPlane")?.GetValue(p))
                    .OfType<Plane>().Select(p => p.Origin).ToArray();
            }
            double MaxField(int index, int fieldIndex)
            {
                object? value = Output(index);
                if (value == null) return 0;
                var method = value.GetType().GetMethod("GetScalarValue", BindingFlags.Instance | BindingFlags.NonPublic);
                int cells = (int)(value.GetType().GetProperty("Count")?.GetValue(value) ?? 0);
                double maximum = 0;
                for (int i = 0; i < cells; i++)
                    maximum = Math.Max(maximum, (double)(method?.Invoke(value, new object[] { fieldIndex, i }) ?? 0.0));
                return maximum;
            }
            var slimePoint = FirstParticle(2);
            var slimePositions = ParticlePoints(2);
            var antPoint = FirstParticle(3);
            var antPositions = ParticlePoints(3);
            int slimeParticles = (Output(2) as System.Collections.IList)?.Count ?? -1;
            int antParticles = (Output(3) as System.Collections.IList)?.Count ?? -1;
            object? sourceEngine = brain.GetType().GetField("sourceEngine", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(brain);
            object? sourceSink = brain.GetType().GetField("sourceOutputSink", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(brain);
            int engineParticles = (int)(sourceEngine?.GetType().GetField("particleCount", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(sourceEngine) ?? -1);
            bool engineDensity = (bool)(sourceEngine?.GetType().GetField("processDensity", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(sourceEngine) ?? false);
            object? positionReadback = sourceEngine?.GetType().GetField("particlePositionReadback", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(sourceEngine);
            string readbackFirst = positionReadback is float[] positions && positions.Length >= 3
                ? positions[0] + "," + positions[1] + "," + positions[2] : positionReadback?.GetType().FullName ?? "null";
            object? sinkParticles = sourceSink?.GetType().GetProperty("CurrentParticles", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(sourceSink);
            object? sinkField = sourceSink?.GetType().GetProperty("CurrentVoxelField", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(sourceSink);
            string outputType = Output(2)?.GetType().FullName ?? "null";
            string sinkType = sinkParticles?.GetType().FullName ?? "null";
            Point3d? sinkPoint = null;
            if (sinkParticles is System.Collections.IList sinkList && sinkList.Count > 0)
            {
                object? plane = sinkList[0]?.GetType().GetField("pPlane")?.GetValue(sinkList[0]);
                if (plane is Plane p) sinkPoint = p.Origin;
            }
            double slimeDensity = MaxField(4, 7);
            double antFood = MaxField(5, 13);
            double antMap7 = MaxField(5, 7);
            object? PreviewField(GH_Component c, string name) => c.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(c);
            var antPreviewInput = Output(5);
            var slimePreviewInput = Output(4);
            int antPreviewParticles = (PreviewField(particlePreviews[1], "particles") as System.Collections.IList)?.Count ?? -1;
            bool slimeMapTexture = PreviewField(voxelPreviews[0], "texture") != null;
            bool antMapTexture = PreviewField(voxelPreviews[1], "texture") != null;
            bool slimeMapSourceCorrect = voxelPreviews[0].Params.Input[0].Sources.SingleOrDefault()?.InstanceGuid == brain.Params.Output[4].InstanceGuid;
            bool antMapSourceCorrect = voxelPreviews[1].Params.Input[0].Sources.SingleOrDefault()?.InstanceGuid == brain.Params.Output[5].InstanceGuid;
            int? slimeMapIndex = voxelPreviews[0].Params.Input[1].VolatileData.AllData(true).OfType<GH_Integer>().FirstOrDefault()?.Value;
            int? antMapIndex = voxelPreviews[1].Params.Input[1].VolatileData.AllData(true).OfType<GH_Integer>().FirstOrDefault()?.Value;
            Point3d? slimeMapOrigin = voxelPreviews[0].Params.Input[2].VolatileData.AllData(true).OfType<GH_Point>().FirstOrDefault()?.Value;
            Point3d? antMapOrigin = voxelPreviews[1].Params.Input[2].VolatileData.AllData(true).OfType<GH_Point>().FirstOrDefault()?.Value;
            var slimeMapClip = voxelPreviews[0].ClippingBox;
            var antMapClip = voxelPreviews[1].ClippingBox;
            int visiblePreviewCount = doc.Objects.OfType<GH_Component>().Count(c => !c.Hidden);
            bool slimeParticleSourceCorrect = particlePreviews[0].Params.Input[0].Sources.SingleOrDefault()?.InstanceGuid == brain.Params.Output[2].InstanceGuid;
            bool antParticleSourceCorrect = particlePreviews[1].Params.Input[0].Sources.SingleOrDefault()?.InstanceGuid == brain.Params.Output[3].InstanceGuid;
            observations.Add(new { label, step = step.Value, count, outputItemCounts, outputBranchCounts, status, errors, slimePoint, slimePositions, antPoint, antPositions, slimeParticles, antParticles, antPreviewParticles,
                slimePreviewBound = slimePreviewInput != null, antPreviewBound = antPreviewInput != null, slimeMapTexture, antMapTexture,
                slimeMapSourceCorrect, antMapSourceCorrect, slimeMapIndex, antMapIndex, slimeMapOrigin, antMapOrigin,
                slimeMapClip, antMapClip, visiblePreviewCount, slimeParticleSourceCorrect, antParticleSourceCorrect,
                slimeMapMessage = voxelPreviews[0].Message, antMapMessage = voxelPreviews[1].Message,
                antPreviewFood = antPreviewInput?.GetType().GetMethod("GetScalarValue", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(antPreviewInput, new object[] { 13, 0 }),
                engineParticles, engineDensity, slimeDensity, antFood, antMap7, outputType, sinkType, sinkPoint });
            Console.WriteLine("Interactive " + label + " step=" + step.Value + " count=" + count + " slime=" + slimePoint + "/" + slimeParticles + " ant=" + antPoint + "/" + antParticles + " sink=" + sinkPoint + " readback=" + readbackFirst + " types=" + outputType + "/" + sinkType + " engine=" + engineParticles + "/" + engineDensity + " density=" + slimeDensity + " food=" + antFood + " errors=" + string.Join(" | ", errors));
        }
        Observe("initial-full-solve");
        step.Value = true; Observe("first-trigger-full-solve");
        step.Value = false; Observe("release-full-solve");
        step.Value = true; Observe("second-trigger-full-solve");
        step.Value = false; Observe("second-release-full-solve");
        step.Value = true; Observe("third-trigger-full-solve");
        step.Value = false; Observe("third-release-full-solve");
        step.Value = true; Observe("fourth-trigger-full-solve");
        step.Value = false;
        auto.PersistentData.Clear();
        auto.SetPersistentData(new GH_Boolean(true));
        Observe("auto-trigger-pulse-1");
        Observe("auto-trigger-pulse-2");
        reset.Value = true; Observe("auto-reset-held");
        reset.Value = false; Observe("auto-after-reset");
        int Count() => brain.Params.Output[1].VolatileData.AllData(true).OfType<GH_Integer>().First().Value;
        var callbackMethod = typeof(GH_Timer).GetMethod("ScheduleCallBack", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("GH timer callback unavailable.");
        var callback = (Action<GH_Document>)callbackMethod.CreateDelegate(typeof(Action<GH_Document>), trigger);
        var schedule = typeof(GH_Timer).GetField("m_schedule", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("GH timer schedule unavailable.");
        trigger.Locked = false;
        schedule.SetValue(trigger, DateTime.UtcNow.AddMinutes(-1));
        callback(doc);
        doc.NewSolution(false);
        if (Count() != 2) throw new InvalidOperationException("Unlocked timer did not advance Brain exactly once.");
        trigger.Locked = true;
        schedule.SetValue(trigger, DateTime.UtcNow.AddMinutes(-1));
        callback(doc);
        doc.NewSolution(false);
        if (Count() != 2) throw new InvalidOperationException("Paused timer advanced Brain.");
        File.WriteAllText(Path.Combine(root, "interactive-run-report.json"),
            JsonSerializer.Serialize(new { fixture, observations }, new JsonSerializerOptions { WriteIndented = true }));
    }

    static void ExportN5Canvas(string root)
    {
        var io = new GH_DocumentIO();
        if (!io.Open(Path.Combine(root, "Slime_to_Ants_Nuclei5.gh")))
            throw new InvalidOperationException("Cannot open the intermediate canvas.");
        using var doc = io.Document;
        if (Environment.GetEnvironmentVariable("NUCLEI_SA_COMPACT_PREVIEWS") == "1")
        {
            var previews = doc.Objects.OfType<GH_Component>().Where(c => c.GetType().Name == "Preview_Voxel").ToArray();
            var foodPreview = previews.Single(c => c.Params.Input[2].Sources.Any(s => s is Param_Number && s.NickName == "Food min"));
            var antItem = foodPreview.Params.Input[0].Sources.Single().Attributes.GetTopLevel.DocObject as GH_Component;
            var slimeItem = doc.Objects.OfType<GH_Component>().Single(c => c != antItem && c.GetType().Name.StartsWith("Component_ListItem"));
            void Place(IGH_DocumentObject o, float x, float y)
            {
                var attr = o.Attributes;
                attr.PerformLayout();
                var bounds = attr.Bounds;
                var pivot = attr.Pivot;
                attr.Pivot = new PointF(pivot.X + x - bounds.X, pivot.Y + y - bounds.Y);
                attr.ExpireLayout();
                attr.PerformLayout();
            }
            Place(slimeItem, 2510, 615);
            Place(antItem!, 2510, 985);
            Place(slimeItem.Params.Input[1].Sources.Single(), 2310, 665);
            Place(antItem!.Params.Input[1].Sources.Single(), 2310, 1035);
            Place(foodPreview, 3050, 1430);
            Place(foodPreview.Params.Input[1].Sources.Single(), 2770, 1430);
            Place(foodPreview.Params.Input[2].Sources.Single(), 2770, 1680);
            Place(foodPreview.Params.Input[3].Sources.Single(), 2770, 1720);
        }
        if (File.Exists(Path.Combine(root, "organized-source.gh")))
        {
            doc.PreviewBoundary = null;
            doc.PreviewMode = GH_PreviewMode.Shaded;
            doc.PreviewFilter = (GH_PreviewFilter)0;
            var brain = doc.Objects.OfType<GH_Component>().Single(c => c.GetType().Name == "SlimeAntBrainSolver");
            var reset = (GH_BooleanToggle)brain.Params.Input[0].Sources.Single();
            reset.NickName = "Reset";
            var looseToggles = doc.Objects.OfType<GH_BooleanToggle>().Where(t => t != reset && t.Recipients.Count == 0).ToArray();
            if (looseToggles.Length == 1) doc.RemoveObject(looseToggles[0], false);
            foreach (var obj in doc.Objects)
            {
                if (obj is not IGH_PreviewObject preview) continue;
                string kind = obj.GetType().Name;
                var comp = obj as GH_Component;
                preview.Hidden = !(kind == "Preview_Particle" || (kind == "Preview_Voxel" &&
                    comp!.Params.Input[2].Sources.Any(s => s.NickName == "Food min")));
            }
            foreach (var obj in doc.Objects) obj.Attributes.PerformLayout();
            foreach (var control in doc.Objects.OfType<IGH_Param>().Where(p => p.Recipients.Count == 1 &&
                (p is GH_NumberSlider || p is GH_BooleanToggle || p is Param_Number || p is Param_Integer)))
            {
                var attr = control.Attributes;
                var pivot = attr.Pivot;
                float delta = control.Recipients[0].Attributes.InputGrip.Y - attr.OutputGrip.Y;
                if (Math.Abs(delta) > 160) continue;
                attr.Pivot = new PointF(pivot.X, pivot.Y + delta);
                attr.ExpireLayout();
                attr.PerformLayout();
                var clearance = attr.Bounds;
                clearance.Inflate(0, 8);
                if (doc.Objects.Any(o => !ReferenceEquals(o, control) && clearance.IntersectsWith(o.Attributes.Bounds)))
                {
                    attr.Pivot = pivot;
                    attr.ExpireLayout();
                    attr.PerformLayout();
                }
            }
        }
        var archive = new GH_DocumentIO(doc);
        if (!archive.SaveQuiet(Path.Combine(root, "canvas-source.ghx")))
            throw new InvalidOperationException("Cannot export GHX for component identity migration.");
        var objects = doc.Objects.Select(o => new
        {
            id = o.InstanceGuid,
            kind = o.GetType().Name,
            o.Name,
            o.NickName,
            bounds = o.Attributes.Bounds,
            pivot = o.Attributes.Pivot,
            inputs = (o is GH_Component c ? c.Params.Input.AsEnumerable() : o is IGH_Param p ? new[] { p } : Array.Empty<IGH_Param>())
                .Select(p => new { p.Name, sources = p.Sources.Select(s => s.Attributes.GetTopLevel.DocObject.InstanceGuid).ToArray() }).ToArray()
        });
        File.WriteAllText(Path.Combine(root, "canvas-layout-inventory.json"),
            JsonSerializer.Serialize(objects, new JsonSerializerOptions { WriteIndented = true }));
    }

    static void MigrateBrainCanvas(string root, Assembly legacyLibrary)
    {
        var io = new GH_DocumentIO();
        if (!io.Open(Path.Combine(root, "Slime_to_Ants_MVP.gh")))
            throw new InvalidOperationException("Cannot open the V4 canvas for migration.");
        using var doc = io.Document;
        var brain = doc.Objects.OfType<GH_Component>().Single(c => c.GetType().Name == "SlimeAntBrainSolver");
        var oldInputs = brain.Params.Input.ToArray();
        var oldOutputs = brain.Params.Output.ToArray();
        if (oldInputs.Length != 5 || oldOutputs.Length != 6)
            throw new InvalidOperationException("Unexpected prototype Brain ports.");

        foreach (var preview in doc.Objects.OfType<GH_Component>().Where(c => c.GetType().Name == "SlimeAntMapPreview").ToArray())
            doc.RemoveObject(preview, false);

        var fieldRecipients = oldOutputs.Skip(4).Select(p => p.Recipients.ToArray()).ToArray();
        foreach (var p in oldInputs) brain.Params.UnregisterInputParameter(p, false);
        foreach (var p in oldOutputs) brain.Params.UnregisterOutputParameter(p, false);
        foreach (int i in new[] { 3, 0, 1 }) brain.Params.RegisterInputParam(oldInputs[i]);
        foreach (int i in new[] { 0, 2, 3 }) brain.Params.RegisterOutputParam(oldOutputs[i]);
        var fields = new Param_GenericObject { Name = "Fields", NickName = "fields", Access = GH_ParamAccess.list };
        brain.Params.RegisterOutputParam(fields);
        brain.Params.OnParametersChanged();

        var listItem = Grasshopper.Instances.ComponentServer.ObjectProxies.First(p => p.Desc.Name == "List Item" && p.Desc.Category == "Sets");
        for (int i = 0; i < 2; i++)
        {
            var branch = (GH_Component)Grasshopper.Instances.ComponentServer.EmitObject(listItem.Guid);
            branch.CreateAttributes();
            branch.Attributes.Pivot = new PointF(brain.Attributes.Pivot.X + 255, brain.Attributes.Pivot.Y + i * 120 + 100);
            doc.AddObject(branch, false);
            branch.Params.Input[0].AddSource(fields);
            var path = new Param_Integer { NickName = i == 0 ? "Slime field index" : "Ant field index" };
            path.CreateAttributes();
            path.Attributes.Pivot = new PointF(branch.Attributes.Pivot.X - 100, branch.Attributes.Pivot.Y + 40);
            path.PersistentData.Append(new GH_Integer(i));
            doc.AddObject(path, false);
            branch.Params.Input[1].AddSource(path);
            foreach (var recipient in fieldRecipients[i])
            {
                recipient.RemoveSource(oldOutputs[i + 4]);
                recipient.AddSource(branch.Params.Output[0]);
            }
            if (i != 1) continue;
            var preview = (GH_Component)Activator.CreateInstance(legacyLibrary.GetType("Nuclei4.Preview_Voxel", true)!)!;
            preview.CreateAttributes();
            preview.Attributes.Pivot = new PointF(branch.Attributes.Pivot.X + 220, branch.Attributes.Pivot.Y);
            doc.AddObject(preview, false);
            preview.Params.Input[0].AddSource(branch.Params.Output[0]);
            ((Param_Integer)preview.Params.Input[1]).PersistentData.Clear();
            ((Param_Integer)preview.Params.Input[1]).PersistentData.Append(new GH_Integer(6));
            for (int j = 2; j <= 3; j++)
            {
                var limit = new Param_Number { NickName = j == 2 ? "Food min" : "Food max" };
                limit.CreateAttributes();
                limit.Attributes.Pivot = new PointF(preview.Attributes.Pivot.X - 95, preview.Attributes.Pivot.Y + j * 30);
                limit.PersistentData.Append(new GH_Number(j - 2));
                doc.AddObject(limit, false);
                preview.Params.Input[j].AddSource(limit);
            }
        }
        if (!new GH_DocumentIO(doc).SaveQuiet(Path.Combine(root, "Slime_to_Ants_Nuclei5.gh")))
            throw new InvalidOperationException("Cannot save migrated canvas.");
    }

    static void VerifyV5Canvas(string root)
    {
        var io = new GH_DocumentIO();
        string remapped = Path.Combine(root, "canvas-n5.ghx");
        if (!io.Open(File.Exists(remapped) ? remapped : Path.Combine(root, "Slime_to_Ants_Nuclei5.gh")))
            throw new InvalidOperationException("Cannot reopen Nuclei 5 canvas.");
        using var doc = io.Document;
        if (File.Exists(remapped) && !new GH_DocumentIO(doc).SaveQuiet(Path.Combine(root, "Slime_to_Ants_Nuclei5.gh")))
            throw new InvalidOperationException("Cannot save the migrated Nuclei 5 canvas.");
        GH_Document.EnableSolutions = true;
        doc.Enabled = true;
        var brain = doc.Objects.OfType<GH_Component>().Single(c => c.GetType().Name == "SlimeAntBrainSolver");
        var preview = doc.Objects.OfType<GH_Component>().Last(c => c.GetType().Name == "Preview_Voxel");
        if (brain.Params.Input[0].Name != "Reset" || brain.Params.Input.Count != 3 || brain.Params.Output.Count != 4
            || doc.Objects.Any(o => o.GetType().Name.Contains("Unknown") || o.GetType().Name == "SlimeAntMapPreview")
            || !doc.Objects.OfType<GH_Timer>().Any(t => t.Targets.Contains(brain.InstanceGuid)))
            throw new InvalidOperationException("Unexpected migrated Brain, Trigger, or canvas objects.");
        var statuses = new List<string>();
        var formula = doc.Objects.OfType<GH_Component>().Single(c => c.GetType().Name == "SlimeAntGpuFormula");
        formula.Params.Input[1].RemoveAllSources();
        var gain = (Param_Number)formula.Params.Input[1];
        gain.PersistentData.Clear();
        gain.PersistentData.Append(new GH_Number(0.0005));
        var reset = (GH_BooleanToggle)brain.Params.Input[0].Sources.Single();
        for (int i = 0; i <= 40; i++)
        {
            reset.Value = i == 0;
            reset.ExpireSolution(false);
            doc.NewSolution(false);
            var status = brain.Params.Output[0].VolatileData.AllData(true).SingleOrDefault()?.ToString();
            if (status != "Completed paired steps: " + i) throw new InvalidOperationException("Unexpected Brain status: " + status);
            statuses.Add(status);
        }
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        Type type = preview.GetType();
        object field = type.GetField("voxel", flags)?.GetValue(preview) ?? throw new InvalidOperationException("Food preview has no field.");
        var fields = brain.Params.Output[3].VolatileData.AllData(true).Cast<GH_ObjectWrapper>().ToArray();
        if (fields.Length != 2 || !ReferenceEquals(field, fields[1].Value))
            throw new InvalidOperationException("Food preview did not receive the Ant Field branch.");
        var domain = (Interval)type.GetField("currentPreviewDomain", flags)!.GetValue(preview)!;
        if (domain.T0 != 0 || domain.T1 != 1 || (int)type.GetField("valueIndex", flags)!.GetValue(preview)! != 6
            || type.GetField("foodPreview", flags)!.GetValue(preview) != null
            || type.GetField("planarPreviewTexture", flags)!.GetValue(preview) == null)
            throw new InvalidOperationException($"Food grayscale preview state is invalid. Range {domain}, message {preview.Message}.");
        var read = field.GetType().GetMethod("GetScalarValue", flags)!;
        var color = type.GetMethod("retrieveVoxelColor", flags)!;
        int count = (int)field.GetType().GetProperty("Count")!.GetValue(field)!;
        var shades = new SortedDictionary<int, double>();
        for (int i = 0; i < count; i++)
        {
            double value = Convert.ToDouble(read.Invoke(field, new object[] { 6, i }));
            var pixel = (Color)color.Invoke(preview, new object[] { value })!;
            if (pixel.R != pixel.G || pixel.R != pixel.B) throw new InvalidOperationException("Food sample was not grayscale.");
            shades.TryAdd(pixel.R, value);
        }
        File.WriteAllText(Path.Combine(root, "food-grayscale.json"), JsonSerializer.Serialize(new { statuses, shades }));
        if (!shades.ContainsKey(0) || shades.Keys.Count(level => level > 0 && level < 255) < 2)
            throw new InvalidOperationException("Canvas did not produce multiple fractional Food grays: " + string.Join(", ", shades.Keys));
    }

    static void InspectSavedOutputs(string root)
    {
        string fixture = Path.Combine(root, "Slime_to_Ants_MVP.gh");
        var io = new GH_DocumentIO();
        if (!io.Open(fixture)) throw new InvalidOperationException("Cannot open saved Grasshopper canvas.");
        using var doc = io.Document;
        GH_Document.EnableSolutions = true;
        doc.Enabled = true;
        doc.NewSolution(true);
        var brains = doc.Objects.OfType<GH_Component>().Where(c => c.GetType().Name == "SlimeAntBrainSolver").ToArray();
        var result = new
        {
            fixture,
            sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(fixture))),
            objectCount = doc.Objects.Count,
            brainCount = brains.Length,
            brains = brains.Select(brain => new
            {
                brain.InstanceGuid,
                inputs = brain.Params.Input.Select(p => new { p.Name,
                    itemCount = p.VolatileData.AllData(true).Count(), branchCount = p.VolatileData.PathCount,
                    paths = p.VolatileData.Paths.Select(path => path.ToString()).ToArray(),
                    sources = p.Sources.Select(s => new { s.Name, s.InstanceGuid }).ToArray() }).ToArray(),
                outputs = brain.Params.Output.Select(p => new
                {
                    p.Name,
                    itemCount = p.VolatileData.AllData(true).Count(),
                    branchCount = p.VolatileData.PathCount,
                    items = p.VolatileData.AllData(true).Select(g => g?.ToString()).Take(8).ToArray(),
                    recipients = p.Recipients.Select(r => new { r.Name, r.InstanceGuid }).ToArray()
                }).ToArray(),
                errors = brain.RuntimeMessages(GH_RuntimeMessageLevel.Error).ToArray()
            }).ToArray()
        };
        File.WriteAllText(Path.Combine(root, "saved-output-inventory.json"),
            JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
    }

    static void RunFixture(string root, HostOptions options)
    {
        string fixture = Path.Combine(root, "Slime_to_Ants_MVP.gh");
        Console.WriteLine("Legacy fixture opening: " + fixture); Console.Out.Flush();
        var io = new GH_DocumentIO();
        if (!io.Open(fixture)) throw new InvalidOperationException("Cannot open coupled fixture.");
        Console.WriteLine("Legacy fixture opened."); Console.Out.Flush();
        using var doc = io.Document;
        var brain = doc.Objects.OfType<GH_Component>().Single(c => c.GetType().Name == "SlimeAntBrainSolver");
        var step = (GH_BooleanToggle)brain.Params.Input[2].Sources.Single();
        var reset = (GH_BooleanToggle)brain.Params.Input[3].Sources.Single();
        var events = new List<object>();
        Console.WriteLine("Legacy Brain auto input: " + string.Join(",", ((Param_Boolean)brain.Params.Input[4]).PersistentData.AllData(true).Select(x => x.ToString())));
        Console.Out.Flush();
        GH_Document.EnableSolutions = true;
        doc.Enabled = true;
        void Observe(string label)
        {
            step.ExpireSolution(false);
            reset.ExpireSolution(false);
            doc.NewSolution(false);
            var countGoo = brain.Params.Output[1].VolatileData.AllData(true).OfType<GH_Integer>().FirstOrDefault();
            var statusGoo = brain.Params.Output[0].VolatileData.AllData(true).OfType<GH_String>().FirstOrDefault();
            string[] errors = doc.Objects.OfType<GH_Component>()
                .SelectMany(c => c.RuntimeMessages(GH_RuntimeMessageLevel.Error).Select(m => c.Name + ": " + m))
                .ToArray();
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            object? targetEngine = brain.GetType().GetField("targetEngine", all)?.GetValue(brain);
            object? sourceEngine = brain.GetType().GetField("sourceEngine", all)?.GetValue(brain);
            string? targetMapHash = targetEngine == null ? null : Convert.ToHexString(SHA256.HashData(
                System.Runtime.InteropServices.MemoryMarshal.AsBytes(((int[])targetEngine.GetType()
                    .GetMethod("ReadBackValidationDeposits", all)!.Invoke(targetEngine, null)!).AsSpan()).ToArray()));
            events.Add(new { label, step = step.Value, reset = reset.Value, count = countGoo?.Value,
                status = statusGoo?.Value, errors, sourceEnginePresent = sourceEngine != null,
                targetEnginePresent = targetEngine != null,
                sourceSteps = brain.GetType().GetField("sourceSteps", all)?.GetValue(brain),
                targetSteps = brain.GetType().GetField("targetSteps", all)?.GetValue(brain), targetMapHash });
            Console.WriteLine("Fixture run " + label + ": count=" + countGoo?.Value + " status=" + statusGoo?.Value
                + " errors=" + string.Join(" | ", errors));
            Console.Out.Flush();
        }
        Observe("initial");
        step.Value = true; Observe("step-1");
        Observe("held-high-1");
        Observe("held-high-2");
        step.Value = false; Observe("release");
        var formula = doc.Objects.OfType<GH_Component>().Single(c => c.GetType().Name == "SlimeAntGpuFormula");
        var gain = (Param_Number)formula.Params.Input[1].Sources.Single();
        gain.PersistentData.Clear(); gain.PersistentData.Append(new GH_Number(0.2));
        gain.ExpireSolution(false); Observe("gain-edit-redraw");
        step.Value = true; Observe("step-2");
        const BindingFlags teardownBinding = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        object? oldDevice = brain.GetType().GetField("sharedDevice", teardownBinding)?.GetValue(brain);
        object? oldContext = brain.GetType().GetField("sharedContext", teardownBinding)?.GetValue(brain);
        object? oldSource = brain.GetType().GetField("sourceEngine", teardownBinding)?.GetValue(brain);
        object? oldTarget = brain.GetType().GetField("targetEngine", teardownBinding)?.GetValue(brain);
        gain.PersistentData.Clear(); gain.PersistentData.Append(new GH_Number(0.1)); gain.ExpireSolution(false);
        reset.Value = true; Observe("reset-high");
        object? newDevice = brain.GetType().GetField("sharedDevice", teardownBinding)?.GetValue(brain);
        object? newContext = brain.GetType().GetField("sharedContext", teardownBinding)?.GetValue(brain);
        object? Disposed(object? value) => value?.GetType().GetProperty("IsDisposed", teardownBinding)?.GetValue(value);
        var teardown = new { oldSourceDisposed = Disposed(oldSource), oldTargetDisposed = Disposed(oldTarget),
            oldDeviceDisposed = Disposed(oldDevice), oldContextDisposed = Disposed(oldContext),
            oldNewDeviceDistinct = !ReferenceEquals(oldDevice, newDevice),
            oldNewContextDistinct = !ReferenceEquals(oldContext, newContext) };
        reset.Value = false; step.Value = false; Observe("replay-release");
        step.Value = true; Observe("replay-step-1");
        step.Value = false; Observe("replay-release-2");
        gain.PersistentData.Clear(); gain.PersistentData.Append(new GH_Number(0.2)); gain.ExpireSolution(false);
        step.Value = true; Observe("replay-step-2");
        step.Value = false; Observe("pre-invalid-release");
        var targetSetupSource = brain.Params.Input[0].Sources.Single(source =>
            source.InstanceGuid == doc.Objects.OfType<GH_Component>()
                .Single(c => c.GetType().Name == "SlimeAntApplyField")
                .Params.Input[1].Sources.Single().InstanceGuid);
        brain.Params.Input[0].RemoveSource(targetSetupSource);
        Observe("invalid-missing-target");
        brain.Params.Input[0].AddSource(targetSetupSource);
        Observe("restored-target");
        var sourceSetupSource = brain.Params.Input[0].Sources.Single(source => source.InstanceGuid != targetSetupSource.InstanceGuid);
        brain.Params.Input[0].RemoveSource(sourceSetupSource);
        brain.Params.Input[0].RemoveSource(targetSetupSource);
        brain.Params.Input[0].AddSource(targetSetupSource);
        brain.Params.Input[0].AddSource(sourceSetupSource);
        Observe("reversed-setup-wires");
        gain.PersistentData.Clear(); gain.PersistentData.Append(new GH_Number(0.1)); gain.ExpireSolution(false);
        reset.Value = true; step.Value = true; Observe("reverse-reset-high");
        reset.Value = false; step.Value = false; Observe("reverse-release");
        step.Value = true; Observe("reverse-step-1");
        step.Value = false; Observe("pre-first-invalid-release");
        reset.Value = true; Observe("pre-first-invalid-reset");
        reset.Value = false; Observe("pre-first-invalid-reset-release");
        brain.Params.Input[0].RemoveSource(targetSetupSource);
        step.Value = true; Observe("invalid-before-first-step");
        brain.Params.Input[0].AddSource(targetSetupSource);
        step.Value = false; Observe("restore-before-first-step-release");
        step.Value = true; Observe("valid-after-rejection");
        step.Value = false; reset.Value = true; Observe("mismatch-prep-reset");
        reset.Value = false; Observe("mismatch-prep-release");
        const BindingFlags binding = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        var slimeVoxel = doc.Objects.OfType<GH_Component>().Single(c => c.GetType().Name == "VoxelConstructor");
        object field = slimeVoxel.Params.Output[0].VolatileData.AllData(true).First()!.ScriptVariable();
        var fieldType = field.GetType();
        var dataType = fieldType.GetProperty("Data", binding)!.PropertyType;
        object alternateData = dataType.GetMethod("CreateFullDomain", binding)!
            .Invoke(null, new object[] { 22, 13, 1, 1.0 })!;
        object alternateField = fieldType.GetMethod("WithData", binding)!.Invoke(field, new[] { alternateData })!;
        var antSetup = doc.Objects.OfType<GH_Component>().Single(c => c.GetType().Name == "SlimeAntSetup" &&
            c.Params.Output[0].InstanceGuid == targetSetupSource.InstanceGuid);
        var antVoxelInput = (Param_GenericObject)antSetup.Params.Input[0];
        doc.Enabled = false;
        antVoxelInput.RemoveAllSources();
        antVoxelInput.PersistentData.Clear();
        antVoxelInput.PersistentData.Append(new GH_ObjectWrapper(alternateField));
        doc.Enabled = true;
        Observe("invalid-mismatched-grids");
        var loaded = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => a.GetName().Name.StartsWith("Nuclei4", StringComparison.Ordinal))
            .Select(a => new { name = a.GetName().Name, path = a.Location }).ToArray();
        var result = new { fixture, fixtureSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(fixture))),
            gha = options.V4Gha, events, teardown, loaded };
        File.WriteAllText(Path.Combine(root, "run-report.json"),
            JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
    }

    static void RunDiagnostic(string root, HostOptions options)
    {
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        string fixture = Path.Combine(root, "Slime_to_Ants_MVP.gh");
        var io = new GH_DocumentIO();
        if (!io.Open(fixture)) throw new InvalidOperationException("Cannot open coupled fixture.");
        using var doc = io.Document;
        var brain = doc.Objects.OfType<GH_Component>().Single(c => c.GetType().Name == "SlimeAntBrainSolver");
        var reset = (GH_BooleanToggle)brain.Params.Input[3].Sources.Single();
        var densityComponent = doc.Objects.OfType<GH_Component>().Single(c => c.GetType().Name == "Voxel_Values");
        SetOddSwapSettings(doc);
        GH_Document.EnableSolutions = true;
        doc.Enabled = true;
        doc.NewSolution(false);
        object Get(object value, string name) => value.GetType().GetField(name, all)!.GetValue(value)!;
        void Call(object value, string name, params object[] args)
            => value.GetType().GetMethod(name, all)!.Invoke(value, args);
        (object source, object target) Engines()
            => (Get(brain, "sourceEngine"), Get(brain, "targetEngine"));
        int[] Deposits(object engine) => (int[])engine.GetType().GetMethod("ReadBackValidationDeposits", all)!.Invoke(engine, null)!;
        float[] Density(object engine)
        {
            Call(engine, "ReadBackDensity");
            return (float[])((float[])Get(engine, "densityReadback")).Clone();
        }
        void Recipe(object source, object target, float gain)
            => Call(target, "AddSlimeDensityToRemainingFood", source, gain);
        void Reset()
        {
            reset.Value = true;
            reset.ExpireSolution(false);
            doc.NewSolution(false);
            reset.Value = false;
            reset.ExpireSolution(false);
            doc.NewSolution(false);
        }
        int Offset(object engine, string name) => (int)Get(engine, name);
        var pair = Engines();
        int foodOffset = Offset(pair.target, "foodRemainingOffset");
        int antFoodOffset = Offset(pair.target, "antFoodDepositOffset");
        int count = Offset(pair.target, "voxelCount");
        var density = Density(pair.source);
        var voxelOutput = densityComponent.Params.Output[0].VolatileData.AllData(true).FirstOrDefault();
        var voxelField = voxelOutput?.ScriptVariable();
        var voxelData = voxelField?.GetType().GetProperty("Data", all)?.GetValue(voxelField);
        var densityMap = voxelData?.GetType().GetField("Density")?.GetValue(voxelData);
        var mapValues = densityMap?.GetType().GetProperty("Values")?.GetValue(densityMap) as Array;
        var inputSummary = new { voxelType = voxelOutput?.GetType().FullName,
            fieldType = voxelField?.GetType().FullName,
            dataType = voxelData?.GetType().FullName,
            densityMapType = densityMap?.GetType().FullName,
            densityMapCount = mapValues?.Length,
            densityMapNonzero = mapValues?.Cast<object>().Count(x => Convert.ToDouble(x) != 0),
            runtimeWarnings = densityComponent.RuntimeMessages(GH_RuntimeMessageLevel.Warning).ToArray(),
            runtimeErrors = densityComponent.RuntimeMessages(GH_RuntimeMessageLevel.Error).ToArray() };
        int[] before = Deposits(pair.target);
        Recipe(pair.source, pair.target, 0f);
        int[] afterZero = Deposits(pair.target);
        Reset();
        pair = Engines();
        int[] beforePointOne = Deposits(pair.target);
        Recipe(pair.source, pair.target, 0.1f);
        int[] afterPointOne = Deposits(pair.target);
        Recipe(pair.source, pair.target, 0.1f);
        int[] afterSecond = Deposits(pair.target);

        // Diagnostic prefill near the uint limit. This bypasses normal GH solving.
        Reset();
        pair = Engines();
        var buffer = Get(pair.target, "depositBuffer");
        Call(pair.target, "UpdateUIntBufferRegion", buffer, foodOffset + 47,
            new uint[] { uint.MaxValue - 50 }, 1);
        int[] beforeSaturation = Deposits(pair.target);
        Recipe(pair.source, pair.target, 0.1f);
        int[] afterSaturation = Deposits(pair.target);

        // Tail-only patch: update the authored density values, force a new session,
        // then test the final cell in a partially occupied 256-thread group.
        var input = (Param_Number)densityComponent.Params.Input[2];
        input.PersistentData.Clear();
        for (int i = 0; i < count; i++)
            input.PersistentData.Append(new GH_Number(i == count - 1 ? 1 : 0), new GH_Path(0));
        input.ExpireSolution(false);
        densityComponent.ExpireSolution(false);
        doc.NewSolution(false);
        Reset();
        pair = Engines();
        var tailDensity = Density(pair.source);
        int[] beforeTail = Deposits(pair.target);
        Recipe(pair.source, pair.target, 0.1f);
        int[] afterTail = Deposits(pair.target);

        input.PersistentData.Clear();
        for (int i = 0; i < count; i++)
            input.PersistentData.Append(new GH_Number(i == 47 || i == 48 || i == 60 || i == 61 ? 1 : 0), new GH_Path(0));
        input.ExpireSolution(false);
        densityComponent.ExpireSolution(false);
        doc.NewSolution(false);
        Reset();
        pair = Engines();
        var oldField = Density(pair.source);
        var beforeDynamic = Deposits(pair.target);
        var stepToggle = (GH_BooleanToggle)brain.Params.Input[2].Sources.Single();
        stepToggle.Value = true; stepToggle.ExpireSolution(false); doc.NewSolution(false);
        var newField = Density(pair.source);
        var afterDynamic = Deposits(pair.target);
        var dynamicStepCount = Get(brain, "sourceSteps");

        var result = new
        {
            kind = "DIAGNOSTIC", fixture, gha = options.V4Gha, count,
            foodOffset, antFoodOffset, inputSummary, density, tailDensity,
            before, afterZero, beforePointOne, afterPointOne, afterSecond,
            beforeSaturation, afterSaturation, beforeTail, afterTail,
            oldField, newField, beforeDynamic, afterDynamic, dynamicStepCount
        };
        File.WriteAllText(Path.Combine(root, "diagnostic-arrays.json"),
            JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine("DIAGNOSTIC arrays saved; food offset=" + foodOffset + " voxel count=" + count);
    }

    static void RunPickup(string root, HostOptions options)
    {
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        string fixture = Path.Combine(root, "Slime_to_Ants_MVP.gh");
        var io = new GH_DocumentIO();
        if (!io.Open(fixture)) throw new InvalidOperationException("Cannot open pickup fixture.");
        using var doc = io.Document;
        var brain = doc.Objects.OfType<GH_Component>().Single(c => c.GetType().Name == "SlimeAntBrainSolver");
        var ant = doc.Objects.OfType<GH_Component>().Single(c => c.GetType().Name == "ParticleGroup_Constructor_Ant");
        var points = (Param_Point)ant.Params.Input[1];
        points.PersistentData.Clear();
        points.PersistentData.Append(new GH_Point(new Point3d(2.5, 8.5, 0.5)));
        var densityValues = (Param_Number)doc.Objects.OfType<GH_Component>()
            .Single(c => c.GetType().Name == "Voxel_Values").Params.Input[2];
        densityValues.PersistentData.Clear();
        for (int i = 0; i < 299; i++)
            densityValues.PersistentData.Append(new GH_Number(i == 33 ? 1 : 0), new GH_Path(0));
        var step = (GH_BooleanToggle)brain.Params.Input[2].Sources.Single();
        GH_Document.EnableSolutions = true;
        doc.Enabled = true;
        doc.NewSolution(false);
        object Get(object value, string name) => value.GetType().GetField(name, all)!.GetValue(value)!;
        void Call(object value, string name, params object[] args) => value.GetType().GetMethod(name, all)!.Invoke(value, args);
        var source = Get(brain, "sourceEngine");
        var target = Get(brain, "targetEngine");
        int foodOffset = (int)Get(target, "foodRemainingOffset");
        int stateOffset = (int)Get(target, "particleAntStateOffset");
        int[] Deposits() => (int[])target.GetType().GetMethod("ReadBackValidationDeposits", all)!.Invoke(target, null)!;
        float[] Positions()
        {
            Call(target, "ReadBackParticles");
            return (float[])((float[])Get(target, "particlePositionReadback")).Clone();
        }
        var events = new List<object>();
        void Observe(string label)
        {
            var d = Deposits();
            var p = Positions();
            events.Add(new { label, food33 = unchecked((uint)d[foodOffset + 33]),
                antState = unchecked((uint)d[stateOffset]),
                antPosition = p.Take(3).ToArray(),
                sourceSteps = Get(brain, "sourceSteps"), targetSteps = Get(brain, "targetSteps"),
                errors = brain.RuntimeMessages(GH_RuntimeMessageLevel.Error).ToArray() });
        }
        Observe("initial");
        bool graphInjection = Environment.GetEnvironmentVariable("NUCLEI_SA_PICKUP_GRAPH") == "1";
        float injectedGain = Environment.GetEnvironmentVariable("NUCLEI_SA_PICKUP_GAIN") == "0" ? 0f : 0.1f;
        if (!graphInjection)
        {
            Call(target, "AddSlimeDensityToRemainingFood", source, injectedGain);
            Observe("injected-before-movement");
        }
        var gain = doc.Objects.OfType<GH_Component>().Single(c => c.GetType().Name == "SlimeAntGpuFormula").Params.Input[1].Sources.Single() as Param_Number;
        gain!.PersistentData.Clear(); gain.PersistentData.Append(new GH_Number(graphInjection ? injectedGain : 0));
        gain.ExpireSolution(false);
        doc.NewSolution(false);
        for (int i = 1; i <= 6; i++)
        {
            step.Value = true; step.ExpireSolution(false); doc.NewSolution(false); Observe("step-" + i);
            step.Value = false; step.ExpireSolution(false); doc.NewSolution(false);
            if (graphInjection && i == 1)
            {
                gain.PersistentData.Clear(); gain.PersistentData.Append(new GH_Number(0));
                gain.ExpireSolution(false); doc.NewSolution(false);
            }
        }
        File.WriteAllText(Path.Combine(root, "pickup-diagnostic.json"),
            JsonSerializer.Serialize(new { kind = "DIAGNOSTIC", fixture, gha = options.V4Gha, injectedGain, graphInjection, events },
                new JsonSerializerOptions { WriteIndented = true }));
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int RenderDocGetApi(int version, out IntPtr api);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate void RenderDocSetPath([MarshalAs(UnmanagedType.LPUTF8Str)] string path);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate void RenderDocStart(IntPtr device, IntPtr window);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int RenderDocEnd(IntPtr device, IntPtr window);

    static void RunCapture(string root, HostOptions options)
    {
        string dll = Environment.GetEnvironmentVariable("NUCLEI_SA_RENDERDOC_DLL")
            ?? throw new InvalidOperationException("RenderDoc DLL path required.");
        string capturePrefix = Path.Combine(root,
            Environment.GetEnvironmentVariable("NUCLEI_SA_ODD_SWAP") == "1" ? "residency-odd-capture" : "residency-capture");
        IntPtr module = NativeLibrary.Load(dll);
        var getApi = Marshal.GetDelegateForFunctionPointer<RenderDocGetApi>(
            NativeLibrary.GetExport(module, "RENDERDOC_GetAPI"));
        if (getApi(10700, out IntPtr api) != 1 || api == IntPtr.Zero)
            throw new InvalidOperationException("RenderDoc API 1.7 unavailable.");
        IntPtr Function(int index) => Marshal.ReadIntPtr(api, index * IntPtr.Size);
        Marshal.GetDelegateForFunctionPointer<RenderDocSetPath>(Function(11))(capturePrefix);
        var start = Marshal.GetDelegateForFunctionPointer<RenderDocStart>(Function(19));
        var end = Marshal.GetDelegateForFunctionPointer<RenderDocEnd>(Function(21));

        var io = new GH_DocumentIO();
        string fixture = Path.Combine(root, "Slime_to_Ants_MVP.gh");
        if (!io.Open(fixture)) throw new InvalidOperationException("Cannot open capture fixture.");
        using var doc = io.Document;
        var brain = doc.Objects.OfType<GH_Component>().Single(c => c.GetType().Name == "SlimeAntBrainSolver");
        var step = (GH_BooleanToggle)brain.Params.Input[2].Sources.Single();
        SetOddSwapSettings(doc);
        GH_Document.EnableSolutions = true;
        doc.Enabled = true;
        doc.NewSolution(false);
        var records = new List<object>();
        void Edge(string name, bool value)
        {
            step.Value = value;
            step.ExpireSolution(false);
            doc.NewSolution(false);
            var count = brain.Params.Output[1].VolatileData.AllData(true).OfType<GH_Integer>().FirstOrDefault()?.Value;
            var errors = brain.RuntimeMessages(GH_RuntimeMessageLevel.Error).ToArray();
            records.Add(new { name, step = value, count, errors });
        }
        start(IntPtr.Zero, IntPtr.Zero);
        Console.WriteLine("RENDERDOC manual capture started"); Console.Out.Flush();
        Edge("step-1", true);
        Edge("release", false);
        Edge("step-2", true);
        int ended = end(IntPtr.Zero, IntPtr.Zero);
        Console.WriteLine("RENDERDOC manual capture ended=" + ended); Console.Out.Flush();
        File.WriteAllText(Path.Combine(root, "capture-run.json"), JsonSerializer.Serialize(new
        {
            kind = "RESIDENCY", fixture, gha = options.V4Gha, dll, capturePrefix, ended, records
        }, new JsonSerializerOptions { WriteIndented = true }));
    }
}
