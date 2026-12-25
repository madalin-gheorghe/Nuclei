using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Grasshopper2.Components;
using Grasshopper2.Doc;
using Grasshopper2.Parameters;
using Grasshopper2.UI;
using GrasshopperIO;
using Nuclei5;
using Rhino.Geometry;

namespace Nuclei5.GH2
{
    [IoId("0396cec1-a8f4-6049-a179-aae0d30515b7")]
    [DoNotOptimiseConstructor]
    public sealed class ConstructAntParticles : NucleiGh2Component
    {
        static readonly Color DefaultColor = Color.FromArgb(125, 66, 236, 122);

        public ConstructAntParticles() : base(new Nomen("Construct Ant Particles", "Construct Ant Particles", "N5", "Particles"))
        {
            var colourInput = (Grasshopper2.Parameters.Standard.ColourParameter)Parameters.Inputs.ElementAt(8);
            colourInput.Set(new[] { Grasshopper2.Types.Colour.Colour.FromGdi(DefaultColor) });
        }
        public ConstructAntParticles(IReader reader) : base(reader) { }

        protected override void AddInputs(InputAdder adder)
        {
            adder.AddGeneric("Voxel Field", "voxels", "Voxel field containing the nest and starting positions.", Access.Item, Requirement.MustExist);
            adder.AddPoint("Initial Particle Positions", "particlePos", "Starting positions in the nest region.", Access.Twig, Requirement.MustExist);
            adder.AddNumber("Speed", "speed", "Speed of particle movement.", Gh2Input.Number(1.3), Access.Item, Requirement.MustExist);
            adder.AddNumber("Sensor Distance", "sensorDistance", "Maximum sensing distance.", Gh2Input.Number(6), Access.Item, Requirement.MustExist);
            adder.AddNumber("Sensor Angle", "sensorAngle", "Angle of sensing around the ant.", Gh2Input.Number(45), Access.Item, Requirement.MustExist);
            adder.AddNumber("Rotation Angle", "rotationAngle", "Ant steering rotation angle.", Gh2Input.Number(45), Access.Item, Requirement.MustExist);
            adder.AddNumber("Deposit", "deposit", "Chemoattractant deposited per ant.", Gh2Input.Number(1), Access.Item, Requirement.MustExist);
            adder.AddNumber("Wander", "wander", "Random direction frequency from zero to one.", Gh2Input.Number(0), Access.Item, Requirement.MustExist);
            adder.AddColour("Colour", "colour", "Ant display color.", Access.Item, Requirement.MayBeMissing);
        }

        protected override void AddOutputs(OutputAdder adder)
        {
            var output = adder.AddGeneric("Output Particle Group", "particles", "Generated ant particle group.", Access.Item);
            output.Modifiers = output.Modifiers.WithFlatten();
        }

        protected override void Process(IDataAccess access)
        {
            VoxelField voxels = Gh2DataAccess.GetVoxelField(access, 0, 1.0);
            Point3d[] initialPositions = Gh2DataAccess.GetTwigItems<Point3d>(access, 1);
            access.GetItem(2, out double speed);
            access.GetItem(3, out double sensorDistance);
            access.GetItem(4, out double sensorAngle);
            access.GetItem(5, out double rotationAngle);
            access.GetItem(6, out double deposit);
            access.GetItem(7, out double wander);
            Color color = Gh2DataAccess.GetColour(access, 8);
            if (color.IsEmpty) color = DefaultColor;

            var group = new ParticleGroup(speed, sensorDistance, (int)Math.Floor(sensorAngle),
                (int)Math.Floor(rotationAngle), deposit, -1, wander, color)
            {
                ant = true
            };
            List<Particle> particles = ParticleGenerator.CreateFromPointsInField(initialPositions, group, voxels);
            group.particles = particles ?? new List<Particle>();
            access.SetItem(0, group);
            access.AddMessage(Message.Remark(" Ant Particles: " + group.particles.Count,
                "Number of ant particles created from the supplied initial positions."));
        }
    }

    [IoId("60a2519d-4aa1-264d-3091-ab18e00fba9f")]
    public sealed class Gh2VoxelSettingsAnt : NucleiGh2Component
    {
        public Gh2VoxelSettingsAnt() : base(new Nomen("Voxel Settings Ant", "Voxel Settings Ant", "N5", "Environment")) { }
        public Gh2VoxelSettingsAnt(IReader reader) : base(reader) { }

        protected override void AddInputs(InputAdder adder)
        {
            adder.AddNumber("Food Pheromones Diffuse Rate", "foodDiffuse", "Diffusion rate of pheromones guiding ants toward food.", Gh2Input.Number(0.05), Access.Item, Requirement.MayBeMissing);
            adder.AddNumber("Food Decay Rate", "foodDecay", "Decay rate of food pheromones.", Gh2Input.Number(0.005), Access.Item, Requirement.MayBeMissing);
            adder.AddNumber("Base Pheromones Diffuse Rate", "baseDiffuse", "Diffusion rate of pheromones guiding ants toward base.", Gh2Input.Number(0.1), Access.Item, Requirement.MayBeMissing);
            adder.AddNumber("Base Decay Rate", "baseDecay", "Decay rate of base pheromones.", Gh2Input.Number(0.01), Access.Item, Requirement.MayBeMissing);
            adder.AddNumber("Falloff", "falloff", "Shared food and base pheromone falloff from zero to one.", Gh2Input.Number(0), Access.Item, Requirement.MayBeMissing);
            adder.AddInteger("Diffuse Range", "range", "Range of ant pheromone diffusion.", Gh2Input.Integer(1), Access.Item, Requirement.MayBeMissing);
        }

        protected override void AddOutputs(OutputAdder adder)
        {
            adder.AddText("Voxel Settings", "voxelSettings", "Settings for ant pheromone fields.", Access.Twig);
        }

        protected override void Process(IDataAccess access)
        {
            access.GetItem(0, out double foodDiffuse);
            access.GetItem(1, out double foodDecay);
            access.GetItem(2, out double baseDiffuse);
            access.GetItem(3, out double baseDecay);
            access.GetItem(4, out double falloff);
            access.GetItem(5, out int range);
            if (double.IsNaN(falloff) || falloff < 0) falloff = 0;
            if (falloff > 1) falloff = 1;
            access.SetTwig(0, new[]
            {
                "VoxelSettingsAnt " + foodDiffuse + " " + foodDecay + " " + baseDiffuse + " " + baseDecay + " " + range + " " + falloff
            }, null, null);
        }
    }

    [IoId("1f8d25a7-4d42-1075-4dd0-c244ecf5db72")]
    public sealed class Gh2ParticleSettingsAntSlime : NucleiGh2Component
    {
        public Gh2ParticleSettingsAntSlime() : base(new Nomen("Particle Settings Slime Ant Interaction", "Particle Settings Slime Ant Interaction", "N5", "Particles")) { }
        public Gh2ParticleSettingsAntSlime(IReader reader) : base(reader) { }

        protected override void AddInputs(InputAdder adder)
        {
            adder.AddNumber("Slime -> Ant Food", "slime ~ antFood", "Interaction between slime particles and ant food pheromones.", Gh2Input.Number(0.5), Access.Item, Requirement.MustExist);
            adder.AddNumber("Slime -> Ant Base", "slime ~ antBase", "Interaction between slime particles and ant base pheromones.", Gh2Input.Number(0.5), Access.Item, Requirement.MustExist);
            adder.AddNumber("Ant -> Slime", "ant ~ slime", "Interaction between ant particles and slime chemoattractants.", Gh2Input.Number(0.5), Access.Item, Requirement.MustExist);
        }

        protected override void AddOutputs(OutputAdder adder)
        {
            adder.AddText("Interaction Settings", "interactionSettings", "Settings controlling species interactions.", Access.Twig);
        }

        protected override void Process(IDataAccess access)
        {
            access.GetItem(0, out double slimeAntFood);
            access.GetItem(1, out double slimeAntBase);
            access.GetItem(2, out double antSlime);
            access.SetTwig(0, new[]
            {
                "SpeciesInteractionSettings " + slimeAntFood + " " + slimeAntBase + " " + antSlime
            }, null, null);
        }
    }
}
