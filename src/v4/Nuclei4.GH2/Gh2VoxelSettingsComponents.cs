using System;
using Grasshopper2.Components;
using Grasshopper2.Parameters;
using Grasshopper2.UI;
using GrasshopperIO;

namespace Nuclei4.GH2
{
    [IoId("72a80f2e-0bcf-4a87-ac17-c1decb2d20b6")]
    public sealed class Gh2VoxelSettingsSlime : NucleiGh2Component
    {
        public Gh2VoxelSettingsSlime() : base(new Nomen("Voxel Settings Slime", "Voxel Settings Slime", "Nuclei", "Environment")) { }
        public Gh2VoxelSettingsSlime(IReader reader) : base(reader) { }

        protected override void AddInputs(InputAdder adder)
        {
            adder.AddNumber("Diffuse Rate", "diffuse", "The rate of diffusion of deposited values.", Gh2Input.Number(0.1), Access.Item, Requirement.MayBeMissing);
            adder.AddNumber("Decay Rate", "decay", "The rate of decay of deposited values.", Gh2Input.Number(0.03), Access.Item, Requirement.MayBeMissing);
            adder.AddNumber("Falloff", "falloff", "Diffusion falloff from zero to one.", Gh2Input.Number(0), Access.Item, Requirement.MayBeMissing);
            adder.AddInteger("Diffuse Range", "range", "The range of diffusion into nearby voxels.", Gh2Input.Integer(1), Access.Item, Requirement.MayBeMissing);
        }

        protected override void AddOutputs(OutputAdder adder)
        {
            adder.AddText("Voxel Settings", "voxelSettings", "Settings for slime voxel behavior.", Access.Twig);
        }

        protected override void Process(IDataAccess access)
        {
            access.GetItem(0, out double diffuse);
            access.GetItem(1, out double decay);
            access.GetItem(2, out double falloff);
            access.GetItem(3, out int range);
            if (double.IsNaN(falloff) || falloff < 0) falloff = 0;
            if (double.IsPositiveInfinity(falloff) || falloff > 1) falloff = 1;
            double diffusionGradual = 1.0 - falloff;
            access.SetTwig(0, new[]
            {
                "VoxelSettingsSlime " + diffuse + " " + range + " " + decay + " " + diffusionGradual
            }, null, null);
        }
    }

    [IoId("2f58a84b-dcff-4baa-9dd5-9d3e0b68dcec")]
    public sealed class Gh2VoxelSettingsWrap : NucleiGh2Component
    {
        public Gh2VoxelSettingsWrap() : base(new Nomen("Voxel Wrap Settings", "Voxel Wrap Settings", "Nuclei", "Environment")) { }
        public Gh2VoxelSettingsWrap(IReader reader) : base(reader) { }

        protected override void AddInputs(InputAdder adder)
        {
            var wrap = adder.AddBoolean("Wrap", "wrap", "Wrap simulation boundaries.", Access.Item, Requirement.MayBeMissing);
            wrap.Set(new[] { false });
        }

        protected override void AddOutputs(OutputAdder adder)
        {
            adder.AddText("Wrap Settings", "wrapSettings", "V4 boundary condition settings.", Access.Twig);
        }

        protected override void Process(IDataAccess access)
        {
            access.GetItem(0, out bool wrap);
            access.SetTwig(0, new[] { "WrapSettings " + wrap.ToString() }, null, null);
        }
    }
}
