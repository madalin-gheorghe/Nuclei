using System;
using Grasshopper2.Components;
using Grasshopper2.Parameters;
using Grasshopper2.UI;
using GrasshopperIO;

namespace Nuclei4.GH2
{
    /// <summary>Creates the V4 particle death settings string.</summary>
    [IoId("b8f690ec-1e23-46c8-8fa4-4d3369cacfdf")]
    public sealed class Gh2ParticleDeathSettings : NucleiGh2Component
    {
        public Gh2ParticleDeathSettings()
            : base(new Nomen("Particle Death Settings", "Particle Death Settings", "Nuclei", "Particles")) { }
        public Gh2ParticleDeathSettings(IReader reader) : base(reader) { }

        protected override void AddInputs(InputAdder adder)
        {
            var die = adder.AddBoolean("Die", "die", "Enable age and neighbor-count based particle death.", Access.Item, Requirement.MustExist);
            die.Set(new[] { false });
            adder.AddInteger("Minimum Age", "minAge", "Minimum particle age before it can die.", Gh2Input.Integer(10), Access.Item, Requirement.MustExist);
            adder.AddInteger("Die Range", "dieRange", "Neighbor search range for death decisions.", Gh2Input.Integer(3), Access.Item, Requirement.MustExist);
            adder.AddInteger("Minimum Neighbours", "minN", "Minimum neighboring-particle count.", Gh2Input.Integer(0), Access.Item, Requirement.MustExist);
            adder.AddInteger("Maximum Neighbours", "maxN", "Maximum neighboring-particle count.", Gh2Input.Integer(10), Access.Item, Requirement.MustExist);
            adder.AddInteger("Frequency", "dieFrequency", "Evaluate death once every X solver iterations.", Gh2Input.Integer(5), Access.Item, Requirement.MustExist);
        }

        protected override void AddOutputs(OutputAdder adder)
        {
            adder.AddText("Death Settings", "dieSettings", "V4 settings for particle death.", Access.Twig);
        }

        protected override void Process(IDataAccess access)
        {
            access.GetItem(0, out bool enabled);
            access.GetItem(1, out int minimumAge);
            access.GetItem(2, out int range);
            access.GetItem(3, out int minimumNeighbours);
            access.GetItem(4, out int maximumNeighbours);
            access.GetItem(5, out int frequency);
            access.SetTwig(0, new[] { Format(enabled, minimumAge, range, minimumNeighbours, maximumNeighbours, frequency) }, null, null);
        }

        internal static string Format(bool enabled, int minimumAge, int range, int minimumNeighbours, int maximumNeighbours, int frequency) =>
            "DeathSettings " + enabled.ToString() + " " + minimumAge.ToString() + " " + range + " " + minimumNeighbours + " " + maximumNeighbours + " " + frequency;
    }

    /// <summary>Creates the V4 particle division settings string.</summary>
    [IoId("7e505abb-dc4f-4226-a922-f92e25ab70da")]
    public sealed class Gh2ParticleDivisionSettings : NucleiGh2Component
    {
        public Gh2ParticleDivisionSettings()
            : base(new Nomen("Particle Division Settings", "Particle Division Settings", "Nuclei", "Particles")) { }
        public Gh2ParticleDivisionSettings(IReader reader) : base(reader) { }

        protected override void AddInputs(InputAdder adder)
        {
            var divide = adder.AddBoolean("Divide", "divide", "Enable age and neighbor-count based particle division.", Access.Item, Requirement.MustExist);
            divide.Set(new[] { false });
            adder.AddInteger("Minimum Age", "minAge", "Minimum particle age before it can divide.", Gh2Input.Integer(10), Access.Item, Requirement.MustExist);
            adder.AddInteger("Division Range", "divRange", "Neighbor search range for division decisions.", Gh2Input.Integer(3), Access.Item, Requirement.MustExist);
            adder.AddInteger("Minimum Neighbours", "minN", "Minimum neighboring-particle count.", Gh2Input.Integer(0), Access.Item, Requirement.MustExist);
            adder.AddInteger("Maximum Neighbours", "maxN", "Maximum neighboring-particle count.", Gh2Input.Integer(10), Access.Item, Requirement.MustExist);
            adder.AddInteger("Frequency", "divFrequency", "Evaluate division once every X solver iterations.", Gh2Input.Integer(5), Access.Item, Requirement.MustExist);
        }

        protected override void AddOutputs(OutputAdder adder)
        {
            adder.AddText("Division Settings", "divSettings", "V4 settings for particle division.", Access.Twig);
        }

        protected override void Process(IDataAccess access)
        {
            access.GetItem(0, out bool enabled);
            access.GetItem(1, out int minimumAge);
            access.GetItem(2, out int range);
            access.GetItem(3, out int minimumNeighbours);
            access.GetItem(4, out int maximumNeighbours);
            access.GetItem(5, out int frequency);
            access.SetTwig(0, new[] { Format(enabled, minimumAge, range, minimumNeighbours, maximumNeighbours, frequency) }, null, null);
        }

        internal static string Format(bool enabled, int minimumAge, int range, int minimumNeighbours, int maximumNeighbours, int frequency) =>
            "DivisionSettings " + enabled.ToString() + " " + minimumAge.ToString() + " " + range + " " + minimumNeighbours + " " + maximumNeighbours + " " + frequency;
    }

    /// <summary>Creates the V4 bounded/random population settings string.</summary>
    [IoId("0224814f-9543-481b-9ec0-5f206c39b408")]
    public sealed class Gh2ParticlePopulationSettings : NucleiGh2Component
    {
        public Gh2ParticlePopulationSettings()
            : base(new Nomen("Particle Population Settings", "Particle Population Settings", "Nuclei", "Particles")) { }
        public Gh2ParticlePopulationSettings(IReader reader) : base(reader) { }

        protected override void AddInputs(InputAdder adder)
        {
            adder.AddInteger("Minimum Population", "minPop", "Minimum particle population.", Gh2Input.Integer(100), Access.Item, Requirement.MayBeMissing);
            adder.AddInteger("Maximum Population", "maxPop", "Maximum particle population.", Gh2Input.Integer(20000), Access.Item, Requirement.MayBeMissing);
            adder.AddNumber("Random Division", "randomDiv", "Independent division probability per particle at each population update (0 to 1).", Gh2Input.Number(0), Access.Item, Requirement.MayBeMissing);
            adder.AddNumber("Random Death", "randomDie", "Independent removal probability per particle at each population update (0 to 1).", Gh2Input.Number(0), Access.Item, Requirement.MayBeMissing);
            adder.AddInteger("Frequency", "frequency", "Apply random population changes once every X solver iterations.", Gh2Input.Integer(1), Access.Item, Requirement.MayBeMissing);
        }

        protected override void AddOutputs(OutputAdder adder)
        {
            adder.AddText("Population Settings", "populationSettings", "V4 settings for bounded and random population changes.", Access.Twig);
        }

        protected override void Process(IDataAccess access)
        {
            access.GetItem(0, out int minimumPopulation);
            access.GetItem(1, out int maximumPopulation);
            access.GetItem(2, out double randomDivision);
            access.GetItem(3, out double randomDeath);
            access.GetItem(4, out int frequency);
            access.SetTwig(0, new[] { Format(minimumPopulation, maximumPopulation, randomDivision, randomDeath, frequency) }, null, null);
        }

        internal static string Format(int minimumPopulation, int maximumPopulation, double randomDivision, double randomDeath, int frequency)
        {
            randomDivision = ClampProbability(randomDivision);
            randomDeath = ClampProbability(randomDeath);
            if (frequency < 1) frequency = 1;
            return "PopulationSettings " + minimumPopulation + " " + maximumPopulation + " " + randomDivision + " " + randomDeath + " " + frequency;
        }

        static double ClampProbability(double value)
        {
            if (double.IsNaN(value) || value < 0) return 0;
            if (double.IsPositiveInfinity(value) || value > 1) return 1;
            return value;
        }
    }
}
