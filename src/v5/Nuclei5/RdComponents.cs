using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Data;
using Grasshopper.Kernel.Special;
using Rhino.Geometry;

namespace Nuclei5
{
    public sealed class RdVoxels : GH_Component
    {
        public RdVoxels() : base("RD Voxels", "RD Voxels", "Build an XY reaction–diffusion lattice at the world origin.", "Nuclei5", " RD") { }
        public override Guid ComponentGuid => new Guid("18656487-3cbd-489f-ac5c-1d3f937f3905");
        protected override Bitmap Icon => null;

        protected override void RegisterInputParams(GH_InputParamManager p)
        {
            p.AddIntegerParameter("Nx", "Nx", "Cells along X", GH_ParamAccess.item, 128);
            p.AddIntegerParameter("Ny", "Ny", "Cells along Y", GH_ParamAccess.item, 128);
            p.AddIntegerParameter("Nz", "Nz", "Cells along Z. Use 1 for the planar lattice.", GH_ParamAccess.item, 1);
            p.AddNumberParameter("Cell Size", "Size", "World size of one cell", GH_ParamAccess.item, 1);
        }

        protected override void RegisterOutputParams(GH_OutputParamManager p)
        {
            p.AddGenericParameter("Grid", "Grid", "Full XY lattice at the world origin", GH_ParamAccess.item);
        }

        protected override void SolveInstance(IGH_DataAccess da)
        {
            int nx = 128, ny = 128, nz = 1;
            double size = 1;
            if (!da.GetData(0, ref nx) || !da.GetData(1, ref ny) || !da.GetData(2, ref nz) || !da.GetData(3, ref size)) return;
            try { da.SetData(0, SlimeAntCanvasData.Wrap(new RdGrid(nx, ny, nz, size))); }
            catch (ArgumentException e) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, e.Message); }
        }
    }

    public sealed class RdSeed : GH_Component
    {
        public RdSeed() : base("RD Seed", "RD Seed", "Initialize A and B on disks and exact cells.", "Nuclei5", " RD") { }
        public override Guid ComponentGuid => new Guid("570a33a6-3115-4e15-8d55-725b309917f3");
        protected override Bitmap Icon => null;

        protected override void RegisterInputParams(GH_InputParamManager p)
        {
            p.AddGenericParameter("Grid", "Grid", "Optional grid for baking the seed. Connect Voxels to Simulation Setup to share a grid.", GH_ParamAccess.item);
            p.AddPointParameter("Centers", "Centers", "Disk centers in world XY. The default is the grid center when neither Centers nor Cells is wired.", GH_ParamAccess.list);
            p.AddNumberParameter("Radius", "Radius", "Disk radius in cell units. The disk includes its boundary.", GH_ParamAccess.item, 6);
            p.AddNumberParameter("A", "A", "Seed concentrations for the centers followed by the exact cells. Supply one value or one per seed.", GH_ParamAccess.list, 0.5);
            p.AddNumberParameter("B", "B", "Seed concentrations for the centers followed by the exact cells. Supply one value or one per seed.", GH_ParamAccess.list, 0.25);
            p.AddIntegerParameter("Cells", "Cells", "Optional mask of exact flat cell indices, applied after disks.", GH_ParamAccess.list);
            p[0].Optional = p[1].Optional = p[5].Optional = true;
            for (int i = 1; i < p.ParamCount; i++)
                if (p[i].Access == GH_ParamAccess.list) p[i].DataMapping = GH_DataMapping.Flatten;
        }

        public override bool Read(GH_IO.Serialization.GH_IReader reader)
        {
            if (!base.Read(reader)) return false;
            Params.Input[0].Optional = true;
            Params.Input[0].Description = "Optional grid for baking the seed. Connect Voxels to Simulation Setup to share a grid.";
            return true;
        }

        protected override void RegisterOutputParams(GH_OutputParamManager p)
        {
            p.AddGenericParameter("Seeded Grid", "Seed", "Initial A and B for Simulation Setup", GH_ParamAccess.item);
        }

        protected override void SolveInstance(IGH_DataAccess da)
        {
            var centers = new List<Point3d>();
            var cells = new List<int>();
            var aValues = new List<double>();
            var bValues = new List<double>();
            double radius = 6;
            da.GetDataList(1, centers);
            if (!da.GetData(2, ref radius) || !da.GetDataList(3, aValues) || !da.GetDataList(4, bValues)) return;
            da.GetDataList(5, cells);

            try
            {
                bool defaultCenter = centers.Count == 0 && cells.Count == 0
                    && Params.Input[1].SourceCount == 0 && Params.Input[5].SourceCount == 0;
                var seed = new RdSeedDescription(centers, cells, radius, aValues, bValues, defaultCenter);
                object input = null;
                if (!da.GetData(0, ref input) && Params.Input[0].SourceCount == 0)
                {
                    da.SetData(0, SlimeAntCanvasData.Wrap(seed));
                    return;
                }

                var grid = SlimeAntCanvasData.Get<RdGrid>(input);
                if (grid == null && VoxelFieldAccess.TryResolve(input, 1.0, out var voxels))
                    grid = RdGrid.FromVoxels(voxels);
                if (grid == null)
                    throw new ArgumentException("Connect a full Construct Voxels or RD Voxels grid.");
                da.SetData(0, SlimeAntCanvasData.Wrap(RdSeededGrid.Bake(grid, new object[] { seed })));
            }
            catch (ArgumentException e) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, e.Message); }
        }
    }

    public sealed partial class RdSettings : GH_Component
    {
        public RdSettings() : base("RD Settings", "RD Settings", "Set Gray–Scott diffusion rates, timestep and boundaries.", "Nuclei5", " RD") { }
        public override Guid ComponentGuid => new Guid("1d655273-fde9-4c0c-9590-d467e7cabbf0");
        protected override Bitmap Icon => null;

        protected override void RegisterInputParams(GH_InputParamManager p)
        {
            p.AddNumberParameter("Da", "Da", "Diffusion rate for A", GH_ParamAccess.item, 0.16);
            p.AddNumberParameter("Db", "Db", "Diffusion rate for B", GH_ParamAccess.item, 0.08);
            p.AddNumberParameter("Feed", "F", "Base Feed rate in [0,1]", GH_ParamAccess.item, 0.04);
            p.AddNumberParameter("Kill", "K", "Base Kill rate in [0,1]", GH_ParamAccess.item, 0.06);
            p.AddNumberParameter("Timestep", "dt", "Positive timestep satisfying 4 × dt × max(Da, Db) ≤ 1", GH_ParamAccess.item, 1);
            p.AddBooleanParameter("Periodic", "Wrap", "Wrap both XY seams. False closes the edges.", GH_ParamAccess.item, false);
            p.AddNumberParameter("Feed Map", "F Map", "Optional Feed values in flat grid order", GH_ParamAccess.list);
            p.AddNumberParameter("Kill Map", "K Map", "Optional Kill values in flat grid order", GH_ParamAccess.list);
            p[6].Optional = p[7].Optional = true;
            p[6].DataMapping = p[7].DataMapping = GH_DataMapping.Flatten;
            p.AddNumberParameter("Substeps", "N", "Whole RD updates per shared tick, 1 to 64. Timestep applies to each update.", GH_ParamAccess.item, 1);
            RegisterSpatial(p);
        }

        public override bool Read(GH_IO.Serialization.GH_IReader reader)
        {
            presetIndex = reader.ItemExists("RdPreset") ? reader.GetInt32("RdPreset") : 0;
            if (presetIndex < 0 || presetIndex >= PresetNames.Length) presetIndex = 0;
            int restored = Params.Input.Count;
            while (restored > 8 && !reader.ChunkExists("param_input", restored - 1)) restored--;
            var added = Params.Input.Skip(restored).ToArray();
            foreach (var socket in added.Reverse()) Params.UnregisterInputParameter(socket, false);
            try { return base.Read(reader); }
            finally
            {
                foreach (var socket in added) Params.RegisterInputParam(socket);
                if (added.Length != 0) Params.OnParametersChanged();
            }
        }

        protected override void RegisterOutputParams(GH_OutputParamManager p)
        {
            p.AddGenericParameter("Settings", "Settings", "RD settings and optional spatial maps", GH_ParamAccess.item);
        }

        protected override void SolveInstance(IGH_DataAccess da)
        {
            double diffusionA = 0.16, diffusionB = 0.08, feed = 0.04, kill = 0.06, dt = 1, substeps = 1;
            bool periodic = false;
            if (!da.GetData(0, ref diffusionA) || !da.GetData(1, ref diffusionB) || !da.GetData(2, ref feed)
                || !da.GetData(3, ref kill) || !da.GetData(4, ref dt) || !da.GetData(5, ref periodic) || !da.GetData(8, ref substeps)) return;

            try
            {
                UpdatePresetStatus(diffusionA, diffusionB, feed, kill, dt);
                var settings = new RdSettingsData(diffusionA, diffusionB, feed, kill, dt, periodic,
                    ReadMap(da, 6, "Feed"), ReadMap(da, 7, "Kill"), substeps, ReadSpatial(da));
                da.SetData(0, SlimeAntCanvasData.Wrap(settings));
            }
            catch (ArgumentException e) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, e.Message); }
        }

        float[] ReadMap(IGH_DataAccess da, int index, string name)
        {
            var values = new List<double>();
            if (!da.GetDataList(index, values) && Params.Input[index].SourceCount == 0) return null;
            if (values.Count > GpuRdSession.MaximumCells || values.Any(value => !RdSettingsData.Unit(value)))
                throw new ArgumentException(name + " map exceeds the RD cell limit or contains a value outside [0,1].");
            return values.ConvertAll(value => (float)value).ToArray();
        }
    }

    public sealed class RdSetup : GH_Component
    {
        public RdSetup() : base("RD Setup", "RD Setup", "Describe the initial RD state for RD Solver or Brain.", "Nuclei5", " RD") { }
        public override Guid ComponentGuid => new Guid("fcf99702-2cb1-454a-aef7-69ee62b71799");
        public override GH_Exposure Exposure => GH_Exposure.hidden;
        protected override Bitmap Icon => null;

        protected override void RegisterInputParams(GH_InputParamManager p)
        {
            p.AddGenericParameter("Seeded Grid", "Seed", "RD Seed output", GH_ParamAccess.item);
            p.AddGenericParameter("Settings", "Settings", "RD Settings output", GH_ParamAccess.item);
        }

        protected override void RegisterOutputParams(GH_OutputParamManager p)
        {
            p.AddGenericParameter("Setup", "Setup", "Immutable setup for RD Solver or Brain", GH_ParamAccess.item);
        }

        protected override void SolveInstance(IGH_DataAccess da)
        {
            object seedInput = null, settingsInput = null;
            if (!da.GetData(0, ref seedInput) || !da.GetData(1, ref settingsInput)) return;
            var seed = SlimeAntCanvasData.Get<RdSeededGrid>(seedInput);
            var settings = SlimeAntCanvasData.Get<RdSettingsData>(settingsInput);
            if (seed == null || settings == null)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Connect a seeded RD grid and RD Settings.");
                return;
            }
            try { da.SetData(0, SlimeAntCanvasData.Wrap(new RdSetupData(InstanceGuid, seed, settings))); }
            catch (ArgumentException e) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, e.Message); }
        }
    }

    public sealed class RdSolver : GH_Component
    {
        GpuRdSession session;
        RdSetupData initial, observed;
        internal long Initializations { get; private set; }
        internal string LastSolutionCause { get; private set; }
        bool resetHeld;
        bool requiresReset;
        public RdSolver() : base("RD Solver", "RD Solver", "Advance a standalone Gray–Scott simulation using a native Trigger.", "Nuclei5", " RD") { }
        public override Guid ComponentGuid => new Guid("47406863-07c0-404a-92e4-7e54f357b79b");
        protected override Bitmap Icon => null;

        protected override void RegisterInputParams(GH_InputParamManager p)
        {
            p.AddGenericParameter("Setup", "Setup", "RD Setup output", GH_ParamAccess.item);
            p[0].Optional = true;
            p.AddBooleanParameter("Reset", "Reset", "Restore the seed and publish tick zero. Hold to keep the solver paused.", GH_ParamAccess.item, false);
        }

        protected override void RegisterOutputParams(GH_OutputParamManager p)
        {
            p.AddGenericParameter("State", "State", "Completed GPU RD state", GH_ParamAccess.item);
            p.AddIntegerParameter("Tick", "Tick", "Completed simulation ticks", GH_ParamAccess.item);
            p.AddTextParameter("Status", "Status", "RD solver state and D3D11 device mode", GH_ParamAccess.item);
        }

        protected override void SolveInstance(IGH_DataAccess da)
        {
            object input = null;
            bool reset = false;
            da.GetData(1, ref reset);
            bool resetEdge = reset && !resetHeld;
            var setup = da.GetData(0, ref input) ? SlimeAntCanvasData.Get<RdSetupData>(input) : null;
            if (setup == null)
            {
                if (Params.Input[0].SourceCount == 0) Release();
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Connect a valid RD Setup. Check the upstream seed and settings.");
                return;
            }

            if (requiresReset && !resetEdge)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "RD failed. Switch Reset off and back on to recreate the session.");
                return;
            }

            bool replacing = session == null || resetEdge;
            bool edited = !ReferenceEquals(observed, setup);
            observed = setup;
            if (!reset) resetHeld = false;
            if (!replacing && !initial.AlignedWith(setup))
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "Setup, grid or boundary changed. Press Reset to apply.");
                da.SetData(0, SlimeAntCanvasData.Wrap(new RdStateData(initial, session)));
                da.SetData(1, session.Tick);
                da.SetData(2, "Reset required");
                return;
            }
            bool writes = false;
            try
            {
                if (replacing)
                {
                    var replacement = setup.CreateSession();
                    var previous = session;
                    session = replacement;
                    initial = setup;
                    Initializations++;
                    requiresReset = false;
                    resetHeld = reset;
                    previous?.Dispose();
                }
                else if (!reset && !edited)
                {
                    setup.Settings.Prepare(session);
                    writes = true;
                    session.ApplyPreparedRuntime();
                    session.Step();
                }
                LastSolutionCause = reset ? "Reset held" : replacing ? "Initialized" : edited ? "Edit staged" : "Step";
                string device = session.SoftwareFallback ? "D3D11 software" : "D3D11 hardware";
                da.SetData(0, SlimeAntCanvasData.Wrap(new RdStateData(setup, session)));
                da.SetData(1, session.Tick);
                da.SetData(2, $"{LastSolutionCause} · {device} · {session.UpdateCount} RD updates"
                    + (initial.Seed.Signature != setup.Seed.Signature ? " · Seed pending Reset" : ""));
                Message = $"{session.Tick} ticks · {session.UpdateCount} updates";
            }
            catch (Exception e)
            {
                if (!writes)
                {
                    session?.DiscardPreparedRuntime();
                    AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "RD could not prepare. " + e.Message);
                    return;
                }
                Release();
                requiresReset = true;
                var document = OnPingDocument();
                if (document != null)
                    foreach (var trigger in document.Objects.OfType<GH_Timer>())
                        if (trigger.Targets.Count() == 1 && trigger.Targets.Contains(InstanceGuid)) trigger.Locked = true;
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "RD could not advance. " + e.Message);
            }
        }

        void Release()
        {
            session?.Dispose();
            session = null;
            initial = observed = null;
            resetHeld = false;
        }

        public override void RemovedFromDocument(GH_Document document)
        {
            Release();
            base.RemovedFromDocument(document);
        }

        public override void DocumentContextChanged(GH_Document document, GH_DocumentContext context)
        {
            if (context == GH_DocumentContext.Close) Release();
            base.DocumentContextChanged(document, context);
        }
    }
}

