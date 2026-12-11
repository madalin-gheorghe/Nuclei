using Grasshopper.Kernel;
using Rhino.Geometry;
using Grasshopper.Kernel.Types;
using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Threading.Tasks;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using GH_IO.Serialization;
using static Rhino.UI.Fonts;

namespace Nuclei4
{
    public class Preview_Voxel : GH_Component
    {
        /// <summary>
        /// Initializes a new instance of the Voxel_Preview class.
        /// </summary>
        public Preview_Voxel()
          : this("Voxel Preview", "Voxel Preview", "Displays voxel values in the Rhino viewport")
        {
        }

        protected Preview_Voxel(string name, string nickname, string description)
          : base(name, nickname, description, "Nuclei4", "Preview")
        {
        }

        private Preview_Voxel(bool internalLayer)
            : this("Voxel Preview", "Voxel Preview", "Displays voxel values in the Rhino viewport")
        {
            isInternalLayer = internalLayer;
        }

        /// <summary>
        /// Registers all the input parameters for this component.
        /// </summary>
        protected override void RegisterInputParams(GH_Component.GH_InputParamManager pManager)
        {
            //0
            pManager.AddGenericParameter("Voxels", "voxels", "Connects to Voxel Constructor", GH_ParamAccess.item);
            //1
            pManager.AddIntegerParameter("Type", "type", "Selected voxel maps", GH_ParamAccess.list, 0);
            //2
            pManager.AddNumberParameter("Minimum Treshold", "min", "Minimum Voxel Value for Preview", GH_ParamAccess.item, 0);
            pManager[2].Optional = true;
            //3
            pManager.AddNumberParameter("Maximum Treshold", "max", "Maximum Voxel Value for Preview", GH_ParamAccess.item, 1);
            pManager[3].Optional = true;
            //4
            pManager.AddColourParameter("Colour", "colour", "The Display Colour of Voxel Values", GH_ParamAccess.item, Color.FromArgb(0,0,0,0));
            pManager[4].Optional = true;
        }

        /// <summary>
        /// Registers all the output parameters for this component.
        /// </summary>
        /// 
        
        protected override void RegisterOutputParams(GH_Component.GH_OutputParamManager pManager)
        {
        }

        /// <summary>
        /// This is the method that actually does the work.
        /// </summary>
        /// <param name="DA">The DA object is used to retrieve from inputs and store in outputs.</param>
        protected override void SolveInstance(IGH_DataAccess DA)
        {
            VoxelFoodValueList.EnsureSeparateFoodChoices(this, 1);
            if (Params.Input[0].SourceCount != 0)
            {
                VoxelField inputField;
                if (VoxelFieldAccess.TryGet(DA, "Voxels", Globals.voxelSize, out inputField))
                {
                    voxel = inputField;
                }
                else
                {
                    voxel = null;
                    clearPreviewCache();
                }
            } else
            {
                voxel = null;
                clearPreviewCache();
            }

            ensureCombinedPreviewChoices();

            var rawTypes = new List<int>();
            DA.GetDataList("Type", rawTypes);
            if (rawTypes.Count == 0) rawTypes.Add(VoxelPreviewField.MinimumDensity);
            int[] selected = VoxelPreviewSelection.OrderAndExpand(rawTypes);
            double inputMin = 0;
            double inputMax = 1;
            DA.GetData("Minimum Treshold", ref inputMin);
            DA.GetData("Maximum Treshold", ref inputMax);
            bool hasMinimumInput = Params.Input[2].SourceCount != 0;
            bool hasMaximumInput = Params.Input[3].SourceCount != 0;
            Color inputColour = Color.Black;
            DA.GetData("Colour", ref inputColour);
            if (selected.Length == 0) { clearPreviewCache(); return; }
            ProcessLayer(voxel, selected[0], inputMin, inputMax, inputColour,
                !hasMinimumInput && !hasMaximumInput);
            var retained = new HashSet<int>();
            orderedExtraLayers.Clear();
            for (int i = 1; i < selected.Length; i++)
            {
                int index = selected[i];
                retained.Add(index);
                if (!extraLayers.TryGetValue(index, out Preview_Voxel layer))
                    extraLayers[index] = layer = new Preview_Voxel(true);
                layer.ProcessLayer(voxel, index, inputMin, inputMax, inputColour,
                    !hasMinimumInput && !hasMaximumInput);
                orderedExtraLayers.Add(index);
            }
            foreach (int index in extraLayers.Keys.ToArray())
                if (!retained.Contains(index))
                {
                    extraLayers[index].clearPreviewCache();
                    extraLayers.Remove(index);
                }
            if (gpuDensityPreviewActive || foodPreview != null || obstaclePreview != null
                || orderedExtraLayers.Any(index => extraLayers[index].gpuDensityPreviewActive
                    || extraLayers[index].foodPreview != null || extraLayers[index].obstaclePreview != null))
                NucleiGpuDisplayManager.SetVoxelDensityPreview(this);
            else
                NucleiGpuDisplayManager.DisableVoxelDensityPreview(InstanceGuid);
        }

        void ProcessLayer(VoxelField field, int index, double inputMin, double inputMax,
            Color inputColour, bool automaticDomain)
        {
            voxel = field;
            valueIndex = index;
            min = inputMin;
            max = inputMax;
            automaticPreviewDomain = automaticDomain;
            normalizeInputDomain();
            colour = inputColour;
            initializeGlobalVoxelColors();
            initializeCustomColour();

            if (tryUseGpuDensityPreview())
            {
                return;
            }

            disableGpuDensityPreview();

            if (voxel != null && !this.Hidden)
            {
                EnsureCpuDynamicPreviewState(voxel, valueIndex);

                //determine voxel settings
                int resX = voxel.ResX;
                int resY = voxel.ResY;
                int resZ = voxel.ResZ;

                //determine voxelSize
                voxelSize = voxel.VoxelSize;
                planarBackgroundPolygon = VoxelPlanarPreviewGeometry.CreateBackgroundPolygon(resX, resY, resZ, voxelSize);

                //determine whether 3D or 2D 
                planarXY = false;
                planarXZ = false;
                planarYZ = false;
                tridimensional = true;

                if (resX == 1)
                {
                    planarXY = false;
                    planarXZ = false;
                    planarYZ = true;
                    tridimensional = false;
                }
                if (resY == 1)
                {
                    planarXY = false;
                    planarXZ = true;
                    planarYZ = false;
                    tridimensional = false;
                }
                if (resZ == 1)
                {
                    planarXY = true;
                    planarXZ = false;
                    planarYZ = false;
                    tridimensional = false;
                }

                if (resX > 1 && resY > 1 && resZ > 1)
                {
                    tridimensional = true;
                    planarXY = false;
                    planarXZ = false;
                    planarYZ = false;
                }
                else
                {
                    tridimensional = false;
                }

                // Place blocked cells ahead of pheromone planes (1/3 voxel)
                // and behind Food (2/5 voxel), including with depth testing.
                updateObstaclePreview(tridimensional ? 0 : voxelSize * 0.375);
                updateFoodPreview(previewPlanarOffset(), false);

                if (tryReuseStaticPreviewCache(resX, resY, resZ))
                {
                    return;
                }

                if (!VoxelPreviewField.IsStatic(valueIndex))
                {
                    invalidateStaticPreviewCache();
                }

                VoxelGridData previewData = voxel.Data;
                if (!tridimensional && buildPlanarPreviewTexture(previewData))
                {
                    clearPointCloudOnly();
                    updateClippingBox();
                    rememberStaticPreviewCache(resX, resY, resZ);
                    return;
                }

                buildSampledPointCloud(previewData, resX, resY, resZ);
                updateClippingBox();
                rememberStaticPreviewCache(resX, resY, resZ);
            }
            else
            {
                clearPreviewCache();
            }
        }

        internal static void EnsureCpuDynamicPreviewState(VoxelField field, int previewValueIndex)
        {
            if (field != null && VoxelPreviewField.IsDynamicDensity(previewValueIndex))
            {
                field.EnsureDynamicStateCurrent();
            }
        }

        public override void DrawViewportMeshes(IGH_PreviewArgs args)
        {
            base.DrawViewportMeshes(args);

            if (Hidden || Locked) return;
            DrawOneViewportMeshes(args);
            foreach (int index in orderedExtraLayers)
                extraLayers[index].DrawOneViewportMeshes(args);
        }

        void DrawOneViewportMeshes(IGH_PreviewArgs args)
        {

            if (gpuDensityPreviewActive) return;

            bool hasPlanarTexture = planarPreviewTexture != null;
            bool hasPointCloud = voxelPointCloud != null && voxelPointCloud.Count > 0;
            if (!hasPlanarTexture && !hasPointCloud && obstaclePreview == null && foodPreview == null) return;

            //draw background polygon
            // The planar texture already fills missing cells with black. Drawing a
            // second coplanar background can hide the standalone maxDensity map.
            if (!tridimensional && !isInternalLayer && !hasPlanarTexture)
            {
                args.Display.DrawPolygon(planarBackgroundPolygon, Color.Black, true);
            }

            if (hasPlanarTexture)
            {
                planarPreviewTexture.Draw(args.Display);
            }
            else if (!tridimensional && stablePointBuckets != null && stablePointBuckets.Count > 0)
            {
                drawStablePlanarPreview(args);
            }
            else if (hasPointCloud)
            {
                args.Display.DrawPointCloud(voxelPointCloud, 3);
            }

            if (tridimensional) DrawObstaclePreview(args.Display);
        }

        internal void DrawFoodPreview(Rhino.Display.DisplayPipeline display)
        {
            if (Hidden || Locked || !VoxelPreviewField.HasFoodOverlay(CurrentValueIndex())) return;
            foodPreview?.Draw(display);
        }

        void updateFoodPreview(double planarOffset, bool gpuPreview)
        {
            if (voxel == null || Hidden || Locked || gpuPreview || !VoxelPreviewField.HasFoodOverlay(valueIndex))
            {
                clearFoodPreview();
                return;
            }

            VoxelGridData data = voxel.Data;
            // GPU ant food stays live in the shared atlas. Only immutable slime
            // sources need CPU geometry, so this path never triggers readback.
            if (gpuPreview && foodPreviewStatic && ReferenceEquals(foodPreviewData, data)
                && ReferenceEquals(foodPreviewSources, data.Food) && foodPreviewPlanarOffset == planarOffset) return;
            clearFoodPreview();
            foodPreview = new VoxelFoodPreview(data, planarOffset, index => gpuPreview
                ? data.Food.Get(index)
                : Math.Max(data.Food.Get(index), voxel.GetScalarValue(VoxelPreviewField.AntFood, index)));
            foodPreviewStatic = gpuPreview;
            foodPreviewData = data;
            foodPreviewSources = data.Food;
            foodPreviewPlanarOffset = planarOffset;
            // CPU fallback food also joins the final foreground pass, after
            // every voxel component and particle conduit has drawn its field.
            if (!isInternalLayer) NucleiGpuDisplayManager.SetVoxelDensityPreview(this);
        }

        void clearFoodPreview()
        {
            if (!gpuDensityPreviewActive)
                NucleiGpuDisplayManager.DisableVoxelDensityPreview(InstanceGuid);
            foodPreview?.Dispose();
            foodPreview = null;
            foodPreviewData = null;
            foodPreviewSources = null;
            foodPreviewStatic = false;
        }

        internal void DrawObstaclePreview(Rhino.Display.DisplayPipeline display)
        {
            if (Hidden || Locked || !VoxelPreviewField.HasObstacleOverlay(CurrentValueIndex())) return;
            obstaclePreview?.Draw(display);
        }

        internal void DrawPlanarObstaclePreview(Rhino.Display.DisplayPipeline display)
        {
            if (!tridimensional) DrawObstaclePreview(display);
        }

        void updateObstaclePreview(double planarOffset)
        {
            if (voxel == null || Hidden || Locked || !VoxelPreviewField.HasObstacleOverlay(valueIndex)
                || gpuDensityPreviewActive && voxel.ResX > 1 && voxel.ResY > 1 && voxel.ResZ > 1)
            {
                clearObstaclePreview();
                return;
            }

            // Authored obstacle data is independent of the live density buffers.
            // Reuse geometry while the simulation advances; no GPU readback is needed.
            VoxelGridData data = voxel.Data;
            if (ReferenceEquals(obstaclePreviewData, data)
                && ReferenceEquals(obstaclePreviewMaximumDensity, data.MaximumDensity)
                && obstaclePreviewPlanarOffset == planarOffset) return;

            clearObstaclePreview();
            obstaclePreview = new VoxelObstaclePreview(data, planarOffset);
            obstaclePreviewData = data;
            obstaclePreviewMaximumDensity = data.MaximumDensity;
            obstaclePreviewPlanarOffset = planarOffset;
        }

        void clearObstaclePreview()
        {
            obstaclePreview?.Dispose();
            obstaclePreview = null;
            obstaclePreviewData = null;
            obstaclePreviewMaximumDensity = null;
        }

        public override BoundingBox ClippingBox
        {
            get
            {
                if (gpuDensityPreviewActive && gpuDensityClippingBox.IsValid)
                {
                    return gpuDensityClippingBox;
                }

                return clippingBox;
            }
        }

        public override void RemovedFromDocument(GH_Document document)
        {
            document.SolutionStart -= PrepareValueLists;
            ObjectChanged -= previewObjectChanged;
            NucleiGpuDisplayManager.DisableVoxelDensityPreview(InstanceGuid);
            clearPreviewCache();
            base.RemovedFromDocument(document);
        }

        public override void AddedToDocument(GH_Document document)
        {
            base.AddedToDocument(document);
            document.SolutionStart -= PrepareValueLists;
            document.SolutionStart += PrepareValueLists;
            ObjectChanged -= previewObjectChanged;
            ObjectChanged += previewObjectChanged;
        }

        public override void DocumentContextChanged(GH_Document document, GH_DocumentContext context)
        {
            if (context == GH_DocumentContext.Close) clearPreviewCache();
            base.DocumentContextChanged(document, context);
        }

        void PrepareValueLists(object sender, GH_SolutionEventArgs args)
        {
            // Input validation can skip SolveInstance on a newly placed component.
            // Wait until the first solution so saved/pasted wires are already restored.
            if (Params.Input[1].SourceCount != 0 || OnPingDocument() == null || Attributes == null) return;
            var list = new Grasshopper.Kernel.Special.GH_ValueList
            { ListMode = Grasshopper.Kernel.Special.GH_ValueListMode.CheckList };
            list.CreateAttributes();
            list.Attributes.Pivot = new PointF(Attributes.Pivot.X - 250, Attributes.Pivot.Y - 31);
            list.ListItems.Clear();
            list.ListItems.AddRange(VoxelTypeChoices.CreatePreview());
            VoxelTypeChoices.SelectStoredValue(this, 1, list);
            OnPingDocument().AddObject(list, false);
            Params.Input[1].AddSource(list);
        }

        void previewObjectChanged(IGH_DocumentObject sender, GH_ObjectChangedEventArgs e)
        {
            if (e == null || e.Type != GH_ObjectEventType.Preview) return;

            if (Hidden || Locked)
            {
                disableGpuDensityPreview();
                return;
            }

            GH_Document document = OnPingDocument();
            if (document != null)
            {
                document.ScheduleSolution(1, _ => ExpireSolution(false));
            }
        }

        internal bool WantsGpuDensityPreview
        {
            get { return WantsGpuDynamicDensityPreview; }
        }

        internal bool WantsGpuDynamicDensityPreview
        {
            get { return Rhino.RhinoApp.ExeVersion >= 9 && !Hidden && !Locked && VoxelPreviewField.HasGpuDensityTexture(CurrentValueIndex()); }
        }

        internal int GpuDensityPreviewScale
        {
            get { return safeGpuDensityPreviewScale(); }
        }

        internal bool WantsGpuVoxelPreview
        {
            get
            {
                return WantsGpuDynamicDensityPreview
                    || (Rhino.RhinoApp.ExeVersion >= 9 && !Hidden && !Locked
                        && voxel != null && voxel.ResX > 1 && voxel.ResY > 1 && voxel.ResZ > 1
                        && VoxelPreviewField.IsStatic(CurrentValueIndex()));
            }
        }

        internal bool WantsSolverVoxelOutput
        {
            get
            {
                int currentValueIndex = CurrentValueIndex();
                return !Hidden
                    && !Locked
                    && ((!WantsGpuVoxelPreview && VoxelPreviewField.IsDynamicDensity(currentValueIndex))
                        || orderedExtraLayers.Any(index => extraLayers[index].WantsSolverVoxelOutput));
            }
        }

        internal GpuDensityFieldPreviewFrame GetGpuDensityFieldPreviewFrame()
        {
            if (!gpuDensityPreviewActive || !WantsGpuVoxelPreview) return null;

            int currentValueIndex = CurrentValueIndex();
            GpuDensityFieldPreviewFrame frame = getVoxelPreviewFrame(currentValueIndex, out SolverGPU solver);
            if (frame == null || !frame.IsValid)
            {
                return null;
            }

            applyGpuPreviewStyle(frame, currentValueIndex);
            updateGpuPreviewResolution(frame);
            gpuDensitySolver = solver;
            gpuDensityClippingBox = frame.ClippingBox;
            return frame;
        }

        internal IEnumerable<Preview_Voxel> DisplayLayers()
        {
            yield return this;
            foreach (int index in orderedExtraLayers)
                yield return extraLayers[index];
        }

        internal void RecordGpuDensityFieldPreviewDrawTiming(long drawTicks)
        {
            if (gpuDensitySolver != null)
            {
                gpuDensitySolver.RecordDensityFieldPreviewDrawTiming(drawTicks);
            }
        }

        bool tryUseGpuDensityPreview()
        {
            if (voxel == null || !WantsGpuVoxelPreview) return false;

            int currentValueIndex = CurrentValueIndex();
            GpuDensityFieldPreviewFrame frame = getVoxelPreviewFrame(currentValueIndex, out SolverGPU solver);
            if (frame == null || !frame.IsValid)
            {
                return false;
            }

            applyGpuPreviewStyle(frame, currentValueIndex);
            clearPointCloudPreview();
            gpuDensitySolver = solver;
            gpuDensityPreviewActive = true;
            gpuDensityClippingBox = frame.ClippingBox;
            updateObstaclePreview(0);
            updateFoodPreview(0, true);
            updateGpuPreviewResolution(frame);
            if (!isInternalLayer) NucleiGpuDisplayManager.SetVoxelDensityPreview(this);
            return true;
        }

        VoxelVolumePreviewSource authoredVolumeSource;

        GpuDensityFieldPreviewFrame getVoxelPreviewFrame(int index, out SolverGPU solver)
        {
            if (NucleiGpuDisplayManager.TryGetSolverForVoxels(voxel, out solver))
            {
                GpuDensityFieldPreviewFrame live = solver.GetDensityFieldPreviewFrame(index,
                    ValidFloat(min, 0), ValidFloat(max, float.MaxValue), GpuDensityPreviewScale);
                if (live != null && live.IsValid) return live;
            }
            if (authoredVolumeSource == null) authoredVolumeSource = new VoxelVolumePreviewSource();
            return authoredVolumeSource.Get(voxel, index, ValidFloat(min, 0), ValidFloat(max, float.MaxValue));
        }

        void applyGpuPreviewStyle(GpuDensityFieldPreviewFrame frame, int currentValueIndex)
        {
            if (frame == null) return;

            int sourceValueIndex = VoxelPreviewField.SourceField(currentValueIndex);
            bool densityVolume = VoxelPreviewField.HasGpuDensityTexture(sourceValueIndex) && frame.VolumeMode;
            frame.VolumeRendererVersion = densityVolume && frame.HasGradientTexture ? 2 : 1;
            frame.FancyRender = false;
            frame.TransparentBackground = isInternalLayer;
            // The menu quality setting is applied on every draw, including while paused.
            // All volume fields use the half-resolution preview path.
            frame.UseNewRenderer = frame.VolumeMode;
            frame.ValueIndex = sourceValueIndex;
            frame.MinimumThreshold = ValidFloat(min, 0);
            frame.MaximumThreshold = ValidFloat(max, float.MaxValue);
            if (frame.MaximumThreshold < frame.MinimumThreshold)
            {
                float temp = frame.MinimumThreshold;
                frame.MinimumThreshold = frame.MaximumThreshold;
                frame.MaximumThreshold = temp;
            }

            bool useCustomColor = !VoxelPreviewField.IsCombinedDynamicDensity(currentValueIndex)
                && (colour.R != 0 || colour.G != 0 || colour.B != 0);
            frame.UseCustomColor = useCustomColor;
            frame.ColorR = colour.R / 255.0f;
            frame.ColorG = colour.G / 255.0f;
            frame.ColorB = colour.B / 255.0f;
            frame.ColorA = colour.A > 0 ? colour.A / 255.0f : 1.0f;
            frame.VolumeOpacity = PreviewVolumeOpacity;
            frame.VolumeContrast = PreviewVolumeContrast
                * (frame.VolumeMode && VoxelPreviewField.IsStatic(sourceValueIndex) ? frame.PreviewScale : 1.0f);
            frame.VolumeSampleCount = PreviewVolumeSampleCount;
            frame.PreviewScale = frame.VolumeContrast;
        }

        protected virtual float PreviewVolumeOpacity
        {
            get { return 0.8f; }
        }

        protected virtual float PreviewVolumeContrast
        {
            get { return 1.5f; }
        }

        protected virtual int PreviewVolumeSampleCount
        {
            get { return StandardVolumeSamples; }
        }

        static float ValidFloat(double value, float fallback)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return fallback;
            if (value > float.MaxValue) return float.MaxValue;
            if (value < -float.MaxValue) return -float.MaxValue;
            return (float)value;
        }

        const int HighResolutionDensityPreviewScale = 10;
        const int MaxSharedPreviewTextureDimension = 16384;
        const long MaxHighResolutionDensityPreviewPixels = 33554432;

        int safeGpuDensityPreviewScale()
        {
            if (voxel == null)
            {
                return 1;
            }

            int width;
            int height;
            if (!tryGetPlanarDensityPreviewBaseSize(out width, out height))
            {
                return 1;
            }

            long basePixels = (long)width * height;
            if (basePixels <= 0)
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

        bool tryGetPlanarDensityPreviewBaseSize(out int width, out int height)
        {
            width = 0;
            height = 0;
            if (voxel == null)
            {
                return false;
            }

            int x = voxel.ResX;
            int y = voxel.ResY;
            int z = voxel.ResZ;
            if (x <= 0 || y <= 0 || z <= 0)
            {
                return false;
            }

            if (x > 1 && y > 1 && z == 1)
            {
                width = x;
                height = y;
                return true;
            }

            if (x > 1 && y == 1 && z > 1)
            {
                width = x;
                height = z;
                return true;
            }

            if (x == 1 && y > 1 && z > 1)
            {
                width = y;
                height = z;
                return true;
            }

            return false;
        }

        void disableGpuDensityPreview()
        {
            // The foreground registry can also contain CPU food overlays.
            NucleiGpuDisplayManager.DisableVoxelDensityPreview(InstanceGuid);

            gpuDensityPreviewActive = false;
            gpuDensitySolver = null;
            gpuDensityClippingBox = BoundingBox.Empty;
        }

        int CurrentValueIndex()
        {
            return valueIndex;
        }

        int CurrentIntegerInputValue(int inputIndex, int fallback)
        {
            try
            {
                if (Params != null && Params.Input != null && Params.Input.Count > inputIndex && Params.Input[inputIndex].VolatileData != null)
                {
                    foreach (object item in Params.Input[inputIndex].VolatileData.AllData(true))
                    {
                        GH_Integer integer = item as GH_Integer;
                        if (integer != null)
                        {
                            return integer.Value;
                        }

                        int parsed;
                        if (item != null && int.TryParse(item.ToString(), out parsed))
                        {
                            return parsed;
                        }

                        break;
                    }
                }
            }
            catch
            {
            }

            return fallback;
        }

        void ensureCombinedPreviewChoices()
        {
            if (Params == null || Params.Input == null || Params.Input.Count < 2 || Params.Input[1].SourceCount != 1)
            {
                return;
            }

            Grasshopper.Kernel.Special.GH_ValueList valueList = Params.Input[1].Sources[0] as Grasshopper.Kernel.Special.GH_ValueList;
            if (valueList == null)
            {
                return;
            }

            valueList.ListMode = Grasshopper.Kernel.Special.GH_ValueListMode.CheckList;
            bool chooseSlime = valueList.ListItems.Any(item => (item.Expression == "11" || item.Expression == "12") && item.Selected);
            bool chooseAnt = valueList.ListItems.Any(item => (item.Expression == "10" || item.Expression == "11") && item.Selected);
            foreach (var item in valueList.ListItems)
            {
                if (item.Expression == "7" && chooseSlime) item.Selected = true;
                if ((item.Expression == "8" || item.Expression == "9") && chooseAnt) item.Selected = true;
            }
            valueList.ListItems.RemoveAll(item => item.Expression == "10" || item.Expression == "11" || item.Expression == "12");
        }

        void updateClippingBox()
        {
            clippingBox = BoundingBox.Empty;
            if (voxel != null)
            {
                double size = voxel.VoxelSize > 0 ? voxel.VoxelSize : voxelSize;
                clippingBox = new BoundingBox(
                    new Point3d(0, 0, 0),
                    new Point3d(voxel.ResX * size, voxel.ResY * size, voxel.ResZ * size));
                clippingBox.Inflate(Math.Max(size * 2, 1.0));
                return;
            }

            if (voxelPoints == null || voxelPoints.Count == 0) return;

            clippingBox = new BoundingBox(voxelPoints);
            clippingBox.Inflate(Math.Max(Globals.voxelSize, 1.0));
        }

        void clearPreviewCache()
        {
            authoredVolumeSource?.Dispose();
            authoredVolumeSource = null;
            foreach (Preview_Voxel layer in extraLayers.Values) layer.clearPreviewCache();
            extraLayers.Clear();
            orderedExtraLayers.Clear();
            voxel = null;
            clearObstaclePreview();
            clearPointCloudPreview();
            clearFoodPreview();
            disableGpuDensityPreview();
            invalidateStaticPreviewCache();
        }

        void clearPointCloudPreview()
        {
            voxelPoints = null;
            voxelValues = null;
            voxelPointCloud = null;
            stablePointBuckets = null;
            clearPlanarPreviewTexture();
            clippingBox = BoundingBox.Empty;
            invalidateStaticPreviewCache();
        }

        void clearPointCloudOnly()
        {
            voxelPoints = null;
            voxelValues = null;
            voxelPointCloud = null;
            stablePointBuckets = null;
        }

        bool tryReuseStaticPreviewCache(int resX, int resY, int resZ)
        {
            if (!staticPreviewCacheValid || !VoxelPreviewField.IsStatic(valueIndex))
            {
                return false;
            }

            if (!ReferenceEquals(staticPreviewCacheField, voxel))
            {
                return false;
            }

            VoxelGridData currentData = voxel.Data;
            if (!ReferenceEquals(staticPreviewCacheData, currentData))
            {
                return false;
            }

            if (staticPreviewCacheResX != resX
                || staticPreviewCacheResY != resY
                || staticPreviewCacheResZ != resZ
                || staticPreviewCacheValueIndex != valueIndex
                || staticPreviewCacheAutomaticDomain != automaticPreviewDomain
                || Math.Abs(staticPreviewCacheMin - min) > 1e-12
                || Math.Abs(staticPreviewCacheMax - max) > 1e-12
                || Math.Abs(staticPreviewCacheVoxelSize - voxelSize) > 1e-12
                || staticPreviewCacheColourArgb != colour.ToArgb())
            {
                return false;
            }

            if (!tridimensional && planarPreviewTexture == null) return false;

            if (staticPreviewCachePointCount > 0 && (voxelPointCloud == null || voxelPointCloud.Count != staticPreviewCachePointCount))
            {
                return false;
            }

            currentPreviewDomain = staticPreviewCachePreviewDomain;
            updatePreviewDomainMessage();
            return true;
        }

        void rememberStaticPreviewCache(int resX, int resY, int resZ)
        {
            if (!VoxelPreviewField.IsStatic(valueIndex))
            {
                invalidateStaticPreviewCache();
                return;
            }

            VoxelGridData currentData = voxel.Data;

            staticPreviewCacheValid = true;
            staticPreviewCacheField = voxel;
            staticPreviewCacheData = currentData;
            staticPreviewCacheResX = resX;
            staticPreviewCacheResY = resY;
            staticPreviewCacheResZ = resZ;
            staticPreviewCacheValueIndex = valueIndex;
            staticPreviewCacheAutomaticDomain = automaticPreviewDomain;
            staticPreviewCacheMin = min;
            staticPreviewCacheMax = max;
            staticPreviewCacheVoxelSize = voxelSize;
            staticPreviewCacheColourArgb = colour.ToArgb();
            staticPreviewCachePreviewDomain = currentPreviewDomain;
            staticPreviewCachePointCount = voxelPointCloud != null ? voxelPointCloud.Count : 0;
        }

        void invalidateStaticPreviewCache()
        {
            staticPreviewCacheValid = false;
            staticPreviewCacheField = null;
            staticPreviewCacheData = null;
            staticPreviewCachePointCount = 0;
        }

        // Planar previews use full-resolution textures; only 3D point clouds are sampled.
        const int MaxPointCloudPreviewSamples = 300000;

        bool buildPlanarPreviewTexture(VoxelGridData previewData)
        {
            clearPlanarPreviewTexture();
            stablePointBuckets = null;
            if (voxel == null || tridimensional) return false;
            int width = planarYZ ? voxel.ResY : voxel.ResX;
            int height = planarXY ? voxel.ResY : voxel.ResZ;
            if (width < 1 || height < 1) return false;

            minExistingVoxelValue = double.PositiveInfinity;
            maxExistingVoxelValue = double.NegativeInfinity;
            // Automatic colour ranges must include every voxel, including fine extrema
            // that the old subsampled mesh could miss.
            for (int u = 0; u < width; u++)
            for (int v = 0; v < height; v++)
            {
                int x, y, z;
                planarCoordinates(u, v, out x, out y, out z);
                double value;
                if (!tryGetPreviewValueAt(previewData, x, y, z, out value)) continue;
                minExistingVoxelValue = Math.Min(minExistingVoxelValue, value);
                maxExistingVoxelValue = Math.Max(maxExistingVoxelValue, value);
            }
            applyPreviewDomainFromSamples();
            planarPreviewTexture = new PlanarVoxelTexture(width, height, (u, v) =>
            {
                int x, y, z;
                planarCoordinates(u, v, out x, out y, out z);
                double value;
                return tryGetPreviewValueAt(previewData, x, y, z, out value) ? retrieveVoxelColor(value) : Color.Black;
            }, (u, v) =>
            {
                double offset = previewPlanarOffset();
                if (planarXY) return new Point3d(u * voxelSize, v * voxelSize, offset);
                if (planarXZ) return new Point3d(u * voxelSize, offset, v * voxelSize);
                return new Point3d(offset, u * voxelSize, v * voxelSize);
            });
            setPlanarPreviewResolution(width, height);
            return true;
        }

        void clearPlanarPreviewTexture()
        {
            planarPreviewTexture?.Dispose();
            planarPreviewTexture = null;
            setPlanarPreviewResolution(0, 0);
        }

        void buildSampledPointCloud(VoxelGridData previewData, int resX, int resY, int resZ)
        {
            clearPlanarPreviewTexture();
            stablePointBuckets = null;
            List<VoxelPreviewSample> samples = new List<VoxelPreviewSample>();
            minExistingVoxelValue = double.PositiveInfinity;
            maxExistingVoxelValue = double.NegativeInfinity;

            int step = previewSampleStep(resX, resY, resZ, MaxPointCloudPreviewSamples);
            for (int x = 0; x < resX; x += step)
            {
                for (int y = 0; y < resY; y += step)
                {
                    for (int z = 0; z < resZ; z += step)
                    {
                        double value;
                        if (!tryGetPreviewValueAt(previewData, x, y, z, out value))
                        {
                            continue;
                        }

                        Point3d point = previewPointAt(previewData, x, y, z);
                        samples.Add(new VoxelPreviewSample(point, value));
                        if (value < minExistingVoxelValue) minExistingVoxelValue = value;
                        if (value > maxExistingVoxelValue) maxExistingVoxelValue = value;
                    }
                }
            }

            applyPreviewDomainFromSamples();

            voxelPoints = new List<Point3d>(samples.Count);
            voxelValues = new List<double>(samples.Count);
            voxelPointCloud = new PointCloud();
            for (int i = 0; i < samples.Count; i++)
            {
                VoxelPreviewSample sample = samples[i];
                Color sampleColor = retrieveVoxelColor(sample.Value);
                voxelPoints.Add(sample.Point);
                voxelValues.Add(sample.Value);
                voxelPointCloud.Add(sample.Point, sampleColor);
            }

            if (!tridimensional)
            {
                int uCount = planarYZ ? resY : resX;
                int vCount = planarXY ? resY : resZ;
                setPlanarPreviewResolution((uCount - 1) / step + 1, (vCount - 1) / step + 1);
            }
        }

        void applyPreviewDomainFromSamples()
        {
            if (double.IsPositiveInfinity(minExistingVoxelValue) || double.IsNegativeInfinity(maxExistingVoxelValue))
            {
                if (automaticPreviewDomain)
                {
                    minExistingVoxelValue = 0;
                    maxExistingVoxelValue = 1;
                }
                else
                {
                    minExistingVoxelValue = min;
                    maxExistingVoxelValue = max;
                }
            }

            if (automaticPreviewDomain)
            {
                currentPreviewDomain = new Interval(minExistingVoxelValue, maxExistingVoxelValue);
            }

            updatePreviewDomainMessage();
        }

        static int previewSampleStep(int resX, int resY, int resZ, int maxSamples)
        {
            long count = (long)Math.Max(1, resX) * Math.Max(1, resY) * Math.Max(1, resZ);
            if (count <= maxSamples) return 1;

            int step = 1;
            while (sampledCount(resX, resY, resZ, step) > maxSamples)
            {
                step++;
            }

            return step;
        }

        static long sampledCount(int resX, int resY, int resZ, int step)
        {
            return ((resX + step - 1L) / step)
                * ((resY + step - 1L) / step)
                * ((resZ + step - 1L) / step);
        }

        void planarCoordinates(int u, int v, out int x, out int y, out int z)
        {
            if (planarXY)
            {
                x = u;
                y = v;
                z = 0;
                return;
            }

            if (planarXZ)
            {
                x = u;
                y = 0;
                z = v;
                return;
            }

            x = 0;
            y = u;
            z = v;
        }

        Point3d previewPointAt(VoxelGridData previewData, int x, int y, int z)
        {
            Point3d loc = previewData != null
                ? previewData.CenterPoint(previewData.FlatIndex(x, y, z))
                : fallbackPoint(x, y, z);

            double offset = previewPlanarOffset();
            if (planarXY) loc.Z = offset;
            if (planarXZ) loc.Y = offset;
            if (planarYZ) loc.X = offset;
            return loc;
        }

        Point3d fallbackPoint(int x, int y, int z)
        {
            double size = voxelSize > 0 ? voxelSize : 1.0;
            return new Point3d(x * size + size / 2, y * size + size / 2, z * size + size / 2);
        }

        double previewPlanarOffset()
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

        bool tryGetPreviewValueAt(VoxelGridData previewData, int x, int y, int z, out double value)
        {
            value = 0;
            int flatIndex = -1;
            if (previewData != null)
            {
                flatIndex = previewData.FlatIndex(x, y, z);
                if (!previewData.IsActive(flatIndex)) return false;
            }

            switch (valueIndex)
            {
                case 0:
                    value = previewData != null ? previewData.MinimumDensity.Get(flatIndex) : -1;
                    if (value < 0) return false;
                    break;
                case 1:
                    value = previewData != null ? previewData.MaximumDensity.Get(flatIndex) : -1;
                    if (value < 0) return false;
                    break;
                case 2:
                    value = previewData != null ? previewData.Speed.Get(flatIndex) : -1;
                    if (value < 0) return false;
                    break;
                case 3:
                    value = previewData != null ? previewData.SensorDistance.Get(flatIndex) : -1;
                    if (value < 0) return false;
                    break;
                case 4:
                    value = previewData != null ? previewData.SensorAngle.Get(flatIndex) : -1;
                    if (value < 0) return false;
                    break;
                case 5:
                    value = previewData != null ? previewData.RotationAngle.Get(flatIndex) : -1;
                    if (value < 0) return false;
                    break;
                case 6:
                    value = voxel != null ? voxel.GetScalarValue(VoxelPreviewField.Food, flatIndex) : previewData != null ? previewData.Food.Get(flatIndex) : -1;
                    if (value < 0) return false;
                    break;
                case VoxelPreviewField.AntFood:
                    value = voxel != null ? voxel.GetScalarValue(VoxelPreviewField.AntFood, flatIndex) : previewData != null ? previewData.AntFood.Get(flatIndex) : -1;
                    if (value < 0) return false;
                    break;
                case 7:
                    value = voxel != null ? voxel.GetScalarValue(VoxelPreviewField.SlimeChemoattractants, flatIndex) : previewData != null ? previewData.Density.Get(flatIndex) : 0;
                    if (value <= 0.01) return false;
                    break;
                case 8:
                    if (voxel == null) return false;
                    value = voxel.GetScalarValue(VoxelPreviewField.AntFoodPheromones, flatIndex);
                    if (value <= 0.01) return false;
                    break;
                case 9:
                    if (voxel == null) return false;
                    value = voxel.GetScalarValue(VoxelPreviewField.AntBasePheromones, flatIndex);
                    if (value <= 0.01) return false;
                    break;
                default:
                    return false;
            }

            return min <= value && value <= max;
        }

        void addStablePoint(Point3d point, Color color)
        {
            int argb = color.ToArgb();
            for (int i = 0; i < stablePointBuckets.Count; i++)
            {
                if (stablePointBuckets[i].Argb == argb)
                {
                    stablePointBuckets[i].Points.Add(point);
                    return;
                }
            }

            StablePointBucket bucket = new StablePointBucket(color);
            bucket.Points.Add(point);
            stablePointBuckets.Add(bucket);
        }

        void drawStablePlanarPreview(IGH_PreviewArgs args)
        {
            for (int i = 0; i < stablePointBuckets.Count; i++)
            {
                StablePointBucket bucket = stablePointBuckets[i];
                if (bucket.Points.Count == 0) continue;

                args.Display.DrawPoints(
                    bucket.Points,
                    Rhino.Display.PointStyle.Simple,
                    bucket.Color,
                    bucket.Color,
                    3.0f,
                    0.0f,
                    0.0f,
                    0.0f,
                    false,
                    false);
            }
        }


        //-------------------------------------------------------------------

        //inputs
        VoxelField voxel;

        double voxelSize = 1;

        bool planarXY = false;
        bool planarXZ = false;
        bool planarYZ = false;
        bool tridimensional = true;
        Point3d[] planarBackgroundPolygon = new Point3d[0];

        int valueIndex;
        const int LegacyRendererInputIndex = 5;
        //bool display = false;
        double min, max;

        Color colour;
        const int StandardVolumeSamples = 128;

        public override bool Read(GH_IReader reader)
        {
            // Legacy quality flags are ignored so old definitions use the current preview.
            if (hasLegacyRendererInput(reader))
            {
                // Read six-input archives against their original schema, then retire
                // only the selector and its wire. Never remap inputs 0-4 or delete
                // its source value list, which may be shared or user-customized.
                Params.RegisterInputParam(new Grasshopper.Kernel.Parameters.Param_Integer
                {
                    Name = "Renderer", NickName = "renderer", Optional = true,
                    Access = GH_ParamAccess.item
                }, LegacyRendererInputIndex);
                try
                {
                    return base.Read(reader);
                }
                finally
                {
                    if (Params.Input.Count > LegacyRendererInputIndex)
                        Params.UnregisterInputParameter(Params.Input[LegacyRendererInputIndex], true);
                    Params.OnParametersChanged();
                }
            }

            return base.Read(reader);
        }

        static bool hasLegacyRendererInput(GH_IReader reader)
        {
            if (!reader.ChunkExists("param_input", LegacyRendererInputIndex)
                || reader.ChunkExists("param_input", LegacyRendererInputIndex + 1)) return false;

            GH_IReader renderer = reader.FindChunk("param_input", LegacyRendererInputIndex);
            string name = string.Empty;
            return renderer != null && renderer.TryGetString("Name", ref name)
                && string.Equals(name, "Renderer", StringComparison.Ordinal);
        }

        bool automaticPreviewDomain = true;
        Interval currentPreviewDomain = new Interval(0, 1);
        double minExistingVoxelValue = 0;
        double maxExistingVoxelValue = 1;

        List<Color> voxelColorList;

        List<Point3d> voxelPoints;
        List<double> voxelValues;

        PointCloud voxelPointCloud;
        List<StablePointBucket> stablePointBuckets;
        PlanarVoxelTexture planarPreviewTexture;
        VoxelObstaclePreview obstaclePreview;
        VoxelFoodPreview foodPreview;
        VoxelGridData foodPreviewData;
        VoxelScalarMap foodPreviewSources;
        double foodPreviewPlanarOffset;
        bool foodPreviewStatic;
        VoxelGridData obstaclePreviewData;
        VoxelScalarMap obstaclePreviewMaximumDensity;
        double obstaclePreviewPlanarOffset;
        int planarPreviewWidth;
        int planarPreviewHeight;
        BoundingBox clippingBox = BoundingBox.Empty;
        bool gpuDensityPreviewActive = false;
        readonly Dictionary<int, Preview_Voxel> extraLayers = new Dictionary<int, Preview_Voxel>();
        readonly List<int> orderedExtraLayers = new List<int>();
        readonly bool isInternalLayer;
        SolverGPU gpuDensitySolver;
        BoundingBox gpuDensityClippingBox = BoundingBox.Empty;
        bool staticPreviewCacheValid;
        VoxelField staticPreviewCacheField;
        VoxelGridData staticPreviewCacheData;
        int staticPreviewCacheResX;
        int staticPreviewCacheResY;
        int staticPreviewCacheResZ;
        int staticPreviewCacheValueIndex;
        bool staticPreviewCacheAutomaticDomain;
        double staticPreviewCacheMin;
        double staticPreviewCacheMax;
        double staticPreviewCacheVoxelSize;
        int staticPreviewCacheColourArgb;
        Interval staticPreviewCachePreviewDomain = new Interval(0, 1);
        int staticPreviewCachePointCount;

        struct VoxelPreviewSample
        {
            public VoxelPreviewSample(Point3d point, double value)
            {
                Point = point;
                Value = value;
            }

            public Point3d Point;
            public double Value;
        }

        class StablePointBucket
        {
            public StablePointBucket(Color color)
            {
                Color = color;
                Argb = color.ToArgb();
                Points = new List<Point3d>();
            }

            public Color Color;
            public int Argb;
            public List<Point3d> Points;
        }

        //-------------------------------------------------------------------

        void initializeCustomColour()
        {
            if (colour.R != 0 || colour.G != 0 || colour.B != 0)
            {
                voxelColorList = VoxelPreviewPalette.CreateValuePalette(colour);
            }
        }

        //-------------------------------------------------------------------

        Color retrieveVoxelColor(double d)
        {
            Color voxelColor = Color.Black;

            int index = previewValueToColorIndex(d);

            if (colour.R == 0 && colour.G == 0 && colour.B == 0)
            {
                if (valueIndex < 7 || valueIndex == VoxelPreviewField.AntFood)
                {
                    voxelColor = Globals.voxelColorList_White[index];
                }

                if (valueIndex == 7)
                {
                    voxelColor = Globals.voxelColorList_chemoAttractants[index];
                }

                if (valueIndex == 8)
                {
                    voxelColor = Globals.voxelColorList_antFoodPheromones[index];
                }

                if (valueIndex == 9)
                {
                    voxelColor = Globals.voxelColorList_antBasePheromones[index];
                }
            } else
            {
                voxelColor = voxelColorList[index];
            }

            //in case max density is blocked
            if (valueIndex == 1)
            {
                if (d < VoxelOccupancy.BlockedMaxDensityThreshold)
                {
                    voxelColor = System.Drawing.Color.FromArgb(255, 29, 19, 53);
                }
            }

            return voxelColor;
        }

        //-------------------------------------------------------------------

        void initializeGlobalVoxelColors()
        {
            VoxelPreviewPalette.EnsureInitialized();
        }

        void normalizeInputDomain()
        {
            if (automaticPreviewDomain)
            {
                min = double.NegativeInfinity;
                max = double.PositiveInfinity;
                currentPreviewDomain = new Interval(0, 1);
                updatePreviewDomainMessage();
                return;
            }

            if (double.IsNaN(min) || double.IsInfinity(min)) min = 0;
            if (double.IsNaN(max) || double.IsInfinity(max)) max = 1;

            if (min > max)
            {
                double temp = min;
                min = max;
                max = temp;
            }

            currentPreviewDomain = new Interval(min, max);
            updatePreviewDomainMessage();
        }

        void updatePreviewDomainMessage()
        {
            Message = formatDomainValue(currentPreviewDomain.T0) + " to " + formatDomainValue(currentPreviewDomain.T1);
        }

        void setPlanarPreviewResolution(int width, int height)
        {
            if (planarPreviewWidth == width && planarPreviewHeight == height) return;
            planarPreviewWidth = width;
            planarPreviewHeight = height;
            updatePreviewDomainMessage();
        }

        void updateGpuPreviewResolution(GpuDensityFieldPreviewFrame frame)
        {
            // Report the rendered texture dimensions, which may differ from the voxel grid.
            bool planar = frame.DomainResX == 1 || frame.DomainResY == 1 || frame.DomainResZ == 1;
            setPlanarPreviewResolution(planar ? frame.Width : 0, planar ? frame.Height : 0);
        }

        static string formatDomainValue(double value)
        {
            if (Math.Abs(value) < 1e-12) value = 0;
            return value.ToString("0.###");
        }

        int previewValueToColorIndex(double value)
        {
            double range = currentPreviewDomain.T1 - currentPreviewDomain.T0;
            double normalized;

            if (range > 1e-12)
            {
                normalized = (value - currentPreviewDomain.T0) / range;
            }
            else
            {
                normalized = value > 0 ? 1.0 : 0.0;
            }

            int index = (int)Math.Round(normalized * 255);
            if (index < 0) return 0;
            if (index > 255) return 255;
            return index;
        }

        //-------------------------------------------------------------------

        /// <summary>
        /// Provides an Icon for the component.
        /// </summary>
        protected override System.Drawing.Bitmap Icon
        {
            get
            {
                //You can add image files to your project resources and access them like this:
                // return Resources.IconForThisComponent;
                return Nuclei4.Properties.Resources.PreviewVoxelDensities;
            }
        }

        /// <summary>
        /// Gets the unique ID for this component. Do not change this ID after release.
        /// </summary>
        public override Guid ComponentGuid
        {
            get { return new Guid("fb2ea9fc-5963-4587-b09b-0422f61174db"); }
        }
    }

}
