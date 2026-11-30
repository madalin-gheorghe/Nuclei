using System;
using System.Collections.Generic;
using System.Linq;
using Grasshopper2.Components;
using Grasshopper2.Doc;
using Grasshopper2.Parameters;
using Grasshopper2.Parameters.Standard;
using Grasshopper2.UI;
using Grasshopper2.Undo;
using GrasshopperIO;
using Nuclei4;

namespace Nuclei4.GH2
{
    public abstract class Gh2VoxelMergeComponent : NucleiGh2Component
    {
        VoxelGridData[] cachedInputs;
        VoxelGridMergeMode cachedMode;
        VoxelField cachedOutput;

        protected Gh2VoxelMergeComponent(Nomen nomen) : base(nomen) { }
        protected Gh2VoxelMergeComponent(IReader reader) : base(reader) { }

        protected override void AddInputs(InputAdder adder)
        {
            adder.AddGeneric("Voxel", "V1", "Voxel field input.", Access.Item);
            adder.AddGeneric("Voxel", "V2", "Voxel field input.", Access.Item);
            adder.AddInteger("Merge Mode", "Mode", "V4 merge mode: Average=0, Minimum=1, Maximum=2.", Gh2Input.Integer(0), Access.Item, Requirement.MayBeMissing);
        }

        protected override void AddOutputs(OutputAdder adder)
        {
            adder.AddGeneric("Output Voxels", "voxels", "Combined voxel field.", Access.Item);
        }

        public override bool CanCreateParameter(Side side, int index)
        {
            return side == Side.Input && index == Parameters.Inputs.Count() - 1;
        }

        public override bool CanRemoveParameter(Side side, int index)
        {
            int modeIndex = Parameters.Inputs.Count() - 1;
            return side == Side.Input && Parameters.Inputs.Count() > 3 && index >= 0 && index < modeIndex;
        }

        public override void DoCreateParameter(Side side, int index, ActionList undo)
        {
            if (side != Side.Input || index != Parameters.Inputs.Count() - 1) return;
            int portNumber = index + 1;
            var parameter = new GenericParameter("Voxel", "V" + portNumber, "Voxel field input.", Access.Item);
            parameter.UserName = parameter.DisplayName;
            Parameters.AddInput(parameter, index, undo);
        }

        public override void DoRemoveParameter(Side side, int index, ActionList undo)
        {
            int modeIndex = Parameters.Inputs.Count() - 1;
            if (side == Side.Input && Parameters.Inputs.Count() > 3 && index >= 0 && index < modeIndex)
                Parameters.RemoveInput(index, undo);
        }

        protected override void Process(IDataAccess access)
        {
            int modeIndex = Parameters.Inputs.Count() - 1;
            access.GetItem(modeIndex, out int modeValue);
            VoxelGridMergeMode mode = modeValue == 1 ? VoxelGridMergeMode.Minimum
                : modeValue == 2 ? VoxelGridMergeMode.Maximum : VoxelGridMergeMode.Average;

            var fields = new List<VoxelField>();
            var data = new List<VoxelGridData>();
            for (int i = 0; i < modeIndex; i++)
            {
                VoxelField field = Gh2DataAccess.GetVoxelField(access, i, Globals.voxelSize);
                if (field == null) continue;
                fields.Add(field);
                data.Add(field.Data);
            }

            if (data.Count == 0)
            {
                access.AddWarning("At least one voxel field is required.", "Connect Voxel fields to V1 and V2.");
                return;
            }

            if (CanReuse(data, mode))
            {
                access.SetItem(0, cachedOutput);
                access.AddMessage(Message.Remark(mode.ToString(), "Voxel merge rule."));
                return;
            }

            VoxelGridData outputData = Combine(data, mode);
            cachedOutput = fields[0].WithData(outputData);
            cachedInputs = data.ToArray();
            cachedMode = mode;
            access.SetItem(0, cachedOutput);
            access.AddMessage(Message.Remark(mode.ToString(), "Voxel merge rule."));
        }

        bool CanReuse(IList<VoxelGridData> inputs, VoxelGridMergeMode mode)
        {
            if (cachedOutput == null || cachedInputs == null || cachedMode != mode || cachedInputs.Length != inputs.Count)
                return false;
            for (int i = 0; i < inputs.Count; i++)
                if (!ReferenceEquals(cachedInputs[i], inputs[i])) return false;
            return true;
        }

        private protected abstract VoxelGridData Combine(IList<VoxelGridData> inputs, VoxelGridMergeMode mode);
    }

    [IoId("e1c26fa2-35ea-4c83-8f1b-df7d90280196")]
    public sealed class Gh2VoxelSelectionIntersection : Gh2VoxelMergeComponent
    {
        public Gh2VoxelSelectionIntersection()
            : base(new Nomen("Voxel Selection Intersection", "Voxel Intersection", "Nuclei", "Environment")) { }
        public Gh2VoxelSelectionIntersection(IReader reader) : base(reader) { }

        private protected override VoxelGridData Combine(IList<VoxelGridData> inputs, VoxelGridMergeMode mode)
            => VoxelGridCombiner.Intersection(inputs, mode);
    }

    [IoId("0e3c0d1c-1057-4f08-9368-a0078a3d9d35")]
    public sealed class Gh2VoxelSelectionUnion : Gh2VoxelMergeComponent
    {
        public Gh2VoxelSelectionUnion()
            : base(new Nomen("Voxel Selection Union", "Voxel Union", "Nuclei", "Environment")) { }
        public Gh2VoxelSelectionUnion(IReader reader) : base(reader) { }

        private protected override VoxelGridData Combine(IList<VoxelGridData> inputs, VoxelGridMergeMode mode)
            => VoxelGridCombiner.Union(inputs, mode);
    }

    [IoId("9fb92daa-e99b-4ac3-985a-b985ad7bcf62")]
    public sealed class Gh2VoxelSelectionDifference : NucleiGh2Component
    {
        VoxelGridData cachedFirst;
        VoxelGridData cachedSecond;
        VoxelField cachedOutput;

        public Gh2VoxelSelectionDifference()
            : base(new Nomen("Voxel Selection Difference", "Voxel Difference", "Nuclei", "Environment")) { }
        public Gh2VoxelSelectionDifference(IReader reader) : base(reader) { }

        protected override void AddInputs(InputAdder adder)
        {
            adder.AddGeneric("Voxel", "V1", "Voxel field to subtract from.", Access.Item);
            adder.AddGeneric("Voxel", "V2", "Voxel field to remove.", Access.Item);
        }

        protected override void AddOutputs(OutputAdder adder)
        {
            adder.AddGeneric("Output Voxels", "voxels", "V1 minus V2.", Access.Item);
        }

        protected override void Process(IDataAccess access)
        {
            VoxelField first = Gh2DataAccess.GetVoxelField(access, 0, Globals.voxelSize);
            VoxelField second = Gh2DataAccess.GetVoxelField(access, 1, Globals.voxelSize);
            if (first == null || second == null) return;

            VoxelGridData data1 = first.Data;
            VoxelGridData data2 = second.Data;
            if (data1.ResX != data2.ResX || data1.ResY != data2.ResY || data1.ResZ != data2.ResZ || data1.Count != data2.Count)
            {
                access.AddWarning("Difference inputs must have matching voxel grid dimensions.", "V1 is passed through unchanged.");
                access.SetItem(0, first);
                return;
            }

            if (ReferenceEquals(cachedFirst, data1) && ReferenceEquals(cachedSecond, data2) && cachedOutput != null)
            {
                access.SetItem(0, cachedOutput);
                return;
            }

            var selection = new VoxelSelectionBuilder(data1.Count);
            selection.UnionWith(data1);
            selection.ExceptWith(data2);
            cachedOutput = first.WithData(selection.ApplyTo(data1));
            cachedFirst = data1;
            cachedSecond = data2;
            access.SetItem(0, cachedOutput);
        }
    }
}

