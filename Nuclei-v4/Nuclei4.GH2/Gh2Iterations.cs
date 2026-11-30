using Grasshopper2.Components;
using Grasshopper2.Parameters;
using Grasshopper2.UI;
using GrasshopperIO;

namespace Nuclei4.GH2
{
    /// <summary>Creates the V4 solver iteration limit settings token.</summary>
    [IoId("117cfcd7-ca25-4b01-8d76-688e2661ebb6")]
    public sealed class Gh2Iterations : NucleiGh2Component
    {
        public Gh2Iterations()
            : base(new Nomen("Nuclei4 Solver Iterations", "Iterations", "Nuclei", "Solver")) { }
        public Gh2Iterations(IReader reader) : base(reader) { }

        protected override void AddInputs(InputAdder adder)
        {
            adder.AddInteger("Iterations", "iterations", "Maximum number of iterations.", Gh2Input.Integer(1), Access.Item, Requirement.MayBeMissing);
        }

        protected override void AddOutputs(OutputAdder adder)
        {
            adder.AddText("Solver Settings", "solverSettings", "Settings for Solver GPU.", Access.Twig);
        }

        protected override void Process(IDataAccess access)
        {
            access.GetItem(0, out int iterations);
            access.SetTwig(0, new[] { "SolverSettings " + iterations }, null, null);
        }
    }
}
