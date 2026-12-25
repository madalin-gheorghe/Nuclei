using System;
using System.Collections.Generic;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Grasshopper2.Doc;
using Grasshopper2.Parameters;
using Grasshopper2.UI;
using GrasshopperIO;
using Nuclei4;

namespace Nuclei4.GH2
{
    /// <summary>Authors V4 scalar voxel maps without materializing the voxel grid.</summary>
    [IoId("6a35ef3b-11f7-4d48-8103-683e82b2dd5d")]
    public sealed class Gh2DefineVoxelValues : NucleiGh2Component
    {
        VoxelGridData cachedInput;
        int cachedField = int.MinValue;
        long cachedHash;
        VoxelField cachedOutput;

        public Gh2DefineVoxelValues()
            : base(new Nomen("Define Voxel Values", "Define Voxel Values", "Nuclei", "Environment")) { }
        public Gh2DefineVoxelValues(IReader reader) : base(reader) {
            Gh2VoxelTypeChoices.MigratePresets(this);
        }

        protected override void AddInputs(InputAdder adder)
        {
            adder.AddGeneric("Voxels", "voxels", "Input voxel field.", Access.Item);
            Gh2VoxelTypeChoices.AddPresets(adder, "V4 authored field index: 0–6, with Food at 6.");
            adder.AddNumber("Multiplier Value", "multiplier", "Values in voxel order, or image-row branches (X by Y for each Z layer).", Access.Tree, Requirement.MustExist);
        }

        protected override void AddOutputs(OutputAdder adder)
        {
            adder.AddGeneric("Output Voxels", "voxels", "Voxel field with the selected scalar values.", Access.Item);
        }

        protected override void Process(IDataAccess access)
        {
            Gh2VoxelTypeChoices.MigrateList(this);
            VoxelField field = Gh2DataAccess.GetVoxelField(access, 0, Globals.voxelSize);
            access.GetItem(1, out int fieldIndex);
            access.GetITree(2, out ITree valueTree);
            double[] inputValues = Gh2DataAccess.GetTreeItems<double>(valueTree);
            if (field == null)
            {
                access.AddWarning("A valid voxel field is required.", "Connect a Voxel Field to the Voxels input.");
                return;
            }

            bool imageRows = IsImageRowTree(field.Data, valueTree);
            List<double> values = BuildValues(field.Data, inputValues, imageRows);
            if (values.Count > 1 && values.Count != field.Data.Count && values.Count != field.Data.ActiveCount)
            {
                access.AddWarning(
                    "Multiplier count (" + values.Count + ") does not match active voxels (" + field.Data.ActiveCount + ") or full voxel grid (" + field.Data.Count + "). Values were not remapped.",
                    "Supply one value, one value per active voxel, or one value per grid cell.");
            }
            long hash = HashValues(values);
            if (ReferenceEquals(cachedInput, field.Data) && cachedField == fieldIndex && cachedHash == hash && cachedOutput != null)
            {
                access.SetItem(0, cachedOutput);
                return;
            }

            VoxelField output = field.WithData(field.Data.WithScalarValues(fieldIndex, values));
            cachedInput = field.Data;
            cachedField = fieldIndex;
            cachedHash = hash;
            cachedOutput = output;
            access.SetItem(0, output);
        }

        static bool IsImageRowTree(VoxelGridData data, ITree valueTree)
        {
            if (data == null || valueTree == null || data.ResY * data.ResZ <= 1
                || valueTree.PathCount != data.ResY * data.ResZ) return false;
            for (int i = 0; i < valueTree.PathCount; i++)
                if (valueTree.Twigs[i].ItemCount != data.ResX) return false;
            return true;
        }

        static List<double> BuildValues(VoxelGridData data, double[] flatValues, bool imageRows)
        {
            var values = new List<double>(flatValues ?? Array.Empty<double>());
            if (values.Count <= 1 || data == null || data.Count == 0) return values;
            if (!imageRows || values.Count != data.Count) return values;

            var voxelValues = new double[data.Count];
            for (int z = 0; z < data.ResZ; z++)
            for (int y = 0; y < data.ResY; y++)
            for (int x = 0; x < data.ResX; x++)
            {
                int imageIndex = z * data.ResX * data.ResY + y * data.ResX + x;
                int voxelIndex = data.FlatIndex(x, y, z);
                voxelValues[voxelIndex] = values[imageIndex];
            }
            return new List<double>(voxelValues);
        }

        static long HashValues(IList<double> values)
        {
            unchecked
            {
                long hash = 1469598103934665603L;
                hash ^= values.Count;
                hash *= 1099511628211L;
                for (int i = 0; i < values.Count; i++)
                {
                    hash ^= BitConverter.DoubleToInt64Bits(values[i]);
                    hash *= 1099511628211L;
                }
                return hash;
            }
        }
    }

    /// <summary>Extracts a selected V4 scalar value from active voxels in voxel order.</summary>
    [IoId("9668d334-4d67-464e-9e19-c581c49c26a7")]
    public sealed class Gh2ExtractVoxelValues : NucleiGh2Component
    {
        public Gh2ExtractVoxelValues()
            : base(new Nomen("Extract Voxel Values", "Extract Voxel Values", "Nuclei", "Environment")) { }
        public Gh2ExtractVoxelValues(IReader reader) : base(reader) {
            Gh2VoxelTypeChoices.MigratePresets(this);
        }

        protected override void AddInputs(InputAdder adder)
        {
            adder.AddGeneric("Voxels", "voxels", "Input voxel field.", Access.Item);
            Gh2VoxelTypeChoices.AddPresets(adder, "V4 value index: 0–9.", includeRuntimeFields: true);
        }

        protected override void AddOutputs(OutputAdder adder)
        {
            adder.AddNumber("Voxel Values", "voxelValues", "Selected scalar values for active voxels.", Access.Twig);
        }

        protected override void Process(IDataAccess access)
        {
            Gh2VoxelTypeChoices.MigrateList(this);
            VoxelField field = Gh2DataAccess.GetVoxelField(access, 0, Globals.voxelSize);
            access.GetItem(1, out int fieldIndex);
            if (field == null) return;

            field.EnsureDynamicStateCurrent();
            VoxelGridData data = field.Data;
            if (fieldIndex < 0 || fieldIndex > 9 && fieldIndex != VoxelPreviewField.AntFood)
            {
                access.SetTwig(0, Array.Empty<double>(), null, null);
                return;
            }

            var values = new double[data.ActiveCount];
            for (int i = 0; i < values.Length; i++)
                values[i] = field.GetScalarValue(fieldIndex, data.ActiveFlatIndexAt(i));
            access.SetTwig(0, values, null, null);
        }
    }
}
