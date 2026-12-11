using System;
using System.Drawing;
using System.Collections.Generic;
using System.Linq;
using Eto.Forms;
using Grasshopper2.Components;
using Grasshopper2.Display;
using Grasshopper2.Doc;
using Grasshopper2.Parameters;
using Grasshopper2.UI;
using GrasshopperIO;
using Nuclei4;
using Rhino.Geometry;

namespace Nuclei4.GH2
{
    [IoId("d49a5341-d18d-4ac8-a890-279fc65f38d0")]
    public sealed class Gh2VoxelPreviewComponent : NucleiGh2Component
    {
        const int MaxPointCloudPreviewSamples = 300000;
        const int StandardVolumeSamples = 128;
        GpuDensityFieldPreviewFrame gpuFrame;
        PointCloud points;
        BoundingBox bounds = BoundingBox.Empty;
        PlanarVoxelTexture planarTexture;
        VoxelField staticPreviewCacheField;
        VoxelGridData staticPreviewCacheData;
        int staticPreviewCacheResX;
        int staticPreviewCacheResY;
        int staticPreviewCacheResZ;
        int staticPreviewCacheValueIndex;
        double staticPreviewCacheMinimum;
        double staticPreviewCacheMaximum;
        double staticPreviewCacheVoxelSize;
        int staticPreviewCacheColourArgb;
        bool staticPreviewCachePlanar;
        int staticPreviewCachePointCount;
        double staticPreviewCacheDomainMinimum;
        double staticPreviewCacheDomainMaximum;
        Point3d[] planarBackgroundPolygon = Array.Empty<Point3d>();
        bool planarXY;
        bool planarXZ;
        bool planarYZ;
        bool tridimensional = true;
        VoxelObstaclePreview obstaclePreview;
        VoxelGridData obstacleData;
        VoxelScalarMap obstacleMaximumDensity;
        double obstaclePlanarOffset;
        VoxelFoodPreview foodPreview;
        VoxelGridData foodData;
        VoxelScalarMap foodSources;
        double foodPlanarOffset;
        bool foodPreviewGpuStatic;
        readonly Dictionary<int, Gh2VoxelPreviewComponent> extraLayers = new Dictionary<int, Gh2VoxelPreviewComponent>();
        readonly List<int> orderedExtraLayers = new List<int>();
        readonly bool isInternalLayer;
        readonly Guid internalRendererId = Guid.NewGuid();
        Guid RendererId => isInternalLayer ? internalRendererId : InstanceId;
        volatile GpuLayerSnapshot[] publishedGpuLayers;

        readonly struct GpuLayerSnapshot
        {
            internal readonly Guid RendererId;
            internal readonly GpuDensityFieldPreviewFrame Frame;

            internal GpuLayerSnapshot(Guid rendererId, GpuDensityFieldPreviewFrame frame)
            {
                RendererId = rendererId;
                Frame = frame;
            }
        }

        public Gh2VoxelPreviewComponent()
            : base(new Nomen("Voxel Preview", "Voxel Preview", "Nuclei", "Preview"))
        {
            Gh2PlanarPreviewLayers.EnsureEnabled();
            DocumentChanged += OnDocumentChanged;
            DisplayChanged += OnDisplayChanged;
        }

        public Gh2VoxelPreviewComponent(IReader reader) : base(Gh2VoxelPreviewArchiveUpgrade.Prepare(reader))
        {
            Gh2PlanarPreviewLayers.EnsureEnabled();
            DocumentChanged += OnDocumentChanged;
            DisplayChanged += OnDisplayChanged;
        }

        private Gh2VoxelPreviewComponent(bool internalLayer)
            : base(new Nomen("Voxel Preview", "Voxel Preview", "Nuclei", "Preview"))
        {
            isInternalLayer = internalLayer;
        }

        protected override void AddInputs(InputAdder adder)
        {
            adder.AddGeneric("Voxels", "voxels", "Voxel field to preview.", Access.Item, Requirement.MayBeMissing);
            var type = adder.AddInteger("Type", "type", "Selected V4 voxel maps.", Gh2Input.Integer(VoxelPreviewField.MinimumDensity), Access.Tree, Requirement.MustExist);
            type.Presets.Add("Minimum Density", string.Empty, VoxelPreviewField.MinimumDensity);
            type.Presets.Add("Maximum Density", string.Empty, VoxelPreviewField.MaximumDensity);
            type.Presets.Add("Speed", string.Empty, VoxelPreviewField.Speed);
            type.Presets.Add("Sensor Distance", string.Empty, VoxelPreviewField.SensorDistance);
            type.Presets.Add("Sensor Angle", string.Empty, VoxelPreviewField.SensorAngle);
            type.Presets.Add("Rotation Angle", string.Empty, VoxelPreviewField.RotationAngle);
            type.Presets.Add("Food", string.Empty, VoxelPreviewField.Food);
            type.Presets.Add("Slime Chemoattractants", string.Empty, VoxelPreviewField.SlimeChemoattractants);
            type.Presets.Add("Ant Food Pheromones", string.Empty, VoxelPreviewField.AntFoodPheromones);
            type.Presets.Add("Ant Base Pheromones", string.Empty, VoxelPreviewField.AntBasePheromones);
            adder.AddNumber("Minimum Threshold", "min", "Minimum voxel value for preview.", Gh2Input.Number(0), Access.Item, Requirement.MayBeMissing);
            adder.AddNumber("Maximum Threshold", "max", "Maximum voxel value for preview.", Gh2Input.Number(1), Access.Item, Requirement.MayBeMissing);
            var colour = adder.AddColour("Colour", "colour", "Custom voxel colour; black uses the V4 palette.", Access.Item, Requirement.MayBeMissing);
            colour.Set(new[] { Grasshopper2.Types.Colour.Colour.FromGdi(Color.FromArgb(0, 0, 0, 0)) });
        }

        protected override void AddOutputs(OutputAdder adder) { }

        protected override void Process(IDataAccess access)
        {
            EnsureTypeValueListCanPickMultiple();
            VoxelField field = Gh2DataAccess.GetVoxelField(access, 0, Globals.voxelSize);
            int[] selected = Gh2DataAccess.GetTreeItems<int>(access, 1);
            // A disconnected Type input keeps its default. An explicitly empty
            // connected checklist means the user requested no preview layers.
            if (selected.Length == 0 && Parameters.Inputs.ElementAt(1).Inputs.Count == 0)
                selected = new[] { VoxelPreviewField.MinimumDensity };
            selected = VoxelPreviewSelection.OrderAndExpand(selected);
            access.GetItem(2, out double minimum);
            access.GetItem(3, out double maximum);
            Color color = Gh2DataAccess.GetColour(access, 4);
            if (field == null || Display == ObjectDisplay.Hidden || selected.Length == 0)
            {
                ClearFrame();
                return;
            }

            bool automaticDomain = Parameters.Inputs.ElementAt(2).Inputs.Count == 0
                && Parameters.Inputs.ElementAt(3).Inputs.Count == 0;
            ProcessLayer(access, field, selected[0], minimum, maximum, color, automaticDomain);
            var retained = new HashSet<int>();
            orderedExtraLayers.Clear();
            for (int i = 1; i < selected.Length; i++)
            {
                int index = selected[i];
                retained.Add(index);
                if (!extraLayers.TryGetValue(index, out Gh2VoxelPreviewComponent layer))
                    extraLayers[index] = layer = new Gh2VoxelPreviewComponent(true);
                layer.ProcessLayer(access, field, index, minimum, maximum, color, automaticDomain);
                orderedExtraLayers.Add(index);
            }
            foreach (int index in extraLayers.Keys.ToArray())
                if (!retained.Contains(index))
                {
                    extraLayers[index].ClearFrame();
                    extraLayers.Remove(index);
                }
            PublishGpuLayers();
            if (gpuFrame != null && gpuFrame.IsValid && gpuFrame.VolumeMode
                || orderedExtraLayers.Any(index => extraLayers[index].gpuFrame != null
                    && extraLayers[index].gpuFrame.IsValid && extraLayers[index].gpuFrame.VolumeMode))
                Gh2GpuVoxelPreviewProviders.Mark3dPreview(field);
        }

        void EnsureTypeValueListCanPickMultiple()
        {
            if (Document == null) return;
            var input = Parameters.Inputs.ElementAt(1);
            if (input.Inputs.Count != 1) return;
            var source = Document.Objects.FindParameter(input.Inputs[0]);
            if (source is Grasshopper2.Parameters.Special.ValueListObject list
                && list.Mode != Grasshopper2.Parameters.Special.ValueListMode.PickAll)
                list.Mode = Grasshopper2.Parameters.Special.ValueListMode.PickAll;
        }

        void ProcessLayer(IDataAccess access, VoxelField field, int valueIndex,
            double minimum, double maximum, Color color, bool automaticDomain)
        {

            if (double.IsNaN(minimum) || double.IsInfinity(minimum)) minimum = 0;
            if (double.IsNaN(maximum) || double.IsInfinity(maximum)) maximum = 1;
            if (minimum > maximum) { double temp = minimum; minimum = maximum; maximum = temp; }
            if (color.IsEmpty) color = Color.Black;
            double cpuMinimum = minimum;
            double cpuMaximum = maximum;
            if (automaticDomain)
            {
                minimum = 0;
                maximum = float.MaxValue;
                cpuMinimum = double.NegativeInfinity;
                cpuMaximum = double.PositiveInfinity;
            }

            int densityPreviewScale = GetDensityPreviewScale(field.ResX, field.ResY, field.ResZ);
            gpuFrame = Gh2GpuVoxelPreviewProviders.Get(
                field, valueIndex, (float)minimum, (float)maximum, densityPreviewScale);
            if (gpuFrame == null || !gpuFrame.IsValid)
            {
                if (authoredVolumeSource == null) authoredVolumeSource = new VoxelVolumePreviewSource();
                gpuFrame = authoredVolumeSource.Get(field, valueIndex, (float)minimum, (float)maximum);
            }
            if (gpuFrame != null && gpuFrame.IsValid)
            {
                ApplyV4Style(gpuFrame, valueIndex, minimum, maximum, color);
                bounds = gpuFrame.ClippingBox;
                ClearCpuGeometry();
                points = null;
                UpdateStaticOverlays(field, valueIndex, 0, gpuPreview: true);
                if (!isInternalLayer) AddPreviewDomainMessage(access, automaticDomain ? 0 : minimum, automaticDomain ? 1 : maximum);
                return;
            }

            gpuFrame = null;
            GpuDensityFieldD3DRenderer.Unregister(RendererId);
            if (VoxelPreviewField.IsDynamicDensity(valueIndex)) field.EnsureDynamicStateCurrent();
            UpdateStaticOverlays(field, valueIndex, GetPlanarOffset(valueIndex, field.VoxelSize), gpuPreview: false);
            if (TryReuseStaticPreview(field, valueIndex, cpuMinimum, cpuMaximum, color,
                out double cachedMinimum, out double cachedMaximum))
            {
                if (!isInternalLayer) AddPreviewDomainMessage(access, cachedMinimum, cachedMaximum);
                return;
            }

            double previewMinimum;
            double previewMaximum;
            if (!BuildPlanarPreviewTexture(field, valueIndex, cpuMinimum, cpuMaximum, color,
                out previewMinimum, out previewMaximum))
            {
                BuildCpuPointCloud(field, valueIndex, cpuMinimum, cpuMaximum, color,
                    out previewMinimum, out previewMaximum);
            }
            RememberStaticPreview(field, valueIndex, cpuMinimum, cpuMaximum, color,
                previewMinimum, previewMaximum);
            if (!isInternalLayer) AddPreviewDomainMessage(access, previewMinimum, previewMaximum);
        }

        public override bool DisplayCapable => true;

        internal bool HasVisiblePlanarGpuFrame => Display != ObjectDisplay.Hidden
            && ((gpuFrame != null && gpuFrame.IsValid
                 && (gpuFrame.ResX == 1 || gpuFrame.ResY == 1 || gpuFrame.ResZ == 1))
                || orderedExtraLayers.Any(index => extraLayers[index].HasVisiblePlanarGpuFrame));

        public override BoundingBox DisplayBounds()
        {
            BoundingBox result = bounds;
            foreach (int index in orderedExtraLayers)
                result.Union(extraLayers[index].bounds);
            return result;
        }

        internal bool HasPlanarFrame => (gpuFrame != null && gpuFrame.IsValid
            ? gpuFrame.ResX == 1 || gpuFrame.ResY == 1 || gpuFrame.ResZ == 1
            : !tridimensional && bounds.IsValid)
            || orderedExtraLayers.Any(index => extraLayers[index].HasPlanarFrame);

        public override void DisplayFaces(Rhino.Display.DisplayPipeline pipeline, Guises guises, ref BoundingBox displayBounds)
        {
            displayBounds = DisplayBounds();
            if (HasPlanarFrame) return;
            DrawFrame(pipeline);
        }

        internal void DrawFrame(Rhino.Display.DisplayPipeline pipeline)
        {
            if (pipeline == null || Display == ObjectDisplay.Hidden) return;
            DrawPlanarFields(pipeline);
            DrawOverlays(pipeline);
        }

        internal void DrawPlanarFields(Rhino.Display.DisplayPipeline pipeline)
        {
            if (pipeline == null || Display == ObjectDisplay.Hidden) return;
            GpuLayerSnapshot[] snapshot = publishedGpuLayers;
            if (snapshot != null)
            {
                foreach (GpuLayerSnapshot layer in snapshot)
                    GpuDensityFieldD3DRenderer.TryDraw(layer.RendererId, pipeline, pipeline.Viewport, layer.Frame);
                return;
            }
            DrawOneField(pipeline);
            foreach (int index in orderedExtraLayers)
                extraLayers[index].DrawOneField(pipeline);
        }

        internal void DrawPlanarFood(Rhino.Display.DisplayPipeline pipeline)
        {
            if (pipeline == null || Display == ObjectDisplay.Hidden) return;
            GpuLayerSnapshot[] snapshot = publishedGpuLayers;
            if (snapshot != null)
            {
                foreach (GpuLayerSnapshot layer in snapshot)
                    if (VoxelPreviewField.HasFoodOverlay(layer.Frame.ValueIndex))
                        GpuDensityFieldD3DRenderer.TryDrawFoodOverlay(
                            layer.RendererId, pipeline, pipeline.Viewport, layer.Frame);
                return;
            }
            DrawOneFood(pipeline);
            foreach (int index in orderedExtraLayers)
                extraLayers[index].DrawOneFood(pipeline);
        }

        void DrawOverlays(Rhino.Display.DisplayPipeline pipeline)
        {
            obstaclePreview?.Draw(pipeline);
            foreach (int index in orderedExtraLayers)
                extraLayers[index].obstaclePreview?.Draw(pipeline);
            DrawPlanarFood(pipeline);
        }

        void DrawOneField(Rhino.Display.DisplayPipeline pipeline)
        {
            GpuDensityFieldPreviewFrame frame = gpuFrame;
            if (frame != null && frame.IsValid)
            {
                if (GpuDensityFieldD3DRenderer.TryDraw(RendererId, pipeline, pipeline.Viewport, frame))
                    return;
            }

            if (!tridimensional && !isInternalLayer && planarTexture == null)
                pipeline.DrawPolygon(planarBackgroundPolygon, Color.Black, true);

            PlanarVoxelTexture texture = planarTexture;
            if (texture != null)
            {
                texture.Draw(pipeline);
            }
            else
            {
                PointCloud cloud = points;
                if (cloud != null && cloud.Count > 0) pipeline.DrawPointCloud(cloud, 3);
            }
        }

        void DrawOneFood(Rhino.Display.DisplayPipeline pipeline)
        {
            GpuDensityFieldPreviewFrame frame = gpuFrame;
            if (frame != null && frame.IsValid && VoxelPreviewField.HasFoodOverlay(frame.ValueIndex))
                GpuDensityFieldD3DRenderer.TryDrawFoodOverlay(RendererId, pipeline, pipeline.Viewport, frame);
            foodPreview?.Draw(pipeline);
        }

        void PublishGpuLayers()
        {
            if (gpuFrame == null || !gpuFrame.IsValid)
            {
                publishedGpuLayers = null;
                return;
            }
            var layers = new GpuLayerSnapshot[orderedExtraLayers.Count + 1];
            layers[0] = new GpuLayerSnapshot(RendererId, gpuFrame);
            for (int i = 0; i < orderedExtraLayers.Count; i++)
            {
                Gh2VoxelPreviewComponent layer = extraLayers[orderedExtraLayers[i]];
                if (layer.gpuFrame == null || !layer.gpuFrame.IsValid)
                {
                    publishedGpuLayers = null;
                    return;
                }
                layers[i + 1] = new GpuLayerSnapshot(layer.RendererId, layer.gpuFrame);
            }
            publishedGpuLayers = layers;
        }

        void UpdateStaticOverlays(VoxelField field, int valueIndex, double planarOffset, bool gpuPreview)
        {
            // Both the planar GPU shader and CPU texture already color
            // maxDensity=0 purple. A coplanar mesh can hide that map.
            if (VoxelPreviewField.HasObstacleOverlay(valueIndex)
                && field.ResX > 1 && field.ResY > 1 && field.ResZ > 1
                && !gpuPreview)
            {
                if (!ReferenceEquals(obstacleData, field.Data)
                    || !ReferenceEquals(obstacleMaximumDensity, field.Data.MaximumDensity)
                    || obstaclePlanarOffset != planarOffset)
                {
                    obstaclePreview?.Dispose();
                    obstaclePreview = new VoxelObstaclePreview(field.Data, planarOffset);
                    obstacleData = field.Data;
                    obstacleMaximumDensity = field.Data.MaximumDensity;
                    obstaclePlanarOffset = planarOffset;
                }
            }
            else
            {
                obstaclePreview?.Dispose();
                obstaclePreview = null;
                obstacleData = null;
                obstacleMaximumDensity = null;
            }

            if (!gpuPreview && VoxelPreviewField.HasFoodOverlay(valueIndex))
            {
                if (!ReferenceEquals(foodData, field.Data)
                    || !ReferenceEquals(foodSources, field.Data.Food)
                    || foodPlanarOffset != planarOffset
                    || !gpuPreview
                    || !foodPreviewGpuStatic)
                {
                    foodPreview?.Dispose();
                    foodPreview = new VoxelFoodPreview(field.Data, planarOffset, index => gpuPreview
                        ? field.Data.Food.Get(index)
                        : Math.Max(field.Data.Food.Get(index), field.GetScalarValue(VoxelPreviewField.AntFood, index)));
                    foodData = field.Data;
                    foodSources = field.Data.Food;
                    foodPlanarOffset = planarOffset;
                    foodPreviewGpuStatic = gpuPreview;
                }
            }
            else
            {
                foodPreview?.Dispose();
                foodPreview = null;
                foodData = null;
                foodSources = null;
                foodPreviewGpuStatic = false;
            }
        }

        void ApplyV4Style(GpuDensityFieldPreviewFrame frame, int currentValueIndex, double minimum, double maximum, Color color)
        {
            int sourceValueIndex = VoxelPreviewField.SourceField(currentValueIndex);
            bool densityVolume = VoxelPreviewField.HasGpuDensityTexture(sourceValueIndex) && frame.VolumeMode;
            frame.VolumeRendererVersion = densityVolume && frame.HasGradientTexture ? 2 : 1;
            frame.FancyRender = false;
            frame.TransparentBackground = isInternalLayer;
            frame.UseNewRenderer = frame.VolumeMode;
            frame.ValueIndex = sourceValueIndex;
            frame.MinimumThreshold = (float)minimum;
            frame.MaximumThreshold = (float)maximum;
            frame.UseCustomColor = !VoxelPreviewField.IsCombinedDynamicDensity(currentValueIndex)
                && (color.R != 0 || color.G != 0 || color.B != 0);
            frame.ColorR = color.R / 255.0f;
            frame.ColorG = color.G / 255.0f;
            frame.ColorB = color.B / 255.0f;
            frame.ColorA = color.A > 0 ? color.A / 255.0f : 1.0f;
            frame.VolumeOpacity = 0.8f;
            frame.VolumeContrast = 1.5f
                * (frame.VolumeMode && VoxelPreviewField.IsStatic(sourceValueIndex) ? frame.PreviewScale : 1.0f);
            frame.VolumeSampleCount = StandardVolumeSamples;
            frame.PreviewScale = frame.VolumeContrast;
        }

        void BuildCpuPointCloud(VoxelField field, int valueIndex, double minimum, double maximum, Color color,
            out double domainMinimum, out double domainMaximum)
        {
            ClearPlanarTexture();
            SetPlanarMode(field);
            planarBackgroundPolygon = Array.Empty<Point3d>();
            bounds = CreateFieldBounds(field);
            if (VoxelPreviewField.IsDynamicDensity(valueIndex)) field.EnsureDynamicStateCurrent();

            CpuPreviewSample[] samples = CreateCpuPreviewSamples(field, valueIndex, minimum, maximum);
            bool automaticDomain = IsAutomaticDomain(minimum, maximum);
            domainMinimum = minimum;
            domainMaximum = maximum;
            if (automaticDomain)
            {
                domainMinimum = double.PositiveInfinity;
                domainMaximum = double.NegativeInfinity;
                for (int i = 0; i < samples.Length; i++)
                {
                    domainMinimum = Math.Min(domainMinimum, samples[i].Value);
                    domainMaximum = Math.Max(domainMaximum, samples[i].Value);
                }
                if (samples.Length == 0)
                {
                    domainMinimum = 0;
                    domainMaximum = 1;
                }
            }

            var palette = CreatePalette(valueIndex, color);
            points = new PointCloud();
            VoxelGridData data = field.Data;
            double range = domainMaximum - domainMinimum;
            for (int i = 0; i < samples.Length; i++)
            {
                CpuPreviewSample sample = samples[i];
                double normalized = range > 1e-12
                    ? (sample.Value - domainMinimum) / range
                    : (sample.Value > 0 ? 1 : 0);
                int colorIndex = Math.Max(0, Math.Min(255, (int)Math.Round(normalized * 255)));
                points.Add(data.CenterPoint(sample.FlatIndex), palette[colorIndex]);
            }
        }

        internal static CpuPreviewSample[] CreateCpuPreviewSamples(VoxelField field, int valueIndex,
            double minimum, double maximum)
        {
            VoxelGridData data = field.Data;
            int step = PreviewSampleStep(data.ResX, data.ResY, data.ResZ, MaxPointCloudPreviewSamples);
            var samples = new System.Collections.Generic.List<CpuPreviewSample>(Math.Min(data.ActiveCount, MaxPointCloudPreviewSamples));
            for (int x = 0; x < data.ResX; x += step)
            for (int y = 0; y < data.ResY; y += step)
            for (int z = 0; z < data.ResZ; z += step)
            {
                int flatIndex = data.FlatIndex(x, y, z);
                if (!TryGetPreviewValue(field, valueIndex, x, y, z, minimum, maximum, out double value)) continue;
                samples.Add(new CpuPreviewSample(flatIndex, value));
            }
            return samples.ToArray();
        }

        internal static int PreviewSampleStep(int resX, int resY, int resZ, int maxSamples)
        {
            long count = (long)Math.Max(1, resX) * Math.Max(1, resY) * Math.Max(1, resZ);
            if (count <= maxSamples) return 1;

            int step = 1;
            while (SampledCount(resX, resY, resZ, step) > maxSamples)
                step++;
            return step;
        }

        static long SampledCount(int resX, int resY, int resZ, int step)
        {
            return ((resX + step - 1L) / step)
                * ((resY + step - 1L) / step)
                * ((resZ + step - 1L) / step);
        }

        static bool IsAutomaticDomain(double minimum, double maximum)
        {
            return double.IsNegativeInfinity(minimum) && double.IsPositiveInfinity(maximum);
        }

        static void AddPreviewDomainMessage(IDataAccess access, double minimum, double maximum)
        {
            access.AddMessage(Message.Remark(FormatDomainValue(minimum) + " to " + FormatDomainValue(maximum),
                "Voxel preview value range."));
        }

        bool BuildPlanarPreviewTexture(VoxelField field, int valueIndex, double minimum, double maximum,
            Color customColor, out double domainMinimum, out double domainMaximum)
        {
            domainMinimum = minimum;
            domainMaximum = maximum;
            ClearPlanarTexture();
            SetPlanarMode(field);
            points = null;
            bounds = CreateFieldBounds(field);
            planarBackgroundPolygon = VoxelPlanarPreviewGeometry.CreateBackgroundPolygon(
                field.ResX, field.ResY, field.ResZ, field.VoxelSize);
            if (tridimensional) return false;

            if (VoxelPreviewField.IsDynamicDensity(valueIndex)) field.EnsureDynamicStateCurrent();
            int width = planarYZ ? field.ResY : field.ResX;
            int height = planarXY ? field.ResY : field.ResZ;
            if (width < 1 || height < 1) return false;

            double minimumValue = double.PositiveInfinity;
            double maximumValue = double.NegativeInfinity;
            for (int u = 0; u < width; u++)
            for (int v = 0; v < height; v++)
            {
                GetPlanarCoordinates(u, v, out int x, out int y, out int z);
                if (!TryGetPreviewValue(field, valueIndex, x, y, z, minimum, maximum, out double value)) continue;
                minimumValue = Math.Min(minimumValue, value);
                maximumValue = Math.Max(maximumValue, value);
            }

            bool automaticDomain = IsAutomaticDomain(minimum, maximum);
            if (double.IsPositiveInfinity(minimumValue) || double.IsNegativeInfinity(maximumValue))
            {
                minimumValue = automaticDomain ? 0 : minimum;
                maximumValue = automaticDomain ? 1 : maximum;
            }
            domainMinimum = automaticDomain ? minimumValue : minimum;
            domainMaximum = automaticDomain ? maximumValue : maximum;
            double textureDomainMinimum = domainMinimum;
            double textureDomainMaximum = domainMaximum;
            System.Collections.Generic.List<Color> palette = CreatePalette(valueIndex, customColor);

            planarTexture = new PlanarVoxelTexture(width, height, (u, v) =>
            {
                GetPlanarCoordinates(u, v, out int x, out int y, out int z);
                if (!TryGetPreviewValue(field, valueIndex, x, y, z, minimum, maximum, out double value))
                    return Color.Black;

                double range = textureDomainMaximum - textureDomainMinimum;
                double normalized = range > 1e-12 ? (value - textureDomainMinimum) / range : (value > 0 ? 1 : 0);
                int colorIndex = Math.Max(0, Math.Min(255, (int)Math.Round(normalized * 255)));
                Color result = palette[colorIndex];
                if (valueIndex == VoxelPreviewField.MaximumDensity
                    && value < VoxelOccupancy.BlockedMaxDensityThreshold)
                    return Color.FromArgb(255, 29, 19, 53);
                return result;
            }, (u, v) =>
            {
                double offset = GetPlanarOffset(valueIndex, field.VoxelSize);
                if (planarXY) return new Point3d(u * field.VoxelSize, v * field.VoxelSize, offset);
                if (planarXZ) return new Point3d(u * field.VoxelSize, offset, v * field.VoxelSize);
                return new Point3d(offset, u * field.VoxelSize, v * field.VoxelSize);
            });
            return true;
        }

        internal readonly struct CpuPreviewSample
        {
            internal CpuPreviewSample(int flatIndex, double value)
            {
                FlatIndex = flatIndex;
                Value = value;
            }

            internal readonly int FlatIndex;
            internal readonly double Value;
        }

        static bool TryGetPreviewValue(VoxelField field, int valueIndex, int x, int y, int z,
            double minimum, double maximum, out double value)
        {
            value = 0;
            VoxelGridData data = field.Data;
            int flatIndex = data.FlatIndex(x, y, z);
            if (!data.IsActive(flatIndex)) return false;

            switch (valueIndex)
            {
                case VoxelPreviewField.MinimumDensity:
                case VoxelPreviewField.MaximumDensity:
                case VoxelPreviewField.Speed:
                case VoxelPreviewField.SensorDistance:
                case VoxelPreviewField.SensorAngle:
                case VoxelPreviewField.RotationAngle:
                case VoxelPreviewField.Food:
                case VoxelPreviewField.AntFood:
                    value = field.GetScalarValue(valueIndex, flatIndex);
                    if (value < 0) return false;
                    break;
                case VoxelPreviewField.SlimeChemoattractants:
                    value = field.GetScalarValue(valueIndex, flatIndex);
                    if (value <= 0.01) return false;
                    break;
                case VoxelPreviewField.AntFoodPheromones:
                case VoxelPreviewField.AntBasePheromones:
                    value = field.GetScalarValue(valueIndex, flatIndex);
                    if (value <= 0.01) return false;
                    break;
                default:
                    return false;
            }

            return minimum <= value && value <= maximum;
        }

        void GetPlanarCoordinates(int u, int v, out int x, out int y, out int z)
        {
            if (planarXY)
            {
                x = u;
                y = v;
                z = 0;
            }
            else if (planarXZ)
            {
                x = u;
                y = 0;
                z = v;
            }
            else
            {
                x = 0;
                y = u;
                z = v;
            }
        }

        void SetPlanarMode(VoxelField field)
        {
            planarXY = false;
            planarXZ = false;
            planarYZ = false;
            tridimensional = true;
            if (field.ResX == 1) { planarYZ = true; tridimensional = false; }
            if (field.ResY == 1) { planarXZ = true; tridimensional = false; }
            if (field.ResZ == 1) { planarXY = true; tridimensional = false; }
            if (field.ResX > 1 && field.ResY > 1 && field.ResZ > 1)
            {
                tridimensional = true;
                planarXY = planarXZ = planarYZ = false;
            }
            else
            {
                tridimensional = false;
            }
        }

        static double GetPlanarOffset(int valueIndex, double voxelSize)
        {
            switch (valueIndex)
            {
                case 0: return voxelSize / 12;
                case 1: return voxelSize / 11;
                case 2: return voxelSize / 10;
                case 3: return voxelSize / 9;
                case 4: return voxelSize / 8;
                case 5: return voxelSize / 7;
                case 6: return voxelSize / 2.5;
                case VoxelPreviewField.AntFood: return voxelSize / 2.5;
                case 7: return voxelSize / 4;
                case 8: return voxelSize / 3;
                case 9: return voxelSize / 5;
                default: return voxelSize / 12;
            }
        }

        static BoundingBox CreateFieldBounds(VoxelField field)
        {
            var box = new BoundingBox(new Point3d(0, 0, 0), new Point3d(
                field.ResX * field.VoxelSize, field.ResY * field.VoxelSize, field.ResZ * field.VoxelSize));
            box.Inflate(Math.Max(field.VoxelSize * 2, 1.0));
            return box;
        }

        void ClearPlanarTexture()
        {
            planarTexture?.Dispose();
            planarTexture = null;
        }

        bool TryReuseStaticPreview(VoxelField field, int valueIndex, double minimum, double maximum,
            Color color, out double domainMinimum, out double domainMaximum)
        {
            domainMinimum = minimum;
            domainMaximum = maximum;
            if (!VoxelPreviewField.IsStatic(valueIndex)
                || !ReferenceEquals(staticPreviewCacheField, field)
                || !ReferenceEquals(staticPreviewCacheData, field.Data)
                || staticPreviewCacheResX != field.ResX
                || staticPreviewCacheResY != field.ResY
                || staticPreviewCacheResZ != field.ResZ
                || staticPreviewCacheValueIndex != valueIndex
                || Math.Abs(staticPreviewCacheMinimum - minimum) > 1e-12
                || Math.Abs(staticPreviewCacheMaximum - maximum) > 1e-12
                || Math.Abs(staticPreviewCacheVoxelSize - field.VoxelSize) > 1e-12
                || staticPreviewCacheColourArgb != color.ToArgb())
            {
                InvalidateStaticPreviewCache();
                return false;
            }

            if (staticPreviewCachePlanar)
            {
                if (planarTexture == null) return false;
            }
            else
            {
                if (points is null) return false;
                if (staticPreviewCachePointCount > 0
                    && !HasMatchingStaticPreviewPointCount(staticPreviewCachePointCount, points.Count)) return false;
            }
            bounds = CreateFieldBounds(field);
            domainMinimum = staticPreviewCacheDomainMinimum;
            domainMaximum = staticPreviewCacheDomainMaximum;
            return true;
        }

        internal static bool HasMatchingStaticPreviewPointCount(int cachedCount, int currentCount)
        {
            return cachedCount <= 0 || cachedCount == currentCount;
        }

        void RememberStaticPreview(VoxelField field, int valueIndex, double minimum, double maximum,
            Color color, double domainMinimum, double domainMaximum)
        {
            if (!VoxelPreviewField.IsStatic(valueIndex))
            {
                InvalidateStaticPreviewCache();
                return;
            }

            staticPreviewCacheField = field;
            staticPreviewCacheData = field.Data;
            staticPreviewCacheResX = field.ResX;
            staticPreviewCacheResY = field.ResY;
            staticPreviewCacheResZ = field.ResZ;
            staticPreviewCacheValueIndex = valueIndex;
            staticPreviewCacheMinimum = minimum;
            staticPreviewCacheMaximum = maximum;
            staticPreviewCacheVoxelSize = field.VoxelSize;
            staticPreviewCacheColourArgb = color.ToArgb();
            staticPreviewCachePlanar = !tridimensional;
            staticPreviewCachePointCount = staticPreviewCachePlanar || points is null ? 0 : points.Count;
            staticPreviewCacheDomainMinimum = domainMinimum;
            staticPreviewCacheDomainMaximum = domainMaximum;
        }

        void InvalidateStaticPreviewCache()
        {
            staticPreviewCacheField = null;
            staticPreviewCacheData = null;
            staticPreviewCachePointCount = 0;
        }

        void ClearCpuGeometry()
        {
            ClearPlanarTexture();
            planarBackgroundPolygon = Array.Empty<Point3d>();
            planarXY = planarXZ = planarYZ = false;
            tridimensional = true;
        }

        static System.Collections.Generic.List<Color> CreatePalette(int valueIndex, Color custom)
        {
            if (custom.R != 0 || custom.G != 0 || custom.B != 0)
                return VoxelPreviewPalette.CreateValuePalette(custom);
            VoxelPreviewPalette.EnsureInitialized();
            if (valueIndex == VoxelPreviewField.SlimeChemoattractants) return Globals.voxelColorList_chemoAttractants;
            if (valueIndex == VoxelPreviewField.AntFoodPheromones) return Globals.voxelColorList_antFoodPheromones;
            if (valueIndex == VoxelPreviewField.AntBasePheromones) return Globals.voxelColorList_antBasePheromones;
            return Globals.voxelColorList_White;
        }

        static string FormatDomainValue(double value)
        {
            if (Math.Abs(value) < 1e-12) value = 0;
            return value.ToString("0.###");
        }

        internal static int GetDensityPreviewScale(int resX, int resY, int resZ)
        {
            int width;
            int height;
            if (resX > 1 && resY > 1 && resZ == 1)
            {
                width = resX;
                height = resY;
            }
            else if (resX > 1 && resY == 1 && resZ > 1)
            {
                width = resX;
                height = resZ;
            }
            else if (resX == 1 && resY > 1 && resZ > 1)
            {
                width = resY;
                height = resZ;
            }
            else
            {
                return 1;
            }

            long scaledWidth = (long)width * HighResolutionDensityPreviewScale;
            long scaledHeight = (long)height * HighResolutionDensityPreviewScale;
            long scaledPixels = scaledWidth * scaledHeight;
            if (scaledWidth > MaxSharedPreviewTextureDimension
                || scaledHeight > MaxSharedPreviewTextureDimension
                || scaledPixels > MaxHighResolutionDensityPreviewPixels)
            {
                return 1;
            }

            return HighResolutionDensityPreviewScale;
        }

        const int HighResolutionDensityPreviewScale = 10;
        const int MaxSharedPreviewTextureDimension = 16384;
        const long MaxHighResolutionDensityPreviewPixels = 33554432;

        VoxelVolumePreviewSource authoredVolumeSource;

        void ClearFrame()
        {
            publishedGpuLayers = null;
            authoredVolumeSource?.Dispose();
            authoredVolumeSource = null;
            foreach (Gh2VoxelPreviewComponent layer in extraLayers.Values)
                layer.ClearFrame();
            extraLayers.Clear();
            orderedExtraLayers.Clear();
            InvalidateStaticPreviewCache();
            gpuFrame = null;
            ClearCpuGeometry();
            points = null;
            bounds = BoundingBox.Empty;
            obstaclePreview?.Dispose();
            obstaclePreview = null;
            obstacleData = null;
            obstacleMaximumDensity = null;
            obstaclePlanarOffset = 0;
            foodPreview?.Dispose();
            foodPreview = null;
            foodData = null;
            foodSources = null;
            foodPlanarOffset = 0;
            foodPreviewGpuStatic = false;
            GpuDensityFieldD3DRenderer.Unregister(RendererId);
        }

        void OnDocumentChanged(object sender, EventArgs e)
        {
            ClearFrame();
        }

        void OnDisplayChanged(object sender, EventArgs e)
        {
            if (Display == ObjectDisplay.Hidden)
            {
                ClearFrame();
                return;
            }
            if (Document != null) Document.Solution.DelayedExpire(this);
        }
    }
}
