using Grasshopper.Kernel;
using Rhino.Geometry;
using Grasshopper.Kernel.Types;
using System;
using System.Buffers;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Threading.Tasks;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using GH_IO.Serialization;
using static Rhino.UI.Fonts;

namespace Nuclei5
{
    public partial class Preview_Voxel : GH_Component
    {
        /// <summary>
        /// Initializes a new instance of the Voxel_Preview class.
        /// </summary>
        public Preview_Voxel()
          : this("Voxel Preview", "Voxel Preview", "Displays voxel values in the Rhino viewport")
        {
        }

        protected Preview_Voxel(string name, string nickname, string description)
          : base(name, nickname, description, "Nuclei5", "Preview")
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
            pManager.AddGenericParameter("Voxels", "voxels", "One or more voxel fields. With no Type wire, multiple Brain fields select their live maps automatically.", GH_ParamAccess.list);
            pManager[0].DataMapping = GH_DataMapping.Flatten;
            //1
            pManager.AddIntegerParameter("Type", "type", "Selected voxel maps. An empty selection uses the defaults.", GH_ParamAccess.list, 0);
            pManager[1].Optional = true;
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
            var inputs = new List<object>();
            DA.GetDataList("Voxels", inputs);
            var fields = new List<VoxelField>();
            var rdStates = new List<RdStateData>();
            foreach (var value in inputs)
            {
                var rd = SlimeAntCanvasData.Get<RdStateData>(value);
                if (rd != null && !rdStates.Any(item => item.SetupId == rd.SetupId && ReferenceEquals(item.Session, rd.Session)))
                    rdStates.Add(rd);
                else if (VoxelFieldAccess.TryResolve(value, Globals.voxelSize, out var field) && !fields.Contains(field))
                    fields.Add(field);
            }
            if (fields.Count == 0 && rdStates.Count == 0) { editableLayers.Clear(); clearPreviewCache(); return; }
            rdStates.Sort((a, b) => a.SetupId.CompareTo(b.SetupId));
            if (Hidden || Locked) return;
            bool rdOnly = fields.Count == 0;
            if (rdStates.Count != 0)
            {
                var rdGrid = rdStates[0].Grid;
                if (rdStates.Any(state => !state.Grid.AlignedWith(rdGrid)) || fields.Any(field =>
                    field.ResX != rdGrid.Nx || field.ResY != rdGrid.Ny || field.ResZ != 1 || field.VoxelSize != rdGrid.CellSize))
                {
                    editableLayers.Clear();
                    clearPreviewCache();
                    AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "The preview fields must share the same planar voxel grid.");
                    return;
                }
                if (rdOnly)
                {
                    if (rdPreviewGrid == null || rdPreviewGrid.ResX != rdGrid.Nx || rdPreviewGrid.ResY != rdGrid.Ny || rdPreviewGrid.VoxelSize != rdGrid.CellSize)
                        rdPreviewGrid = new VoxelField(VoxelGridData.CreateFullDomain(rdGrid.Nx, rdGrid.Ny, 1, rdGrid.CellSize));
                    fields.Add(rdPreviewGrid);
                }
                int tick = rdStates[0].Tick;
                if (rdStates.Any(state => lastRdPublications.TryGetValue(state.SetupId, out var previous)
                    && (previous.Lifetime != state.Session.LifetimeGeneration || state.Tick < previous.Tick)))
                {
                    compositeFrame = null;
                    rdCompositeKey = null;
                    clearPlanarPreviewTexture();
                }
                if (rdStates.Any(state => state.Tick != tick || state.Generation != state.Session.Generation)
                    || fields.Any(field => field.IsBrainOutput && field.BrainTick != tick))
                    return; // Hold the most recent complete frame.
            }

            ensureCombinedPreviewChoices();
            var rawTypes = new List<int>();
            DA.GetDataList("Type", rawTypes);
            var sources = Params.Input[1].Sources;
            bool noSelection = sources.Count == 0 || rawTypes.Count == 0
                || sources.All(source => source is Grasshopper.Kernel.Special.GH_ValueList list
                    && !list.ListItems.Any(item => item.Selected));
            // A new checklist can be created before Grasshopper has solved its source.
            // Resolve its initial choice once without modifying user-owned selections.
            if (rdOnly && sources.Count == 1 && sources[0].InstanceGuid == pendingTypePicker
                && sources[0] is Grasshopper.Kernel.Special.GH_ValueList picker)
            {
                if (rawTypes.Count == 1 && rawTypes[0] == VoxelPreviewField.MinimumDensity)
                {
                    rawTypes[0] = VoxelPreviewField.ConcentrationB;
                    OnPingDocument()?.ScheduleSolution(1, document =>
                    {
                        if (OnPingDocument() != document || !Params.Input[1].Sources.Contains(picker)
                            || picker.ListItems.Any(item => item.Selected && item.Expression != "0")) return;
                        foreach (var item in picker.ListItems) item.Selected = item.Expression == "15";
                        picker.ExpireSolution(false);
                    });
                }
            }
            pendingTypePicker = Guid.Empty;
            bool automaticLayers = (fields.Count > 1 || rdStates.Count != 0) && noSelection;
            if (noSelection && !automaticLayers) rawTypes.Clear();
            if (automaticLayers)
                rawTypes = new List<int> { VoxelPreviewField.AntBasePheromones, VoxelPreviewField.AntFoodPheromones,
                    VoxelPreviewField.SlimeChemoattractants, VoxelPreviewField.MaximumDensity, VoxelPreviewField.Food,
                    VoxelPreviewField.ConcentrationB };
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
            var layers = new List<(int Field, int Type)>();
            foreach (int type in selected)
            {
                if (type == VoxelPreviewField.ConcentrationA || type == VoxelPreviewField.ConcentrationB || rdOnly) continue;
                var seenObstacles = new HashSet<VoxelScalarMap>();
                bool hasAntField = fields.Any(field => field.DisplayName == "Ant Field");
                for (int i = 0; i < fields.Count; i++)
                {
                    var field = fields[i];
                    bool slime = field.DisplayName == "Slime Field";
                    bool ants = field.DisplayName == "Ant Field";
                    if (type == VoxelPreviewField.SlimeChemoattractants && ants) continue;
                    if ((type == VoxelPreviewField.AntBasePheromones || type == VoxelPreviewField.AntFoodPheromones) && slime) continue;
                    if (automaticLayers && hasAntField && slime && type == VoxelPreviewField.Food) continue;
                    if (fields.Count > 1 && type == VoxelPreviewField.MaximumDensity && !seenObstacles.Add(field.Data.MaximumDensity)) continue;
                    layers.Add((i, type));
                }
            }
            UpdateEditableLayers(fields, rdStates, selected, layers);
            layers.RemoveAll(layer => GetLayerStyle(fields[layer.Field].BrainSetupId, layer.Type)?.Visible == false);
            bool gridOnlyLayer = layers.Count == 0 && rdStates.Count != 0;
            if (gridOnlyLayer)
                layers.Add((0, VoxelPreviewField.MinimumDensity)); // Grid-only placeholder; omitted from composition.
            if (layers.Count == 0) { clearPreviewCache(); return; }
            bool composite = layers.Count > 1;
            var grid = fields[layers[0].Field];
            bool styled = layers.Any(layer => GetLayerStyle(fields[layer.Field].BrainSetupId, layer.Type) != null);
            bool sharedPlanar = (composite || rdStates.Count != 0 || styled) && fields.All(field => (field.IsBrainOutput || rdStates.Count != 0) && field.ResZ == 1
                && field.ResX == grid.ResX && field.ResY == grid.ResY && field.VoxelSize == grid.VoxelSize);
            var first = layers[0];
            ProcessStyledLayer(this, fields[first.Field], first.Type, inputMin, inputMax, inputColour,
                !hasMinimumInput && !hasMaximumInput, composite, automaticLayers, sharedPlanar);
            var retained = new HashSet<(int Field, int Type)>();
            orderedExtraLayers.Clear();
            for (int i = 1; i < layers.Count; i++)
            {
                var key = layers[i];
                retained.Add(key);
                if (!extraLayers.TryGetValue(key, out Preview_Voxel layer))
                    extraLayers[key] = layer = new Preview_Voxel(true);
                ProcessStyledLayer(layer, fields[key.Field], key.Type, inputMin, inputMax, inputColour,
                    !hasMinimumInput && !hasMaximumInput, composite, automaticLayers, sharedPlanar);
                orderedExtraLayers.Add(key);
            }
            foreach (var index in extraLayers.Keys.ToArray())
                if (!retained.Contains(index))
                {
                    extraLayers[index].clearPreviewCache();
                    extraLayers.Remove(index);
                }
            if (sharedPlanar && !Hidden && !Locked)
            {
                var current = DisplayLayers().Select(layer => (layer.voxel, layer.lastLayerState)).ToArray();
                if (rdStates.Count == 0) UpdateSharedPlanarTexture(grid, current);
                else UpdateRdComposite(grid, rdStates, selected, gridOnlyLayer, inputMin, inputMax, current);
            }
            else
            {
                pendingComposite = null;
                if (compositeFrame != null)
                {
                    compositeFrame = null;
                    clearPlanarPreviewTexture();
                }
                lastCompositeLayers = Array.Empty<(VoxelField, (int Version, int Type, double Min, double Max, int Color, bool AutoDomain, bool Composite, bool AutoLayers, bool Hidden, bool Locked, bool Shared))>();
            }
            if (compositeFrame != null || gpuDensityPreviewActive || foodPreview != null || obstaclePreview != null
                || orderedExtraLayers.Any(index => extraLayers[index].gpuDensityPreviewActive
                    || extraLayers[index].foodPreview != null || extraLayers[index].obstaclePreview != null))
                NucleiGpuDisplayManager.SetVoxelDensityPreview(this);
            else
                NucleiGpuDisplayManager.DisableVoxelDensityPreview(InstanceGuid);
        }

        void ProcessLayer(VoxelField field, int index, double inputMin, double inputMax,
            Color inputColour, bool automaticDomain, bool composite, bool automaticLayers, bool sharedPlanar)
        {
            var nextState = (Version: field?.DynamicVersion ?? -1, index, inputMin, inputMax, inputColour.ToArgb(),
                automaticDomain, composite, automaticLayers, Hidden, Locked, sharedPlanar);
            if (ReferenceEquals(voxel, field) && field?.DynamicStateSynchronizer == null)
            {
                if (lastLayerState == nextState) return;
                // Composite textures consume the updated map separately. Its domain,
                // clipping box and obstacle geometry are unchanged by a sample update.
                var previousState = lastLayerState;
                previousState.Version = nextState.Version;
                if (sharedPlanar && previousState == nextState)
                {
                    lastLayerState = nextState;
                    return;
                }
            }
            lastLayerState = nextState;
            compositeLayer = composite;
            obstaclesOnly = automaticLayers && index == VoxelPreviewField.MaximumDensity;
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

                // Place blocked cells ahead of pheromone planes (1/3 voxel).
                updateObstaclePreview(tridimensional ? 0 : voxelSize * 0.375);
                // The scalar Food preview already draws quantity through the color ramp.
                // A white overlay would cover those shades.
                clearFoodPreview();

                if (sharedPlanar && !obstaclesOnly)
                {
                    clearPointCloudOnly();
                    if (isInternalLayer) clearPlanarPreviewTexture();
                    updateClippingBox();
                    return;
                }
                if (obstaclesOnly)
                {
                    clearPlanarPreviewTexture();
                    clearPointCloudPreview();
                    updateClippingBox();
                    return;
                }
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
            foreach (var index in orderedExtraLayers)
                extraLayers[index].DrawOneViewportMeshes(args);
        }

        void DrawOneViewportMeshes(IGH_PreviewArgs args)
        {

            if (gpuDensityPreviewActive || compositeFrame != null) return;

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
            clearFoodPreview();
            foodPreview = new VoxelFoodPreview(data, planarOffset, index => voxel.GetScalarValue(VoxelPreviewField.Food, index));
            // CPU fallback food also joins the final foreground pass, after
            // every voxel component and particle conduit has drawn its field.
            if (!isInternalLayer) NucleiGpuDisplayManager.SetVoxelDensityPreview(this);
        }

        void clearFoodPreview()
        {
            if (!gpuDensityPreviewActive && compositeFrame == null)
                NucleiGpuDisplayManager.DisableVoxelDensityPreview(InstanceGuid);
            foodPreview?.Dispose();
            foodPreview = null;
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
                var bounds = gpuDensityPreviewActive && gpuDensityClippingBox.IsValid ? gpuDensityClippingBox : clippingBox;
                foreach (var key in orderedExtraLayers) bounds.Union(extraLayers[key].ClippingBox);
                return bounds;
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

        Guid pendingTypePicker;
        void PrepareValueLists(object sender, GH_SolutionEventArgs args)
        {
            VoxelFoodValueList.EnsureFoodChoice(this, 1);
            // Input validation can skip SolveInstance on a newly placed component.
            // Wait until the first solution so saved/pasted wires are already restored.
            if (Params.Input[1].SourceCount != 0 || OnPingDocument() == null || Attributes == null) return;
            var wires = Params.Input[0].Sources;
            if (wires.Count > 1 || wires.Any(source => source.VolatileDataCount > 1
                || source.Attributes.GetTopLevel.DocObject is SlimeAntBrainSolver)) return;
            var list = new Grasshopper.Kernel.Special.GH_ValueList
            { ListMode = Grasshopper.Kernel.Special.GH_ValueListMode.CheckList };
            list.CreateAttributes();
            list.Attributes.Pivot = new PointF(Attributes.Pivot.X - 250, Attributes.Pivot.Y - 31);
            list.ListItems.Clear();
            list.ListItems.AddRange(VoxelTypeChoices.CreatePreview());
            VoxelTypeChoices.SelectStoredValue(this, 1, list);
            if (wires.Count == 1 && wires[0].VolatileData.AllData(true).Any(item => SlimeAntCanvasData.Get<RdStateData>(item) != null))
            {
                int b = list.ListItems.FindIndex(item => item.Expression == "15");
                if (b >= 0) list.SelectItem(b);
            }
            pendingTypePicker = list.InstanceGuid;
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
                document.ScheduleSolution(1, active =>
                {
                    if (OnPingDocument() == active && !Locked && !Hidden) ExpireSolution(false);
                });
            }
        }

        internal bool WantsGpuDensityPreview
        {
            get { return WantsGpuDynamicDensityPreview; }
        }

        internal bool WantsGpuDynamicDensityPreview
        {
            get { return Rhino.RhinoApp.ExeVersion >= 9 && voxel?.IsBrainOutput != true && !Hidden && !Locked && VoxelPreviewField.HasGpuDensityTexture(CurrentValueIndex()); }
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
            if (compositeFrame != null) return Hidden || Locked ? null : compositeFrame;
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

        internal bool DisplaysAny(ISet<int> maps) => !Hidden && !Locked
            && (voxel == null ? maps.Count > 0 : DisplayLayers().Any(layer => maps.Contains(layer.valueIndex)));

        internal IEnumerable<Preview_Voxel> DisplayLayers()
        {
            yield return this;
            foreach (var index in orderedExtraLayers)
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
            if (voxel == null || voxel.IsBrainOutput || !WantsGpuVoxelPreview) return false;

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
            frame.TransparentBackground = isInternalLayer || compositeLayer;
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
            pendingComposite = null;
            compositeFrame = null;
            rdPreviewGrid = null;
            rdCompositeKey = null;
            rdDisplayScratch = rdBackBuffer = null;
            lastCompositeLayers = null;
            lastRdPublications.Clear();
            clearPlanarPreviewTexture();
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
                if (!tryGetPreviewValueAt(previewData, x, y, z, out value))
                    return compositeLayer ? Color.Transparent : Color.Black;
                if (!compositeLayer) return retrieveVoxelColor(value);
                if (VoxelPreviewField.IsDynamicDensity(valueIndex) && value <= 0) return Color.Transparent;
                Color sample = retrieveVoxelColor(value);
                return VoxelPreviewField.IsDynamicDensity(valueIndex) && valueIndex != VoxelPreviewField.Food
                    ? Color.FromArgb(150, sample) : sample;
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

        void UpdateSharedPlanarTexture(VoxelField grid,
            (VoxelField, (int, int, double, double, int, bool, bool, bool, bool, bool, bool))[] layers)
        {
            bool live = OnPingDocument()?.Objects.OfType<SlimeAntBrainSolver>()
                .Any(brain => SolverIterationLimit.HasFastDedicatedTimer(brain, 20)) == true;
            bool sameGrid = compositeWidth == grid.ResX && compositeHeight == grid.ResY
                && compositeVoxelSize == grid.VoxelSize;
            if (!live || !sameGrid || compositeFrame == null)
            {
                pendingComposite = null;
                if (!sameGrid || compositeFrame == null || !layers.SequenceEqual(lastCompositeLayers))
                    UploadComposite(grid, ComposePixels(grid.ResX, grid.ResY, SnapshotCompositeLayers()), layers);
                return;
            }

            if (pendingComposite != null && pendingComposite.IsCompleted)
            {
                if (pendingComposite.Status == TaskStatus.RanToCompletion)
                    UploadComposite(grid, pendingComposite.Result, queuedCompositeLayers);
                else if (pendingComposite.IsFaulted)
                {
                    _ = pendingComposite.Exception;
                    AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "The voxel preview could not refresh.");
                }
                pendingComposite = null;
            }
            if (pendingComposite == null && !layers.SequenceEqual(lastCompositeLayers))
            {
                queuedCompositeLayers = layers;
                var snapshot = SnapshotCompositeLayers(copySamples: true);
                int width = grid.ResX;
                int height = grid.ResY;
                pendingComposite = Task.Run(() =>
                {
                    try { return ComposePixels(width, height, snapshot); }
                    finally
                    {
                        foreach (var layer in snapshot)
                            if (layer.Samples != null) ArrayPool<float>.Shared.Return(layer.Samples);
                    }
                });
            }
        }

        VoxelField rdPreviewGrid;
        string rdCompositeKey;
        int[] rdDisplayScratch, rdBackBuffer;
        readonly Dictionary<Guid, (long Lifetime, int Tick)> lastRdPublications = new Dictionary<Guid, (long, int)>();

        void UpdateRdComposite(VoxelField grid, List<RdStateData> states, int[] selected, bool gridOnly,
            double minimum, double maximum,
            (VoxelField, (int, int, double, double, int, bool, bool, bool, bool, bool, bool))[] layers)
        {
            if (!GpuRdSession.Finite((float)minimum) || !GpuRdSession.Finite((float)maximum) || !(minimum < maximum))
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "The RD display range must be finite and increasing.");
                return;
            }
            string key = string.Join(";", states.Select(s => s.SetupId + ":" + s.Session.LifetimeGeneration + ":" + s.Generation + ":" + s.Tick))
                + "|" + string.Join(",", layers.Select(layer => layer.Item1.BrainGeneration + "/" + layer.Item1.BrainTick))
                + "|" + string.Join(",", selected) + "|" + minimum.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                + "|" + maximum.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "|" + layerStyleRevision;
            if (compositeFrame != null && key == rdCompositeKey && layers.SequenceEqual(lastCompositeLayers)) return;
            try
            {
                int length = checked(grid.ResX * grid.ResY);
                if (rdDisplayScratch == null || rdDisplayScratch.Length != length)
                    rdDisplayScratch = new int[length];
                int[] background = rdBackBuffer;
                if (background == null || background.Length != length) background = new int[length];
                else Array.Clear(background, 0, length);
                foreach (int type in new[] { VoxelPreviewField.ConcentrationA, VoxelPreviewField.ConcentrationB })
                {
                    if (!selected.Contains(type)) continue;
                    foreach (var state in states)
                    {
                        var style = GetLayerStyle(state.SetupId, type);
                        if (style?.Visible == false) continue;
                        double lo = style?.Minimum ?? minimum, hi = style?.Maximum ?? maximum;
                        var pixels = rdDisplayScratch;
                        state.Session.FillPreviewPixels(type == VoxelPreviewField.ConcentrationA ? RdField.A : RdField.B,
                            (float)lo, (float)hi, 0, pixels);
                        Color tint = style?.Color ?? Color.White;
                        double opacity = style?.Opacity ?? 1;
                        for (int i = 0; i < background.Length; i++)
                        {
                            int intensity = pixels[i] & 255, under = background[i];
                            int r = (int)Math.Round(intensity * tint.R / 255.0 * opacity + ((under >> 16) & 255) * (1 - opacity));
                            int g = (int)Math.Round(intensity * tint.G / 255.0 * opacity + ((under >> 8) & 255) * (1 - opacity));
                            int b = (int)Math.Round(intensity * tint.B / 255.0 * opacity + (under & 255) * (1 - opacity));
                            background[i] = (r << 16) | (g << 8) | b;
                        }
                    }
                }
                var foreground = gridOnly ? Array.Empty<CompositeLayer>() : SnapshotCompositeLayers();
                pendingComposite = null;
                var previousPixels = compositeFrame?.PlanarArgb;
                UploadComposite(grid, ComposePixels(grid.ResX, grid.ResY, foreground, background), layers);
                rdBackBuffer = previousPixels;
                rdCompositeKey = key;
                CompositeTick = states[0].Tick;
                CompositeUploads++;
                CompositeUploadBytes += (long)grid.ResX * grid.ResY * sizeof(int);
                lastRdPublications.Clear();
                foreach (var state in states) lastRdPublications[state.SetupId] = (state.Session.LifetimeGeneration, state.Tick);
            }
            catch (Exception e)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "The RD preview could not refresh: " + e.Message);
            }
        }

        void UploadComposite(VoxelField grid, int[] pixels,
            (VoxelField, (int, int, double, double, int, bool, bool, bool, bool, bool, bool))[] layers)
        {
            compositeFrame = new GpuDensityFieldPreviewFrame
            {
                PlanarArgb = pixels, Width = grid.ResX, Height = grid.ResY,
                ResX = grid.ResX, ResY = grid.ResY, ResZ = 1,
                VoxelSize = (float)grid.VoxelSize, Version = ++compositeVersion
            };
            compositeWidth = grid.ResX;
            compositeHeight = grid.ResY;
            compositeVoxelSize = grid.VoxelSize;
            lastCompositeLayers = layers;
            setPlanarPreviewResolution(grid.ResX, grid.ResY);
        }

        internal int CompositeTick { get; private set; } = -1;
        internal long CompositeUploads { get; private set; }
        internal long CompositeUploadBytes { get; private set; }
        internal int CompositeGpuDraws { get; private set; }
        internal int CompositeFallbackDraws { get; private set; }

        internal void DrawCompositeFallback(Rhino.Display.DisplayPipeline display, GpuDensityFieldPreviewFrame frame)
        {
            if (planarPreviewTexture == null || fallbackVersion != frame.Version)
            {
                var next = new PlanarVoxelTexture(frame.Width, frame.Height, frame.PlanarArgb,
                    (x, y) => new Point3d(x * frame.VoxelSize, y * frame.VoxelSize, frame.VoxelSize / 4.0));
                clearPlanarPreviewTexture();
                planarPreviewTexture = next;
                fallbackVersion = frame.Version;
            }
            planarPreviewTexture.Draw(display);
            CompositeFallbackDraws++;
        }

        internal void RecordCompositeGpuDraw() => CompositeGpuDraws++;

        sealed class CompositeLayer
        {
            internal VoxelGridData Grid;
            internal float[] Samples;
            internal Color[] Palette;
            internal int Type;
            internal bool Auto;
            internal double Minimum;
            internal double Maximum;
            internal double Opacity;
            internal bool ExplicitTint;
            internal Color Tint;

            internal double GetValue(int index)
            {
                if (!Grid.IsActive(index)) return 0;
                if (Samples != null) return Samples[index];
                return Type == VoxelPreviewField.AntBasePheromones || Type == VoxelPreviewField.AntFoodPheromones
                    ? 0 : Grid.GetScalarValue(Type, index);
            }
        }

        CompositeLayer[] SnapshotCompositeLayers(bool copySamples = false)
        {
            return DisplayLayers().Where(layer => !layer.obstaclesOnly).Select(layer =>
            {
                var dynamic = layer.voxel.Dynamic;
                float[] samples;
                List<Color> palette;
                switch (layer.valueIndex)
                {
                    case VoxelPreviewField.SlimeChemoattractants:
                        samples = dynamic?.Density; palette = Globals.voxelColorList_chemoAttractants; break;
                    case VoxelPreviewField.AntFoodPheromones:
                        samples = dynamic?.AntFoodPheromone; palette = Globals.voxelColorList_antFoodPheromones; break;
                    case VoxelPreviewField.AntBasePheromones:
                        samples = dynamic?.AntBasePheromone; palette = Globals.voxelColorList_antBasePheromones; break;
                    case VoxelPreviewField.Food:
                        samples = dynamic?.Food; palette = Globals.voxelColorList_White; break;
                    default:
                        samples = null; palette = Globals.voxelColorList_White; break;
                }
                if (copySamples && samples != null)
                {
                    var copy = ArrayPool<float>.Shared.Rent(samples.Length);
                    Array.Copy(samples, copy, samples.Length);
                    samples = copy;
                }
                return new CompositeLayer { Grid = layer.voxel.Data, Samples = samples, Type = layer.valueIndex,
                    Palette = ((layer.colour.R != 0 || layer.colour.G != 0 || layer.colour.B != 0)
                        ? layer.voxelColorList : palette).ToArray(),
                    Auto = layer.automaticPreviewDomain,
                    Minimum = layer.currentPreviewDomain.T0, Maximum = layer.currentPreviewDomain.T1, Opacity = layer.layerOpacity,
                    ExplicitTint = layer.layerUsesExplicitTint, Tint = layer.layerTint };
            }).ToArray();
        }

        static int[] ComposePixels(int width, int height, CompositeLayer[] layers, int[] background = null)
        {
            int length = checked(width * height);
            foreach (var layer in layers)
            {
                if (!layer.Auto) continue;
                layer.Minimum = 0;
                layer.Maximum = 0;
                for (int i = 0; i < length; i++)
                    layer.Maximum = Math.Max(layer.Maximum, layer.GetValue(i));
            }

            // The background is the private back buffer, never the displayed frame.
            // Each worker reads and overwrites just its own pixel.
            var pixels = background ?? new int[length];
            Parallel.For(0, height, new ParallelOptions { MaxDegreeOfParallelism = 2 }, y =>
            {
                for (int x = 0; x < width; x++)
                {
                    int i = y * width + x;
                    double red = 0, green = 0, blue = 0, weight = 0, energy = 0;
                    Color food = Color.Black;
                    double foodOpacity = 0;
                    foreach (var layer in layers)
                    {
                        double value = layer.GetValue(layer.Grid.FlatIndex(x, y, 0));
                        if (!(value > 0) || value < layer.Minimum || value > layer.Maximum) continue;
                        double range = layer.Maximum - layer.Minimum;
                        double strength = range > 1e-12 ? Math.Min(1, (value - layer.Minimum) / range) : 1;
                        if (strength <= 0) continue;
                        Color sample = layer.ExplicitTint ? layer.Tint : layer.Palette[(int)Math.Round(strength * 255)];
                        if (layer.Type == VoxelPreviewField.Food)
                        {
                            food = sample;
                            foodOpacity = layer.Opacity;
                            continue;
                        }
                        double colorWeight = strength * layer.Opacity;
                        if (layer.Type == VoxelPreviewField.AntBasePheromones || layer.Type == VoxelPreviewField.AntFoodPheromones)
                            colorWeight *= 1.65;
                        red += (sample.R / 255.0) * (sample.R / 255.0) * colorWeight;
                        green += (sample.G / 255.0) * (sample.G / 255.0) * colorWeight;
                        blue += (sample.B / 255.0) * (sample.B / 255.0) * colorWeight;
                        weight += colorWeight;
                        energy = Math.Max(energy, strength * layer.Opacity);
                    }
                    int r = weight == 0 ? 0 : (int)(255 * Math.Sqrt(red / weight) * (0.65 + 0.35 * energy));
                    int g = weight == 0 ? 0 : (int)(255 * Math.Sqrt(green / weight) * (0.65 + 0.35 * energy));
                    int b = weight == 0 ? 0 : (int)(255 * Math.Sqrt(blue / weight) * (0.65 + 0.35 * energy));
                    if (background != null)
                    {
                        if (weight != 0)
                        {
                            r = (int)Math.Round(255 * Math.Sqrt(red / weight));
                            g = (int)Math.Round(255 * Math.Sqrt(green / weight));
                            b = (int)Math.Round(255 * Math.Sqrt(blue / weight));
                        }
                        int under = background[i];
                        r = (int)Math.Round(r * energy + ((under >> 16) & 255) * (1 - energy));
                        g = (int)Math.Round(g * energy + ((under >> 8) & 255) * (1 - energy));
                        b = (int)Math.Round(b * energy + (under & 255) * (1 - energy));
                    }
                    pixels[i] = unchecked((int)0xFF000000) | ((r + (int)((255 - r) * food.R * foodOpacity / 255)) << 16)
                        | ((g + (int)((255 - g) * food.G * foodOpacity / 255)) << 8) | (b + (int)((255 - b) * food.B * foodOpacity / 255));
                }
            });
            return pixels;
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
                    value = voxel != null ? voxel.GetScalarValue(VoxelPreviewField.AntFood, flatIndex) : previewData != null ? previewData.Food.Get(flatIndex) : -1;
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
            ReadVolumeDisplayMode(reader);
            ReadLayerStyles(reader);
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
                    bool restored = base.Read(reader);
                    Params.Input[1].Optional = true;
                    return restored;
                }
                finally
                {
                    if (Params.Input.Count > LegacyRendererInputIndex)
                        Params.UnregisterInputParameter(Params.Input[LegacyRendererInputIndex], true);
                    Params.OnParametersChanged();
                }
            }

            bool read = base.Read(reader);
            Params.Input[1].Optional = true;
            return read;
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
        VoxelGridData obstaclePreviewData;
        VoxelScalarMap obstaclePreviewMaximumDensity;
        double obstaclePreviewPlanarOffset;
        int planarPreviewWidth;
        int planarPreviewHeight;
        BoundingBox clippingBox = BoundingBox.Empty;
        bool gpuDensityPreviewActive = false;
        readonly Dictionary<(int Field, int Type), Preview_Voxel> extraLayers = new Dictionary<(int Field, int Type), Preview_Voxel>();
        readonly List<(int Field, int Type)> orderedExtraLayers = new List<(int Field, int Type)>();
        (int Version, int Type, double Min, double Max, int Color, bool AutoDomain, bool Composite, bool AutoLayers, bool Hidden, bool Locked, bool Shared) lastLayerState;
        (VoxelField, (int, int, double, double, int, bool, bool, bool, bool, bool, bool))[] lastCompositeLayers =
            Array.Empty<(VoxelField, (int, int, double, double, int, bool, bool, bool, bool, bool, bool))>();
        Task<int[]> pendingComposite;
        GpuDensityFieldPreviewFrame compositeFrame;
        long compositeVersion;
        long fallbackVersion;
        (VoxelField, (int, int, double, double, int, bool, bool, bool, bool, bool, bool))[] queuedCompositeLayers;
        int compositeWidth;
        int compositeHeight;
        double compositeVoxelSize;
        bool compositeLayer;
        bool obstaclesOnly;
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
                return Nuclei5.Properties.Resources.PreviewVoxelDensities;
            }
        }

        /// <summary>
        /// Gets the unique ID for this component. Do not change this ID after release.
        /// </summary>
        public override Guid ComponentGuid
        {
            get { return new Guid("72985250-41cd-2dd4-7db0-57828a1ca248"); }
        }
    }

}
