using System;
using System.Collections.Generic;
using System.Reflection;
using Grasshopper2.Components;
using Grasshopper2.Doc;
using Grasshopper2.Parameters;
using Grasshopper2.UI;
using GrasshopperIO;
using Nuclei4;
using Rhino.Geometry;

namespace Nuclei4.GH2
{
    public enum Gh2VolumeVoxelFieldType
    {
        [UiName("Minimum Density")] MinimumDensity = 0,
        [UiName("Maximum Density")] MaximumDensity = 1,
        [UiName("Speed")] Speed = 2,
        [UiName("Sensor Distance")] SensorDistance = 3,
        [UiName("Sensor Angle")] SensorAngle = 4,
        [UiName("Rotation Angle")] RotationAngle = 5,
        [UiName("Slime Food")] SlimeFood = 6,
        [UiName("Slime Chemoattractants")] SlimeChemoattractants = 7,
        [UiName("Ant Food Pheromones")] AntFoodPheromones = 8,
        [UiName("Ant Base Pheromones")] AntBasePheromones = 9,
        [UiName("Ant Pheromones")] AntPheromones = 10,
        [UiName("Ants and Slime")] AntsAndSlime = 11,
        [UiName("Ant Food")] AntFood = 13
    }

    public enum Gh2VolumeMeshingMethod
    {
        [UiName("Continuous")] Continuous = 0,
        [UiName("Discrete")] Discrete = 1
    }

    /// <summary>Converts the selected V4 voxel scalar field to Dendro or a Rhino mesh.</summary>
    [IoId("2cc99696-1f20-4add-82d5-a317c252edb8")]
    public sealed class Gh2VolumeToMesh : NucleiGh2Component
    {
        const int ContinuousMethod = 0;
        const int DiscreteMethod = 1;
        object cachedOutput;
        bool hasObservedUpdate;
        bool lastUpdateValue;

        public Gh2VolumeToMesh()
            : base(new Nomen("To Dendro Volume", "To Dendro Volume", "Nuclei", "Voxels"))
        {
            DocumentChanged += OnDocumentChanged;
        }

        public Gh2VolumeToMesh(IReader reader) : base(reader)
        {
            DocumentChanged += OnDocumentChanged;
        }

        protected override void AddInputs(InputAdder adder)
        {
            adder.AddGeneric("Voxels", "voxels", "Nuclei4 voxel field.", Access.Item, Requirement.MayBeMissing);
            adder.AddEnum("Type", "type", "Type of voxel value, matching Voxel Preview.", Gh2VolumeVoxelFieldType.SlimeChemoattractants, Access.Item, Requirement.MayBeMissing);
            adder.AddNumber("Iso Value", "iso", "Scalar level used to select the volume.", Gh2Input.Number(0.8), Access.Item, Requirement.MayBeMissing);
            adder.AddEnum("Method", "method", "Continuous uses marching tetrahedra; Discrete uses selected voxel centres as Dendro point kernels.", Gh2VolumeMeshingMethod.Continuous, Access.Item, Requirement.MayBeMissing);
            adder.AddInteger("Maximum Elements", "max", "Safety limit for triangles in Continuous mode or selected voxel centres in Discrete mode.", Gh2Input.Integer(5000000), Access.Item, Requirement.MayBeMissing);
            var update = adder.AddBoolean("Update", "update", "When true, rebuilds the cached output whenever the component receives updated data.", Access.Item, Requirement.MayBeMissing);
            update.Set(new[] { false });
            adder.AddInteger("Smoothing Iterations", "smooth", "Volume-smoothing passes used by Continuous mode; 0 disables smoothing.", Gh2Input.Integer(1), Access.Item, Requirement.MayBeMissing);
        }

        protected override void AddOutputs(OutputAdder adder)
        {
            adder.AddGeneric("Dendro Volume / Mesh", "volume", "Native Dendro volume, or a Rhino mesh when Dendro is unavailable.", Access.Item);
        }

        protected override void ExpireAllRecipients()
        {
            if (ShouldExpireRecipients()) base.ExpireAllRecipients();
        }

        bool ShouldExpireRecipients()
        {
            if (cachedOutput == null || !hasObservedUpdate) return true;

            IParameter updateParameter = Parameters.Input(5);
            if (updateParameter == null || updateParameter.State == null) return true;

            // GH1 lets an Update input expiration propagate so a false-to-true
            // change wakes the cached conversion. Other upstream changes retain
            // the downstream cache while Update remains false.
            if (updateParameter.State.Phase != Phase.Completed) return true;
            return lastUpdateValue;
        }

        protected override void Process(IDataAccess access)
        {
            access.GetItem(5, out bool update);
            hasObservedUpdate = true;
            lastUpdateValue = update;
            if (!update)
            {
                Label = "Update Off";
                if (cachedOutput != null) access.SetItem(0, cachedOutput);
                return;
            }

            access.GetItem(0, out object rawField);
            if (!VoxelFieldAccess.TryResolve(rawField, Globals.voxelSize, out VoxelField field) || field == null)
            {
                access.AddError("Connect a valid Nuclei voxel field.", "A valid Voxel Field is required to rebuild the volume.");
                SetCachedOutput(access);
                return;
            }

            access.GetItem(1, out int valueIndex);
            access.GetItem(2, out double isoValue);
            access.GetItem(3, out int method);
            access.GetItem(4, out int maximumElements);
            access.GetItem(6, out int smoothingIterations);

            if (!VoxelPreviewField.IsGpuSupported(valueIndex) || double.IsNaN(isoValue) || double.IsInfinity(isoValue))
            {
                access.AddError("Select a valid voxel Type and a finite Iso Value.", "Use a supported V4 field and a finite scalar threshold.");
                SetCachedOutput(access);
                return;
            }

            int elementLimit = Math.Max(1, maximumElements);
            int smoothPasses = Math.Max(0, Math.Min(8, smoothingIterations));
            try
            {
                if (method == DiscreteMethod)
                    BuildDiscrete(field, valueIndex, isoValue, elementLimit, access);
                else
                    BuildContinuous(field, valueIndex, isoValue, elementLimit, smoothPasses, access);
            }
            catch (Exception error)
            {
                access.AddError("Dendro conversion failed: " + error.Message, "Check the selected voxel field and installed Dendro version.");
            }
            SetCachedOutput(access);
        }

        void BuildContinuous(VoxelField field, int valueIndex, double threshold, int triangleLimit, int smoothPasses, IDataAccess access)
        {
            GpuVolumeMeshResult result = VoxelScalarMesher.Create(field, valueIndex, threshold, triangleLimit, smoothPasses);
            if (result == null || !result.Success)
            {
                access.AddError(result != null ? result.Error : "GPU volume meshing failed.", "Increase Maximum Elements or choose a different Iso Value.");
                return;
            }

            if (!TryGetDendroTypes(out Type settingsType, out Type volumeType, out Type volumeGooType))
            {
                ReplaceCachedOutput(result.Mesh);
                Label = result.TriangleCount.ToString("N0") + " tris | Mesh fallback | " + result.Milliseconds.ToString("0.0") + " ms";
                access.AddWarning("Dendro is unavailable; outputting the marching-tetrahedra Rhino mesh.", "Install a compatible Dendro Grasshopper plug-in to create a native Dendro volume.");
                return;
            }

            object settings = CreateDendroSettings(settingsType, field.VoxelSize);
            string status = "Continuous | " + result.TriangleCount.ToString("N0") + " tris | " + smoothPasses + " smooth | " + result.Milliseconds.ToString("0.0") + " ms";
            TryStoreDendroVolume(volumeType, volumeGooType, new object[] { result.Mesh, settings }, status, access);
        }

        void BuildDiscrete(VoxelField field, int valueIndex, double threshold, int pointLimit, IDataAccess access)
        {
            if (!TryGetDendroTypes(out Type settingsType, out Type volumeType, out Type volumeGooType))
            {
                GpuVolumeMeshResult fallback = VoxelScalarMesher.Create(field, valueIndex, threshold, pointLimit, 0);
                if (fallback == null || !fallback.Success)
                {
                    access.AddError(fallback != null ? fallback.Error : "GPU volume meshing failed.", "Increase Maximum Elements or choose a higher Iso Value.");
                    return;
                }
                ReplaceCachedOutput(fallback.Mesh);
                Label = fallback.TriangleCount.ToString("N0") + " tris | Mesh fallback | " + fallback.Milliseconds.ToString("0.0") + " ms";
                access.AddWarning("Dendro is unavailable; Discrete point kernels cannot be created, so the marching-tetrahedra Rhino mesh is being output.", "Install a compatible Dendro Grasshopper plug-in to create discrete point kernels.");
                return;
            }

            if (VoxelPreviewField.IsDynamicDensity(valueIndex)) field.EnsureDynamicStateCurrent();
            VoxelGridData data = field.Data;
            int selectedCount = 0;
            for (int ordinal = 0; ordinal < data.ActiveCount; ordinal++)
            {
                int flatIndex = data.ActiveFlatIndexAt(ordinal);
                double value = VoxelScalarMesher.Value(field, valueIndex, flatIndex);
                if (!double.IsNaN(value) && !double.IsInfinity(value) && value >= threshold)
                {
                    if (++selectedCount > pointLimit)
                    {
                        access.AddError("The Discrete volume exceeds the Maximum Elements limit of " + pointLimit.ToString("N0") + ". Increase the limit or use a higher iso value.", "Increase Maximum Elements or choose a higher Iso Value.");
                        return;
                    }
                }
            }

            if (selectedCount == 0)
            {
                access.AddWarning("No voxel values meet the iso value.", "Lower Iso Value or choose a different voxel Type.");
                return;
            }

            var points = new List<Point3d>(selectedCount);
            for (int ordinal = 0; ordinal < data.ActiveCount; ordinal++)
            {
                int flatIndex = data.ActiveFlatIndexAt(ordinal);
                double value = VoxelScalarMesher.Value(field, valueIndex, flatIndex);
                if (!double.IsNaN(value) && !double.IsInfinity(value) && value >= threshold)
                    points.Add(data.CenterPoint(flatIndex));
            }

            object dendroSettings = CreateDendroSettings(settingsType, field.VoxelSize);
            double dendroVoxelSize = GetNumberProperty(dendroSettings, "VoxelSize", field.VoxelSize * 0.5);
            double radius = Math.Max(field.VoxelSize * Math.Sqrt(3.0) * 0.5005, dendroVoxelSize * 1.5001);
            string status = "Discrete | " + selectedCount.ToString("N0") + " voxel kernels";
            TryStoreDendroVolume(volumeType, volumeGooType, new object[] { points, new List<double> { radius }, dendroSettings }, status, access);
        }

        void TryStoreDendroVolume(Type volumeType, Type volumeGooType, object[] arguments, string status, IDataAccess access)
        {
            object nextVolume = null;
            try
            {
                nextVolume = Activator.CreateInstance(volumeType, arguments);
                PropertyInfo validProperty = volumeType.GetProperty("IsValid", BindingFlags.Instance | BindingFlags.Public);
                bool valid = validProperty != null && Convert.ToBoolean(validProperty.GetValue(nextVolume, null));
                if (!valid)
                {
                    DisposeObject(nextVolume);
                    access.AddError("Dendro could not construct a valid volume.", "Check the source field and Dendro settings.");
                    return;
                }

                object volumeGoo = Activator.CreateInstance(volumeGooType);
                PropertyInfo valueProperty = volumeGooType.GetProperty("Value", BindingFlags.Instance | BindingFlags.Public);
                if (valueProperty == null || !valueProperty.CanWrite)
                {
                    DisposeObject(nextVolume);
                    access.AddError("The installed Dendro volume wrapper is not compatible.", "Update Dendro to a compatible version.");
                    return;
                }
                valueProperty.SetValue(volumeGoo, nextVolume, null);
                ReplaceCachedOutput(volumeGoo);
                Label = status;
                ExpireDisplay();
            }
            catch (TargetInvocationException error)
            {
                DisposeObject(nextVolume);
                Exception cause = error.InnerException ?? error;
                access.AddError("Dendro conversion failed: " + cause.Message, "Check the Dendro plug-in version and voxel field.");
            }
            catch (Exception error)
            {
                DisposeObject(nextVolume);
                access.AddError("Dendro conversion failed: " + error.Message, "Check the Dendro plug-in version and voxel field.");
            }
        }

        static object CreateDendroSettings(Type settingsType, double sourceVoxelSize)
        {
            object settings = Activator.CreateInstance(settingsType);
            SetNumberProperty(settings, "VoxelSize", Math.Max(0.01, sourceVoxelSize * 0.5));
            SetNumberProperty(settings, "Bandwidth", 3.0);
            return settings;
        }

        static bool TryGetDendroTypes(out Type settingsType, out Type volumeType, out Type volumeGooType)
        {
            settingsType = FindLoadedType("DendroGH.DendroSettings");
            volumeType = FindLoadedType("DendroGH.DendroVolume");
            volumeGooType = FindLoadedType("DendroGH.VolumeGOO");
            return settingsType != null && volumeType != null && volumeGooType != null;
        }

        static Type FindLoadedType(string fullName)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type type = assembly.GetType(fullName, false);
                if (type != null) return type;
            }
            return null;
        }

        static void SetNumberProperty(object instance, string name, double value)
        {
            PropertyInfo property = instance.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public);
            if (property != null && property.CanWrite) property.SetValue(instance, value, null);
        }

        static double GetNumberProperty(object instance, string name, double fallback)
        {
            PropertyInfo property = instance.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public);
            return property != null && property.CanRead ? Convert.ToDouble(property.GetValue(instance, null)) : fallback;
        }

        void SetCachedOutput(IDataAccess access)
        {
            if (cachedOutput != null) access.SetItem(0, cachedOutput);
        }

        void ReplaceCachedOutput(object nextOutput)
        {
            if (ReferenceEquals(cachedOutput, nextOutput)) return;
            DisposeObject(cachedOutput);
            cachedOutput = nextOutput;
        }

        static void DisposeObject(object value)
        {
            if (value == null || value is Mesh) return;
            if (value.GetType().FullName == "DendroGH.VolumeGOO")
            {
                PropertyInfo property = value.GetType().GetProperty("Value", BindingFlags.Instance | BindingFlags.Public);
                object wrapped = property != null ? property.GetValue(value, null) : null;
                if (wrapped != null && !ReferenceEquals(wrapped, value)) DisposeObject(wrapped);
                return;
            }
            (value as IDisposable)?.Dispose();
        }

        void OnDocumentChanged(object sender, EventArgs args)
        {
            if (Document == null) ReplaceCachedOutput(null);
        }
    }
}
