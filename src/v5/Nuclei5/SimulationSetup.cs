using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Data;
using Grasshopper.Kernel.Types;
using static Nuclei5.ParticleGroup;

namespace Nuclei5
{
    public sealed class SimulationSetup : GH_Component
    {
        static readonly HashSet<string> ParticleSettings = new HashSet<string>(StringComparer.Ordinal)
        {
            "VoxelSettingsSlime", "VoxelSettingsAnt", "SpeciesInteractionSettings", "WrapSettings", "SolverSettings",
            "TrailSettings", "DivisionSettings", "DeathSettings", "PopulationSettings"
        };

        static readonly RdSettingsData DefaultRdSettings = new RdSettingsData(0.16, 0.08, 0.04, 0.06, 1, false, null, null);

        object[] cachedSeeds = Array.Empty<object>();
        RdSeededGrid cachedSeed;

        public SimulationSetup() : base("Simulation Setup", "Setup",
            "Describe one independent slime, ant or reaction–diffusion simulation.", "Nuclei5", " Experiment") { }

        public override Guid ComponentGuid => new Guid("c1ab5b98-c0bc-43d6-a515-ea9424fbb98b");
        public override GH_Exposure Exposure => GH_Exposure.primary;
        protected override Bitmap Icon => null;

        protected override void RegisterInputParams(GH_InputParamManager p)
        {
            p.AddGenericParameter("Voxels", "Voxels", "Shared voxel grid. A particle simulation can also create a grid from its particles.", GH_ParamAccess.item);
            p.AddGenericParameter("Initial Conditions", "Initial", "Particle groups of one species, or RD Seeds applied in wire order.", GH_ParamAccess.list);
            p.AddGenericParameter("Settings", "Settings", "Particle settings tokens or one RD Settings value. Disconnect to use defaults.", GH_ParamAccess.list);
            p[0].Optional = p[1].Optional = p[2].Optional = true;
            p[1].DataMapping = p[2].DataMapping = GH_DataMapping.Flatten;
        }

        protected override void RegisterOutputParams(GH_OutputParamManager p) =>
            p.AddGenericParameter("Setup", "Setup", "Simulation identity and initialization inputs for Brain or the standalone solver.", GH_ParamAccess.item);

        protected override void SolveInstance(IGH_DataAccess da)
        {
            if (da.Iteration != 0) return;
            Message = string.Empty;
            try
            {
                var voxelsInput = Params.Input[0];
                var settingsInput = Params.Input[2];
                RequireSingleBranch(1);
                RequireSingleBranch(2);
                var initial = new List<object>();
                if (!da.GetDataList(1, initial) || initial.Count == 0)
                    throw new ArgumentException("Connect at least one particle group or RD Seed to Initial Conditions.");

                var settings = new List<object>();
                if ((!da.GetDataList(2, settings) || settings.Count == 0) && settingsInput.SourceCount != 0)
                    throw new ArgumentException("The connected Settings input produced no values.");
                object grid = null;
                if (voxelsInput.SourceCount != 0
                    && (voxelsInput.VolatileDataCount != 1 || !da.GetData(0, ref grid) || grid == null))
                    throw new ArgumentException("Connect one valid grid to Voxels.");

                object setup = BuildSetup(Unwrap(grid), InWireOrder(1, initial), InWireOrder(2, settings),
                    voxelsInput.SourceCount != 0);
                da.SetData(0, SlimeAntCanvasData.Wrap(setup));
            }
            catch (Exception e) when (e is ArgumentException || e is FormatException || e is OverflowException)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, e.Message);
            }
        }

        object BuildSetup(object grid, object[] initial, object[] settings, bool hasGrid)
        {
            // Add future simulation kinds here from typed Initial Conditions, followed by
            // their description adapter in BrainSetup and the matching solver.
            if (initial.All(value => value is ParticleGroup))
                return BuildParticleSetup(grid, initial.Cast<ParticleGroup>().ToArray(), settings, hasGrid);
            if (initial.All(value => value is RdSeedDescription || value is RdSeededGrid))
                return BuildRdSetup(grid, initial, settings, hasGrid);
            throw new ArgumentException("Initial Conditions must contain particle groups of one species or RD Seeds. Split different simulations into separate setups.");
        }

        SlimeAntSetupData BuildParticleSetup(object grid, ParticleGroup[] groups, object[] settings, bool hasGrid)
        {
            bool ants = groups[0].ant;
            if (groups.Any(group => group.ant != ants))
                throw new ArgumentException("Initial Conditions mixes slime and ants. Use one Simulation Setup for each species.");

            VoxelField voxels = null;
            if (hasGrid && !VoxelFieldAccess.TryResolve(grid, 1.0, out voxels))
                throw new ArgumentException("Voxels requires a compatible Construct Voxels field for particle simulations.");
            var tokens = new List<string>(settings.Length);
            foreach (object value in settings)
            {
                if (!(value is string text) || string.IsNullOrWhiteSpace(text))
                    throw new ArgumentException("Particle Setup Settings requires native particle settings tokens.");
                string token = text.Trim();
                int separator = token.IndexOf(' ');
                string key = separator < 0 ? token : token.Substring(0, separator);
                if (separator < 0 || !ParticleSettings.Contains(key)
                    || (ants ? key == "VoxelSettingsSlime" : key == "VoxelSettingsAnt"))
                    throw new ArgumentException("Settings token '" + key + "' is incompatible with " + (ants ? "ants." : "slime."));
                tokens.Add(token);
            }

            var setup = new SlimeAntSetupData
            {
                Id = InstanceGuid,
                Voxels = voxels,
                Groups = groups,
                Settings = SolverGpuSettings.FromStrings(tokens),
                InputSignature = SlimeAntInputSignature.Compute(voxels, groups, tokens)
            };
            cachedSeed = null;
            cachedSeeds = Array.Empty<object>();
            Message = ants ? "Ants" : "Slime";
            return setup;
        }

        RdSetupData BuildRdSetup(object gridValue, object[] seeds, object[] settings, bool hasGrid)
        {
            var rdSettings = settings.Length == 0 ? DefaultRdSettings
                : settings.Length == 1 ? settings[0] as RdSettingsData : null;
            if (rdSettings == null)
                throw new ArgumentException("Connect exactly one RD Settings output, or disconnect Settings to use defaults.");

            RdGrid grid = gridValue as RdGrid;
            if (grid == null && VoxelFieldAccess.TryResolve(gridValue, 1.0, out var voxels))
                grid = RdGrid.FromVoxels(voxels);
            if (grid == null && !hasGrid) grid = seeds.OfType<RdSeededGrid>().FirstOrDefault()?.Grid;
            if (grid == null)
                throw new ArgumentException("Connect one full XY Construct Voxels grid to Voxels for RD seeds.");
            rdSettings.ValidateGrid(grid);

            if (cachedSeed == null || !grid.AlignedWith(cachedSeed.Grid) || !seeds.SequenceEqual(cachedSeeds))
            {
                cachedSeed = RdSeededGrid.Bake(grid, seeds);
                cachedSeeds = seeds;
            }
            var setup = new RdSetupData(InstanceGuid, cachedSeed, rdSettings);
            Message = "RD";
            return setup;
        }

        void RequireSingleBranch(int index)
        {
            var param = Params.Input[index];
            if (param.Sources.Any(source => source.VolatileData.PathCount > 1))
                throw new ArgumentException(param.Name + " has multiple tree branches. Use one list per Setup.");
            if (param.Sources.Any(source => source.VolatileDataCount == 0))
                throw new ArgumentException("A connected " + param.Name + " source produced no values.");
        }

        object[] InWireOrder(int index, List<object> merged)
        {
            // GH can merge distinct paths in path order before flattening. Each
            // source has one branch, so use source order for multiple wires.
            var sources = Params.Input[index].Sources;
            if (sources.Count < 2) return merged.Select(Unwrap).ToArray();
            return sources.SelectMany(source => source.VolatileData.AllData(true))
                .Select(Unwrap).ToArray();
        }

        static object Unwrap(object value)
        {
            // Grasshopper can nest generic wrappers around native parameter goo.
            for (int depth = 0; depth < 8; depth++)
            {
                object next;
                if (value is ParticleGroupGoo particle) next = particle.Value;
                else if (value is GH_ObjectWrapper wrapper) next = wrapper.Value;
                else if (value is GH_String text) next = text.Value;
                else if (value is IGH_Goo goo) next = goo.ScriptVariable();
                else return value;
                if (ReferenceEquals(value, next)) return value;
                value = next;
            }
            return value;
        }
    }
}
