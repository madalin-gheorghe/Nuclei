using System;
using System.Linq;
using Grasshopper2.Components;
using Grasshopper2.Doc;
using Grasshopper2.Parameters;
using Grasshopper2.UI;
using GrasshopperIO;

namespace Nuclei5.GH2;

[IoId("d20d11cb-3c61-eaa3-57fc-2ec439048d3c")]
public sealed class BrainSetup : NucleiGh2Component
{
    private readonly Guid setupId = Guid.NewGuid();
    public BrainSetup() : base(new Nomen("Nuclei Setup", "Setup", "N5", "Experiment")) { }
    public BrainSetup(IReader reader) : base(reader) { }
    protected override void AddInputs(InputAdder a)
    {
        a.AddGeneric("Voxels", "voxels", "Optional voxel field.", Access.Item, Requirement.MayBeMissing);
        a.AddGeneric("Particles", "particles", "Particle groups for this simulation.", Access.Tree, Requirement.MustExist);
        a.AddText("Solver Settings", "settings", "Settings for this simulation.", Access.Tree, Requirement.MayBeMissing);
    }
    protected override void AddOutputs(OutputAdder a) => a.AddGeneric("Simulation", "sim", "Simulation setup.", Access.Item);
    protected override void Process(IDataAccess a)
    {
        var voxels = Gh2DataAccess.GetVoxelField(a, 0, 1.0);
        var groups = Gh2DataAccess.GetTreeItems<ParticleGroup>(a, 1);
        var settings = Gh2DataAccess.GetTreeItems<string>(a, 2);
        if (groups.Length == 0) { a.AddMessage(Message.Error("Brain input or simulation", "Connect at least one particle group.")); return; }
        a.SetItem(0, new SlimeAntSetupData { Id = setupId, Voxels = voxels, Groups = groups,
            Settings = SolverGpuSettings.FromStrings(settings), InputSignature = SlimeAntInputSignature.Compute(voxels, groups, settings) });
    }
}

[IoId("4af2a011-5a66-a98d-4f25-a15499f8d759")]
public sealed class BrainFieldReference : NucleiGh2Component
{
    public BrainFieldReference() : base(new Nomen("Field Reference", "Field", "N5", "Experiment")) { }
    public BrainFieldReference(IReader reader) : base(reader) { }
    protected override void AddInputs(InputAdder a)
    {
        a.AddGeneric("Simulation", "sim", "Slime setup.", Access.Item, Requirement.MustExist);
        a.AddText("Field", "field", "Slime chemoattractant.", Access.Item, Requirement.MayBeMissing);
    }
    protected override void AddOutputs(OutputAdder a) => a.AddGeneric("Field", "field", "Source field.", Access.Item);
    protected override void Process(IDataAccess a)
    {
        a.GetItem(0, out object setup);
        bool hasField = a.GetItem(1, out string field);
        if (setup is not SlimeAntSetupData source || (hasField && !string.Equals(field, "Slime chemoattractant", StringComparison.OrdinalIgnoreCase)))
        { a.AddMessage(Message.Error("Brain input or simulation", "Connect a slime Setup and select Slime chemoattractant.")); return; }
        a.SetItem(0, new SlimeAntFieldData { SourceId = source.Id });
    }
}

[IoId("833a8716-e845-8897-8689-a8604ce34739")]
public sealed class BrainFormula : NucleiGh2Component
{
    public BrainFormula() : base(new Nomen("GPU Formula", "Formula", "N5", "Experiment")) { }
    public BrainFormula(IReader reader) : base(reader) { }
    protected override void AddInputs(InputAdder a)
    {
        a.AddGeneric("A", "A", "Slime field reference.", Access.Item, Requirement.MustExist);
        a.AddNumber("Gain", "gain", "Scale from zero to one.", Gh2Input.Number(0.1), Access.Item, Requirement.MustExist);
    }
    protected override void AddOutputs(OutputAdder a) => a.AddGeneric("Result", "result", "Scaled field description.", Access.Item);
    protected override void Process(IDataAccess a)
    {
        a.GetItem(0, out object field);
        a.GetItem(1, out double gain);
        if (field is not SlimeAntFieldData source || !double.IsFinite(gain) || gain < 0 || gain > 1)
        { a.AddMessage(Message.Error("Brain input or simulation", "Connect a Field Reference and set Gain from zero to one.")); return; }
        a.SetItem(0, new SlimeAntFormulaData { Input = source, Gain = gain });
    }
}

[IoId("33b64abb-a508-8f3e-f78b-e333a559a7fd")]
public sealed class BrainApplyField : NucleiGh2Component
{
    public BrainApplyField() : base(new Nomen("Apply Field", "Apply Field", "N5", "Experiment")) { }
    public BrainApplyField(IReader reader) : base(reader) { }
    protected override void AddInputs(InputAdder a)
    {
        a.AddGeneric("Value", "value", "GPU Formula result.", Access.Item, Requirement.MustExist);
        a.AddGeneric("Target", "target", "Choose the destination Setup by connecting it here.", Access.Item, Requirement.MustExist);
        a.AddText("Field", "field", "Food field.", Access.Item, Requirement.MayBeMissing);
        a.AddText("Mode", "mode", "Add.", Access.Item, Requirement.MayBeMissing);
    }
    protected override void AddOutputs(OutputAdder a) => a.AddGeneric("Recipe", "recipe", "GPU transfer recipe.", Access.Item);
    protected override void Process(IDataAccess a)
    {
        a.GetItem(0, out object value);
        a.GetItem(1, out object target);
        bool hasField = a.GetItem(2, out string field);
        bool hasMode = a.GetItem(3, out string mode);
        if (value is not SlimeAntFormulaData formula || target is not SlimeAntSetupData setup ||
            (hasField && !string.Equals(field, "Food", StringComparison.OrdinalIgnoreCase) && !string.Equals(field, "Remaining food", StringComparison.OrdinalIgnoreCase)) ||
            (hasMode && !string.Equals(mode, "Add", StringComparison.OrdinalIgnoreCase)))
        { a.AddMessage(Message.Error("Brain input or simulation", "Connect a GPU Formula and ant Setup and choose Food / Add.")); return; }
        a.SetItem(0, new SlimeAntRecipeData { Formula = formula, TargetId = setup.Id, TargetKey = SlimeAntFieldKey.Food });
    }
}

[IoId("c56e7ff3-b896-abec-ba19-0a717692c5d5")]
public sealed class BrainSolver : NucleiGh2Component
{
    private SlimeAntBrainSolver session;
    public BrainSolver() : base(new Nomen("Brain Solver", "Brain", "N5", "Experiment")) { Configure(); }
    public BrainSolver(IReader reader) : base(reader) { Configure(); }
    private void Configure()
    {
        Threading = ThreadingState.SingleThreaded;
        DocumentChanged += (_, _) => { if (Document == null) { session?.DisposeSessions(); session = null; } };
    }
    protected override void AddInputs(InputAdder a)
    {
        a.AddBoolean("Reset", "reset", "Reset both simulations while true.", Access.Item, Requirement.MayBeMissing);
        a.AddGeneric("Simulations", "sim", "Slime and ant setups.", Access.Tree, Requirement.MustExist);
        a.AddGeneric("Recipes", "recipes", "Slime to Food recipe.", Access.Tree, Requirement.MustExist);
    }
    protected override void AddOutputs(OutputAdder a)
    {
        a.AddText("Status", "status", "Completed paired steps or error.", Access.Item);
        a.AddGeneric("Slime Particles", "slime", "Current slime particles.", Access.Item);
        a.AddGeneric("Ant Particles", "ants", "Current ant particles.", Access.Item);
        a.AddGeneric("Fields", "fields", "Voxel fields in order: slime, ants.", Access.Twig);
    }
    protected override void Process(IDataAccess a)
    {
        a.GetItem(0, out bool reset);
        var simulations = Gh2DataAccess.GetTreeItems<object>(a, 1).ToList();
        var recipes = Gh2DataAccess.GetTreeItems<object>(a, 2).ToList();
        session ??= new SlimeAntBrainSolver();
        const GpuStepDemand demand = GpuStepDemand.SynchronizeParticles | GpuStepDemand.SynchronizeVoxels;
        string status = session.Advance(simulations, recipes, reset, demand, demand);
        a.SetItem(0, status);
        if (!status.StartsWith("Completed paired steps:", StringComparison.Ordinal)) { a.AddMessage(Message.Error("Brain input or simulation", status)); return; }
        if (session.SlimeParticles != null) a.SetItem(1, session.SlimeParticles);
        if (session.AntParticles != null) a.SetItem(2, session.AntParticles);
        a.SetTwig(3, session.Fields, null, null);
    }
}
