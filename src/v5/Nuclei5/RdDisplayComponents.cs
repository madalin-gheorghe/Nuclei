using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Data;
using Rhino.Geometry;

namespace Nuclei5
{
    public sealed class RdPreview : GH_Component
    {
        RdStateData state;
        RdField field;
        float rangeMin, rangeMax;
        int palette;
        PlanarVoxelTexture texture;
        bool attemptedTexture;
        internal long PixelUploadBytes { get; private set; }

        public RdPreview() : base("RD Preview", "RD Preview", "Draw A or B as a planar texture in the Rhino viewport.", "Nuclei5", " RD") { }
        public override Guid ComponentGuid => new Guid("78531f11-36e5-4db4-b74c-9dd357540d51");
        protected override Bitmap Icon => null;
        public override bool IsPreviewCapable => true;
        public override BoundingBox ClippingBox => state?.Grid.Bounds ?? BoundingBox.Empty;

        protected override void RegisterInputParams(GH_InputParamManager p)
        {
            p.AddGenericParameter("State", "State", "Completed RD state", GH_ParamAccess.item);
            p.AddIntegerParameter("Field", "A/B", "0: A concentration. 1: B concentration.", GH_ParamAccess.item, 1);
            p.AddIntervalParameter("Range", "Range", "Concentration display range", GH_ParamAccess.item, new Interval(0, 1));
            p.AddIntegerParameter("Palette", "Palette", "0: grayscale. 1: violet to yellow.", GH_ParamAccess.item, 0);
        }

        protected override void RegisterOutputParams(GH_OutputParamManager p) { }

        protected override void SolveInstance(IGH_DataAccess da)
        {
            object input = null;
            int channel = 1, colors = 0;
            Interval range = new Interval(0, 1);
            var candidate = da.GetData(0, ref input) ? SlimeAntCanvasData.Get<RdStateData>(input) : null;
            if (candidate == null || !da.GetData(1, ref channel) || !da.GetData(2, ref range) || !da.GetData(3, ref colors))
            {
                Clear();
                return;
            }

            float minimum = (float)range.T0;
            float maximum = (float)range.T1;
            if ((channel != 0 && channel != 1) || (colors != 0 && colors != 1)
                || !GpuRdSession.Finite(minimum) || !GpuRdSession.Finite(maximum)
                || !(minimum < maximum) || !GpuRdSession.Finite(maximum - minimum)
                || !GpuRdSession.Finite(1f / (maximum - minimum)))
            {
                Clear();
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Choose field 0 or 1, palette 0 or 1, and a finite increasing display range.");
                return;
            }

            RdField selected = channel == 0 ? RdField.A : RdField.B;
            if (state?.Session == candidate.Session && state.Generation == candidate.Generation
                && field == selected && palette == colors && rangeMin == minimum && rangeMax == maximum)
                return;

            Clear();
            state = candidate;
            field = selected;
            palette = colors;
            rangeMin = minimum;
            rangeMax = maximum;
        }

        public override void DrawViewportMeshes(IGH_PreviewArgs args)
        {
            if (Hidden || Locked || state == null || state.Generation != state.Session.Generation) return;
            if (!attemptedTexture)
            {
                attemptedTexture = true;
                try
                {
                    int[] pixels = state.Session.PreviewPixels(field, rangeMin, rangeMax, palette);
                    RdGrid grid = state.Grid;
                    texture = new PlanarVoxelTexture(grid.Nx, grid.Ny, pixels,
                        (x, y) => new Point3d(x * grid.CellSize, y * grid.CellSize, 0.5 * grid.CellSize));
                    foreach (var tile in texture.Tiles)
                        PixelUploadBytes += (long)(tile.Width + 2) * (tile.Height + 2) * sizeof(int);
                }
                catch (Exception e)
                {
                    Rhino.RhinoApp.WriteLine("RD Preview: " + e.Message);
                }
            }

            texture?.Draw(args.Display);
        }

        void Clear()
        {
            texture?.Dispose();
            texture = null;
            state = null;
            attemptedTexture = false;
        }

        public override void RemovedFromDocument(GH_Document document)
        {
            Clear();
            base.RemovedFromDocument(document);
        }

        public override void DocumentContextChanged(GH_Document document, GH_DocumentContext context)
        {
            if (context == GH_DocumentContext.Close) Clear();
            base.DocumentContextChanged(document, context);
        }
    }

    public sealed class RdExtract : GH_Component
    {
        sealed class Sample
        {
            internal RdField Field;
            internal bool All;
            internal int[] Indices;
            internal float[] Values;
            internal Point3d[] Centers;
            internal RdGrid Grid;
            internal int Tick;
        }

        readonly List<Sample> cache = new List<Sample>();
        GpuRdSession previousSession;
        long cacheGeneration;
        Sample sample;
        bool requestHeld;

        public RdExtract() : base("RD Extract", "RD Extract", "Sample completed A or B on the rising edge of Request.", "Nuclei5", " RD") { }
        public override Guid ComponentGuid => new Guid("78ba62aa-1d04-497a-9fd8-12aecb79042e");
        protected override Bitmap Icon => null;

        protected override void RegisterInputParams(GH_InputParamManager p)
        {
            p.AddGenericParameter("State", "State", "Completed RD state", GH_ParamAccess.item);
            p.AddIntegerParameter("Field", "A/B", "0: A concentration. 1: B concentration.", GH_ParamAccess.item, 1);
            p.AddIntegerParameter("Selection", "Cells", "Flat cell indices. An empty list selects no cells.", GH_ParamAccess.list);
            p.AddBooleanParameter("Request", "Request", "Switch on to sample once. Switch back off before requesting again.", GH_ParamAccess.item, false);
            p.AddBooleanParameter("All", "All", "Sample the full grid when Request rises.", GH_ParamAccess.item, false);
            p[2].Optional = true;
            p[2].DataMapping = GH_DataMapping.Flatten;
        }

        protected override void RegisterOutputParams(GH_OutputParamManager p)
        {
            p.AddNumberParameter("Values", "Values", "Concentrations in ascending flat cell order", GH_ParamAccess.list);
            p.AddPointParameter("Centers", "Centers", "World centers for the sampled cells", GH_ParamAccess.list);
            p.AddGenericParameter("Grid", "Grid", "Grid at the sampled state", GH_ParamAccess.item);
            p.AddIntegerParameter("Tick", "Tick", "Tick when these values were sampled", GH_ParamAccess.item);
        }

        protected override void SolveInstance(IGH_DataAccess da)
        {
            object input = null;
            int channel = 1;
            bool request = false, all = false;
            da.GetData(3, ref request);
            bool rising = request && !requestHeld;
            requestHeld = request;

            var state = da.GetData(0, ref input) ? SlimeAntCanvasData.Get<RdStateData>(input) : null;
            if (state?.Session != previousSession)
            {
                Clear();
                previousSession = state?.Session;
            }
            if (state == null) return;
            if (state.Generation != cacheGeneration)
            {
                cache.Clear();
                cacheGeneration = state.Generation;
            }

            if (rising && da.GetData(1, ref channel) && da.GetData(4, ref all))
            {
                var indices = new List<int>();
                if (!all) da.GetDataList(2, indices);
                if (channel != 0 && channel != 1)
                    AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Select field 0 for A or 1 for B.");
                else if (indices.Any(index => index < 0 || index >= state.Grid.Count))
                    AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Cell indices must be between 0 and " + (state.Grid.Count - 1) + ".");
                else if (state.Generation != state.Session.Generation)
                    AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "The RD state has advanced. Connect the current solver output.");
                else
                {
                    var requested = indices.Distinct().OrderBy(index => index).ToArray();
                    var field = channel == 0 ? RdField.A : RdField.B;
                    try { sample = GetSample(state, field, requested, all); }
                    catch (Exception e) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "RD extraction failed. " + e.Message); }
                }
            }

            if (sample == null) return;
            da.SetDataList(0, sample.Values.Select(value => (double)value));
            da.SetDataList(1, sample.Centers);
            da.SetData(2, SlimeAntCanvasData.Wrap(sample.Grid));
            da.SetData(3, sample.Tick);
        }

        Sample GetSample(RdStateData state, RdField field, int[] indices, bool all)
        {
            var match = cache.FirstOrDefault(entry => entry.Field == field && entry.All == all && entry.Indices.SequenceEqual(indices));
            if (match != null) return match;

            float[] values = state.Session.Extract(field, indices, all);
            var centers = new Point3d[values.Length];
            for (int i = 0; i < values.Length; i++) centers[i] = state.Grid.Center(all ? i : indices[i]);

            var result = new Sample
            {
                Field = field, All = all, Indices = indices, Values = values, Centers = centers, Grid = state.Grid, Tick = state.Tick
            };
            cache.Add(result);
            return result;
        }

        void Clear()
        {
            previousSession = null;
            cache.Clear();
            sample = null;
        }

        public override void RemovedFromDocument(GH_Document document)
        {
            Clear();
            base.RemovedFromDocument(document);
        }

        public override void DocumentContextChanged(GH_Document document, GH_DocumentContext context)
        {
            if (context == GH_DocumentContext.Close) Clear();
            base.DocumentContextChanged(document, context);
        }
    }
}
