using System.Linq;
using Grasshopper.Kernel.Data;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Types;
using Grasshopper.Kernel.Parameters;
using Grasshopper.Kernel.Special;
using Grasshopper.GUI;
using Grasshopper.GUI.Canvas;
using Grasshopper.Kernel.Attributes;
using System.Globalization;
using System.Text.RegularExpressions;
using GH_IO.Serialization;
using Rhino.Geometry;
using Vortice.Direct3D11;
using static Nuclei5.ParticleGroup;

namespace Nuclei5
{
    // These are descriptions of one experimental graph. The Brain owns all
    // mutable engine state; ordinary Grasshopper recomputes only rebuild recipes.
    internal sealed class SlimeAntSetupData
    {
        internal Guid Id;
        internal VoxelField Voxels;
        internal ParticleGroup[] Groups;
        internal SolverGpuSettings Settings;
        internal long InputSignature;
    }

    internal enum SlimeAntFieldKey { SlimeDensity, AntBasePheromone, Food, SpeedMultiplier, AntFoodPheromone, MinimumDensity, MaximumDensity, Speed, SensorDistance, SensorAngle, RotationAngle, RdA, RdB, RdFeed, RdKill,
        RdDa, RdDb, RdReaction, RdActivity, RdObstacle, RdAngle, RdStrength, RdVelocityX, RdVelocityY, ParticleVelocityX, ParticleVelocityY }
    internal enum SlimeAntFieldKind { Scalar, Vector }
    internal enum SlimeAntFormulaOperation { Multiply, RemapAntBase }
    internal enum SlimeAntWriteMode { Add, Set, Subtract }

    internal sealed class BrainSetup
    {
        internal readonly SlimeAntSetupData Particle;
        internal readonly RdSetupData ReactionDiffusion;
        internal Guid Id => Particle?.Id ?? ReactionDiffusion.Id;
        internal long Signature => Particle?.InputSignature ?? ReactionDiffusion.InputSignature;

        BrainSetup(SlimeAntSetupData particle, RdSetupData reactionDiffusion)
        {
            Particle = particle;
            ReactionDiffusion = reactionDiffusion;
        }

        internal static BrainSetup From(object value)
        {
            var particle = SlimeAntCanvasData.Get<SlimeAntSetupData>(value);
            var rd = SlimeAntCanvasData.Get<RdSetupData>(value);
            return particle == null && rd == null ? null : new BrainSetup(particle, rd);
        }
    }

    internal sealed class SlimeAntFieldData
    {
        internal Guid SourceId;
        internal SlimeAntFieldKey Key;
        internal SlimeAntFieldKind Kind;
    }

    internal sealed class SlimeAntFormulaData
    {
        internal SlimeAntFieldData Input;
        internal SlimeAntFormulaOperation Operation;
        internal double Gain;
        internal string Code;
        internal (SlimeAntFieldData Field, int Delay, float Scalar)[] Bindings;
        internal float SpeedMinimum = 0.5f;
        internal float SpeedScale = 1.5f;
    }

    internal sealed class SlimeAntRecipeData
    {
        internal SlimeAntFormulaData Formula;
        internal Guid TargetId;
        internal SlimeAntFieldKey TargetKey;
        internal SlimeAntWriteMode Mode;
        internal bool StageOnChange;
    }

    internal static class SlimeAntCanvasData
    {
        internal static T Get<T>(object value) where T : class
        {
            GH_ObjectWrapper wrapper = value as GH_ObjectWrapper;
            if (wrapper != null) value = wrapper.Value;
            IGH_Goo goo = value as IGH_Goo;
            if (goo != null && !(value is T)) value = goo.ScriptVariable();
            return value as T;
        }

        internal static object Wrap(object value) { return new GH_ObjectWrapper(value); }
    }

    public sealed class SlimeAntSetup : GH_Component
    {
        public override GH_Exposure Exposure => GH_Exposure.hidden;
        public SlimeAntSetup() : base("Nuclei Setup", "Setup", "One independent slime or ant engine input", "Nuclei5", " Experiment") { }
        protected override void RegisterInputParams(GH_InputParamManager p)
        {
            p.AddGenericParameter("Voxels", "voxels", "Optional voxel maps. One connected grid supplies both setups. If both are connected, their dimensions and cell size must match.", GH_ParamAccess.item);
            p[0].Optional = true;
            p.RegisterParam(new ParticleGroupParameter(), "Particles", "particles", "One or more particle groups");
            p[1].Access = GH_ParamAccess.list;
            p[1].DataMapping = GH_DataMapping.Flatten;
            p.AddTextParameter("Solver Settings", "settings", "Existing solver settings tokens", GH_ParamAccess.list);
            p[2].Optional = true;
            p[2].DataMapping = GH_DataMapping.Flatten;
        }
        protected override void RegisterOutputParams(GH_OutputParamManager p)
        {
            p.AddGenericParameter("Simulation", "sim", "Setup identity and initial inputs", GH_ParamAccess.item);
        }
        protected override void SolveInstance(IGH_DataAccess da)
        {
            VoxelField voxels;
            VoxelFieldAccess.TryGet(da, 0, 1.0, out voxels);
            var groups = new List<ParticleGroup>();
            da.GetDataList(1, groups);
            if (groups.Count == 0)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Connect at least one particle group.");
                return;
            }
            var settings = new List<string>();
            da.GetDataList(2, settings);
            da.SetData(0, SlimeAntCanvasData.Wrap(new SlimeAntSetupData
            {
                Id = InstanceGuid,
                Voxels = voxels,
                Groups = groups.ToArray(),
                Settings = SolverGpuSettings.FromStrings(settings),
                InputSignature = SlimeAntInputSignature.Compute(voxels, groups, settings)
            }));
        }
        protected override Bitmap Icon { get { return null; } }
        public override Guid ComponentGuid { get { return new Guid("d20d11cb-3c61-eaa3-57fc-2ec439048d3c"); } }
    }

    internal static class SlimeAntInputSignature
    {
        internal static long Compute(VoxelField field, IList<ParticleGroup> groups, IList<string> settings)
        {
            unchecked
            {
                long hash = 1469598103934665603L;
                void Add(long value) { hash = (hash ^ value) * 1099511628211L; }
                void AddDouble(double value) { Add(BitConverter.DoubleToInt64Bits(value)); }
                Add(field != null ? field.Data.ContentSignature() : 0);
                foreach (ParticleGroup group in groups)
                {
                    Add(group.ant ? 1 : 0);
                    AddDouble(group.speed); AddDouble(group.sensorDistance); Add(group.sensorAngle);
                    Add(group.rotationAngle); AddDouble(group.depositValue);
                    AddDouble(group.wanderFrequency); AddDouble(group.baseWanderFrequency);
                    Add(group.particles != null ? group.particles.Count : 0);
                    Add(group.SpawnSignature);
                    Add(group.SourceIteration);
                    Add(group.SourceId.GetHashCode());
                }
                foreach (string value in settings)
                    foreach (char character in value ?? string.Empty) Add(character);
                return hash;
            }
        }
    }

    public sealed class SlimeAntFieldReference : GH_Component
    {
        const string SlimeField = "Slime chemoattractant";
        const string AntField = "Ant base pheromones";
        const string AntFoodField = "Ant food pheromones";
        const string FoodField = "Food";
        const string VelocityX = "Velocity X";
        const string VelocityY = "Velocity Y";
        string[] availableFields = Array.Empty<string>();
        string displayedField;

        Guid generatedPicker;

        public SlimeAntFieldReference() : base("Field Reference", "Field", "Reference the last completed field of a setup", "Nuclei5", " Experiment") { }
        protected override void RegisterInputParams(GH_InputParamManager p)
        {
            p.AddGenericParameter("Simulation", "sim", "Source setup", GH_ParamAccess.item);
            p.AddTextParameter("Field", "field", "Select one field using a Grasshopper Value List.", GH_ParamAccess.item, "Slime chemoattractant");
        }
        protected override void RegisterOutputParams(GH_OutputParamManager p)
        {
            p.AddGenericParameter("Field", "field", "Source field reference", GH_ParamAccess.item);
        }
        protected override void SolveInstance(IGH_DataAccess da)
        {
            object value = null;
            string field = "Slime chemoattractant";
            da.GetData(0, ref value);
            da.GetData(1, ref field);
            var setup = BrainSetup.From(value);
            availableFields = Array.Empty<string>();
            if (setup?.ReactionDiffusion != null) availableFields = SlimeAntTargetMaps.Rd.Take(2).Select(map => map.Name).ToArray();
            else
            {
                bool? ants = SlimeAntTargetMaps.IsAnts(setup?.Particle);
                if (ants == true) availableFields = new[] { AntField, AntFoodField, FoodField, VelocityX, VelocityY };
                else if (ants == false) availableFields = new[] { SlimeField, FoodField, VelocityX, VelocityY };
            }
            if (Params.Input[1].SourceCount == 0 && availableFields.Length > 0
                && !availableFields.Contains(field, StringComparer.OrdinalIgnoreCase))
                field = availableFields[0];
            displayedField = availableFields.Length == 0 ? null : field;
            RefreshPicker();
            if (!availableFields.Contains(field, StringComparer.OrdinalIgnoreCase))
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Select a field from the connected Setup.");
                return;
            }
            var sourceKey = setup.ReactionDiffusion != null
                ? SlimeAntTargetMaps.Rd.First(map => string.Equals(field, map.Name, StringComparison.OrdinalIgnoreCase)).Key
                : string.Equals(field, VelocityX, StringComparison.OrdinalIgnoreCase) ? SlimeAntFieldKey.ParticleVelocityX
                : string.Equals(field, VelocityY, StringComparison.OrdinalIgnoreCase) ? SlimeAntFieldKey.ParticleVelocityY
                : string.Equals(field, SlimeField, StringComparison.OrdinalIgnoreCase) ? SlimeAntFieldKey.SlimeDensity
                : string.Equals(field, AntField, StringComparison.OrdinalIgnoreCase) ? SlimeAntFieldKey.AntBasePheromone
                : string.Equals(field, FoodField, StringComparison.OrdinalIgnoreCase) ? SlimeAntFieldKey.Food
                : SlimeAntFieldKey.AntFoodPheromone;
            da.SetData(0, SlimeAntCanvasData.Wrap(new SlimeAntFieldData { SourceId = setup.Id, Key = sourceKey }));
        }

        void RefreshPicker()
        {
            var input = Params.Input[1];
            if (availableFields.Length == 0 || (input.SourceCount != 0 &&
                !(input.SourceCount == 1 && input.Sources[0] is GH_ValueList existing && existing.InstanceGuid == generatedPicker))) return;
            var choices = availableFields;
            if (input.SourceCount == 1 && ((GH_ValueList)input.Sources[0]).ListItems.Select(item => item.Name).SequenceEqual(choices)) return;
            OnPingDocument()?.ScheduleSolution(1, document =>
            {
                if (OnPingDocument() != document || !availableFields.SequenceEqual(choices)) return;
                GH_ValueList list;
                if (input.SourceCount == 0)
                {
                    list = new GH_ValueList { NickName = "Field", ListMode = GH_ValueListMode.DropDown };
                    list.CreateAttributes();
                    list.Attributes.Pivot = new PointF(Attributes.Bounds.Left - 160, Attributes.Pivot.Y + 70);
                    document.AddObject(list, false);
                    generatedPicker = list.InstanceGuid;
                }
                else if (input.SourceCount == 1 && input.Sources[0] is GH_ValueList owned && owned.InstanceGuid == generatedPicker)
                    list = owned;
                else return;
                list.ListItems.Clear();
                string selected = choices.Contains(displayedField) ? displayedField : choices[0];
                foreach (string field in choices)
                    list.ListItems.Add(new GH_ValueListItem(field, "\"" + field + "\"") { Selected = field == selected });
                if (input.SourceCount == 0) input.AddSource(list);
                list.ExpireSolution(false);
            });
        }

        public override bool Write(GH_IWriter writer)
        {
            if (generatedPicker != Guid.Empty) writer.SetGuid("GeneratedFieldPicker", generatedPicker);
            return base.Write(writer);
        }

        public override bool Read(GH_IReader reader)
        {
            if (reader.ItemExists("GeneratedFieldPicker")) generatedPicker = reader.GetGuid("GeneratedFieldPicker");
            bool read = base.Read(reader);
            Params.Input[1].Description = "Select one field using a Grasshopper Value List.";
            return read;
        }

        protected override Bitmap Icon { get { return null; } }
        public override Guid ComponentGuid { get { return new Guid("4af2a011-5a66-a98d-4f25-a15499f8d759"); } }
    }

    public sealed class SlimeAntGpuFormula : GH_Component, IGH_VariableParameterComponent
    {
        SlimeAntFormulaOperation operation;
        bool legacyPorts;
        string displayedExpression;
        string editorExpression = "A * 0.1";
        static readonly string[] Presets =
        {
            "A * 0.1",
            "(A + B) / 2",
            "max(A - B, 0)",
            "clamp(A * 2, 0, 1)",
            "A > 0.5 ? 1 : 0",
            "A - history(A, 10)",
            SpeedExpression
        };
        const string GainExpression = "A * Gain";
        const string SpeedExpression = "0.5 + 1.5 * clamp(A, 0, 1)";
        const string Number = @"[+-]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][+-]?\d+)?";
        static readonly Regex ScaleExpression = new Regex(@"\AA\*(" + Number + @")\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex RemapExpression = new Regex(@"\A(" + Number + @")\+(" + Number + @")\*clamp\(A,0,1\)\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        static bool TryNumber(string text, out float value)
        {
            return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && !float.IsNaN(value) && !float.IsInfinity(value);
        }

        public SlimeAntGpuFormula() : base("GPU Formula", "Formula", "Apply an expression or preset to the last completed GPU field", "Nuclei5", " Experiment") { ShowExpression(editorExpression); }
        protected override void RegisterInputParams(GH_InputParamManager p)
        {
            p.AddParameter(Variable("A"), "A", "A", "GPU field or finite number", GH_ParamAccess.item);
        }

        static Param_GenericObject Variable(string name) => new Param_GenericObject
        {
            Name = "Variable", NickName = name, Description = "A GPU field or finite number. Rename this input to change its formula symbol.",
            Access = GH_ParamAccess.item, Optional = true
        };

        public bool CanInsertParameter(GH_ParameterSide side, int index) =>
            side == GH_ParameterSide.Input && (!legacyPorts || index >= 3) && Params.Input.Count < GpuRecipeExpression.MaximumInputs;

        public bool CanRemoveParameter(GH_ParameterSide side, int index) =>
            side == GH_ParameterSide.Input && (!legacyPorts || index >= 3) && Params.Input.Count > 1;

        public IGH_Param CreateParameter(GH_ParameterSide side, int index)
        {
            var names = new HashSet<string>(Params.Input.Select(input => input.NickName), StringComparer.OrdinalIgnoreCase);
            for (char symbol = 'A'; symbol <= 'Z'; symbol++)
                if (!names.Contains(symbol.ToString())) return Variable(symbol.ToString());
            return null;
        }

        public bool DestroyParameter(GH_ParameterSide side, int index) => true;
        public void VariableParameterMaintenance() { }

        protected override void RegisterOutputParams(GH_OutputParamManager p)
        {
            p.AddGenericParameter("Result", "result", "Scaled GPU field description", GH_ParamAccess.item);
        }
        protected override void SolveInstance(IGH_DataAccess da)
        {
            if (!legacyPorts)
            {
                SolveExpression(da, editorExpression ?? "A * 0.1");
                return;
            }
            object value = null;
            double gain = 0.1;
            da.GetData(0, ref value);
            da.GetData(1, ref gain);
            var source = SlimeAntCanvasData.Get<SlimeAntFieldData>(value);
            string expression = null;
            da.GetData(2, ref expression);
            if (string.IsNullOrWhiteSpace(expression) && editorExpression != null) expression = editorExpression;
            if (source == null || double.IsNaN(gain) || double.IsInfinity(gain) || gain < 0 || gain > 1)
            {
                SolveExpression(da, expression ?? (operation == SlimeAntFormulaOperation.RemapAntBase ? SpeedExpression : GainExpression));
                return;
            }
            var formula = new SlimeAntFormulaData { Input = source, Operation = operation, Gain = gain };
            if (!string.IsNullOrWhiteSpace(expression))
            {
                string compact = Regex.Replace(expression, @"\s+", "").Replace('×', '*');
                var scale = ScaleExpression.Match(compact);
                var remap = RemapExpression.Match(compact);
                if (string.Equals(compact, "A*Gain", StringComparison.OrdinalIgnoreCase))
                    formula.Operation = SlimeAntFormulaOperation.Multiply;
                else if (scale.Success && TryNumber(scale.Groups[1].Value, out float factor) && factor >= 0 && factor <= 1)
                {
                    formula.Operation = SlimeAntFormulaOperation.Multiply;
                    formula.Gain = factor;
                }
                else if (remap.Success && TryNumber(remap.Groups[1].Value, out float offset)
                    && TryNumber(remap.Groups[2].Value, out float slope) && offset >= 0 && offset + slope >= 0
                    && !float.IsInfinity(offset + slope))
                {
                    formula.Operation = SlimeAntFormulaOperation.RemapAntBase;
                    formula.SpeedMinimum = offset;
                    formula.SpeedScale = slope;
                }
                else
                {
                    SolveExpression(da, expression);
                    return;
                }
            }
            ShowExpression(expression ?? (operation == SlimeAntFormulaOperation.RemapAntBase ? SpeedExpression : GainExpression));
            da.SetData(0, SlimeAntCanvasData.Wrap(formula));
        }

        void SolveExpression(IGH_DataAccess da, string expression)
        {
            ShowExpression(expression);
            var inputs = ExpressionInputs();
            try
            {
                var parsed = GpuRecipeExpression.Parse(expression, inputs.Select(ExpressionInputName).ToArray());
                var values = new List<(SlimeAntFieldData Field, int Delay, float Scalar)>();
                foreach (var binding in parsed.Bindings)
                {
                    int input = inputs[binding.Input];
                    object value = null;
                    if (legacyPorts && input == 1)
                    {
                        double gain = 0.1;
                        da.GetData(input, ref gain);
                        value = new GH_Number(gain);
                    }
                    else da.GetData(input, ref value);
                    var field = SlimeAntCanvasData.Get<SlimeAntFieldData>(value);
                    if (field != null && field.Kind == SlimeAntFieldKind.Scalar)
                    {
                        values.Add((field, binding.Delay, 0));
                        continue;
                    }
                    string name = Params.Input[input].NickName;
                    if (binding.Delay != 0) throw new FormatException("history needs a GPU field at input " + name + ".");
                    object data = value is GH_ObjectWrapper wrapper ? wrapper.Value : value;
                    double number = 0;
                    if (data == null || !GH_Convert.ToDouble(data, out number, GH_Conversion.Both)
                        || double.IsNaN(number) || Math.Abs(number) > float.MaxValue)
                        throw new FormatException("Connect a finite number or Field Reference to input " + name + ".");
                    values.Add((null, 0, (float)number));
                }
                da.SetData(0, SlimeAntCanvasData.Wrap(new SlimeAntFormulaData { Code = parsed.Code, Bindings = values.ToArray() }));
            }
            catch (FormatException error)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, error.Message);
            }
        }

        bool CanEdit => !legacyPorts || Params.Input[2].SourceCount == 0;

        int[] ExpressionInputs() => Enumerable.Range(0, Params.Input.Count).Where(i => !legacyPorts || i != 2).ToArray();

        string ExpressionInputName(int index) => legacyPorts && index == 1 ? "Gain" : Params.Input[index].NickName;

        protected override void AppendAdditionalComponentMenuItems(ToolStripDropDown menu)
        {
            base.AppendAdditionalComponentMenuItems(menu);
            Menu_AppendItem(menu, "Edit expression…", (_, __) => EditExpression(), CanEdit);
            var presets = new ToolStripMenuItem("Presets") { Enabled = CanEdit };
            menu.Items.Add(presets);
            foreach (string formula in Presets)
                presets.DropDownItems.Add(formula, null, (_, __) => SetExpression(formula, true));
            if (legacyPorts)
                presets.DropDownItems.Add(GainExpression, null, (_, __) => SetExpression(GainExpression, true));
        }

        public override void CreateAttributes() => m_attributes = new FormulaAttributes(this);

        sealed class FormulaAttributes : GH_ComponentAttributes
        {
            readonly SlimeAntGpuFormula formula;

            internal FormulaAttributes(SlimeAntGpuFormula formula) : base(formula) { this.formula = formula; }

            protected override void Layout()
            {
                base.Layout();
                float width = Math.Max(86, Math.Min(315, 20 + formula.NickName.Length * 6.4f));
                float height = Math.Max(26, 14 * Math.Max(formula.Params.Input.Count, formula.Params.Output.Count) + 6);
                m_innerBounds = new RectangleF(Pivot.X - width / 2, Pivot.Y - height / 2, width, height);
                LayoutInputParams(Owner, m_innerBounds);
                LayoutOutputParams(Owner, m_innerBounds);
                Bounds = LayoutBounds(Owner, m_innerBounds);
            }

            protected override void Render(GH_Canvas canvas, Graphics graphics, GH_CanvasChannel channel)
            {
                base.Render(canvas, graphics, channel);
                if (channel != GH_CanvasChannel.Objects || canvas.Viewport.Zoom < 0.35f) return;
                var panel = ContentBox;
                panel.Inflate(-2, -2);
                var palette = formula.RuntimeMessageLevel == GH_RuntimeMessageLevel.Error ? GH_Palette.Error
                    : formula.RuntimeMessageLevel == GH_RuntimeMessageLevel.Warning ? GH_Palette.Warning : GH_Palette.Normal;
                using (var capsule = GH_Capsule.CreateTextCapsule(panel, panel, palette, formula.NickName,
                    SystemFonts.MessageBoxFont, GH_Orientation.horizontal_center))
                    capsule.Render(graphics, Selected, formula.Locked, false);
            }

            public override GH_ObjectResponse RespondToMouseDoubleClick(GH_Canvas canvas, GH_CanvasMouseEvent mouse)
            {
                if (mouse.Button == MouseButtons.Left && ContentBox.Contains(mouse.CanvasLocation) && formula.CanEdit)
                {
                    formula.EditExpression();
                    return GH_ObjectResponse.Handled;
                }
                return base.RespondToMouseDoubleClick(canvas, mouse);
            }
        }

        void ShowExpression(string expression)
        {
            displayedExpression = expression;
            string label = string.Join(" ", expression.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
            if (label.Length > 52) label = label.Substring(0, 49) + "…";
            if (string.IsNullOrEmpty(label)) label = "GPU Formula";
            if (IconDisplayMode != GH_IconDisplayMode.name) IconDisplayMode = GH_IconDisplayMode.name;
            if (NickName != label) NickName = label;
        }

        void EditExpression()
        {
            string[] variables = ExpressionInputs().Select(ExpressionInputName).ToArray();
            using (var dialog = new GpuFormulaEditor(displayedExpression ?? editorExpression ?? GainExpression, variables))
                if (dialog.ShowDialog(Grasshopper.Instances.DocumentEditor) == DialogResult.OK)
                    SetExpression(dialog.Expression, false);
        }

        void SetExpression(string expression, bool preset)
        {
            if (!CanEdit) return;
            RecordUndoEvent("GPU Formula expression");
            if (preset)
            {
                foreach (string symbol in expression.Contains(" B") ? new[] { "A", "B" } : new[] { "A" })
                    if (!Params.Input.Any(input => string.Equals(symbol, input.NickName, StringComparison.OrdinalIgnoreCase))
                        && Params.Input.Count < GpuRecipeExpression.MaximumInputs)
                        Params.RegisterInputParam(Variable(symbol));
                Params.OnParametersChanged();
            }
            if (legacyPorts)
            {
                var text = (Param_String)Params.Input[2];
                text.PersistentData.Clear();
                text.PersistentData.Append(new GH_String(expression));
                text.ExpireSolution(false);
            }
            editorExpression = expression;
            ShowExpression(expression);
            ExpireSolution(true);
        }

        public override bool Write(GH_IWriter writer)
        {
            writer.SetInt32("FormulaOperation", (int)operation);
            writer.SetBoolean("LegacyFormulaPorts", legacyPorts);
            if (editorExpression != null) writer.SetString("EditorExpression", editorExpression);
            return base.Write(writer);
        }

        public override bool Read(GH_IReader reader)
        {
            legacyPorts = !reader.ItemExists("LegacyFormulaPorts") || reader.GetBoolean("LegacyFormulaPorts");
            editorExpression = reader.ItemExists("EditorExpression") ? reader.GetString("EditorExpression") : null;
            if (reader.ItemExists("FormulaOperation")) operation = (SlimeAntFormulaOperation)reader.GetInt32("FormulaOperation");
            bool hasFixedPorts = legacyPorts && reader.ChunkExists("param_input", 0);
            bool restored = base.Read(reader);
            if (hasFixedPorts)
            {
                foreach (var port in Params.Input.ToArray()) Params.UnregisterInputParameter(port, false);
                foreach (var port in Params.Output.ToArray()) Params.UnregisterOutputParameter(port, false);
                var gain = new Param_Number { Name = "Gain", NickName = "gain", Description = "Numeric multiplier", Access = GH_ParamAccess.item };
                gain.PersistentData.Append(new GH_Number(0.1));
                var ports = new IGH_Param[] { Variable("A"), gain, LegacyExpressionPort() };
                for (int i = 0; i < ports.Length; i++)
                {
                    Params.RegisterInputParam(ports[i]);
                    if (reader.ChunkExists("param_input", i)) ports[i].Read(reader.FindChunk("param_input", i));
                }
                var result = new Param_GenericObject { Name = "Result", NickName = "result", Access = GH_ParamAccess.item };
                Params.RegisterOutputParam(result);
                if (reader.ChunkExists("param_output", 0)) result.Read(reader.FindChunk("param_output", 0));
                Params.OnParametersChanged();
            }
            ShowExpression(editorExpression ?? (legacyPorts ? (operation == SlimeAntFormulaOperation.RemapAntBase ? SpeedExpression : GainExpression) : "A * 0.1"));
            return restored;
        }

        static Param_String LegacyExpressionPort() => new Param_String
        {
            Name = "Expression", NickName = "expr", Description = "Optional wired expression", Access = GH_ParamAccess.item, Optional = true
        };

        protected override Bitmap Icon { get { return null; } }
        public override Guid ComponentGuid { get { return new Guid("833a8716-e845-8897-8689-a8604ce34739"); } }
    }

    public sealed class SimulationResult : GH_Component
    {
        public SimulationResult() : base("Simulation Result", "Result", "Select the completed state of a Setup by its identity", "Nuclei5", " Experiment") { }

        protected override void RegisterInputParams(GH_InputParamManager p)
        {
            p.AddGenericParameter("Fields", "fields", "All fields output by the Brain", GH_ParamAccess.list);
            p[0].DataMapping = GH_DataMapping.Flatten;
            p.AddGenericParameter("Setup", "setup", "Original setup used by the Brain", GH_ParamAccess.item);
        }

        protected override void RegisterOutputParams(GH_OutputParamManager p)
        {
            p.AddGenericParameter("State", "state", "Completed state of the selected setup", GH_ParamAccess.item);
        }

        protected override void SolveInstance(IGH_DataAccess da)
        {
            var fields = new List<object>();
            object value = null;
            if (!da.GetDataList(0, fields) || !da.GetData(1, ref value)) return;
            var setup = BrainSetup.From(value);
            if (setup == null)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Connect the original simulation setup.");
                return;
            }
            foreach (var item in fields)
            {
                var voxels = SlimeAntCanvasData.Get<VoxelField>(item);
                var rd = SlimeAntCanvasData.Get<RdStateData>(item);
                if (voxels?.BrainSetupId != setup.Id && rd?.SetupId != setup.Id) continue;
                da.SetData(0, SlimeAntCanvasData.Wrap((object)voxels ?? rd));
                return;
            }
            AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "The connected Brain has no completed state for this Setup.");
        }

        protected override Bitmap Icon => null;
        public override Guid ComponentGuid => new Guid("14efd0c6-0d46-4768-a66c-a6713bd73a64");
    }

    public sealed partial class SlimeAntBrainSolver : GH_Component
    {

        bool legacyOutputs;
        bool faulted;
        string faultMessage;
        int completedSteps;
        internal Action<int> VerifyRecipePreparation;
        internal Action<Guid> VerifySessionAdvance;
        bool resetApplied;
        long lastVoxelSync;
        GH_Timer fastStartTrigger;
        int fastStartRequest;
        internal int FastStartPulses { get; private set; }
        ID3D11Device sharedDevice;
        ID3D11DeviceContext sharedContext;
        Dictionary<Guid, ParticleSession> sessions = new Dictionary<Guid, ParticleSession>();

        sealed class ParticleSession
        {
            internal SlimeAntSetupData Setup, Initial;
            internal bool Ants => Setup.Groups[0].ant;
            internal SolverGpuInputSnapshot Snapshot;
            internal Gh1GpuSolverOutputSink Sink;
            internal GpuFullSlimeSolverEngine Engine;
            internal int Tick;
        }

        IEnumerable<ParticleSession> OrderedSessions => sessions.Values
            .OrderBy(session => session.Ants).ThenBy(session => session.Setup.Id);

        Dictionary<Guid, ReactionDiffusionSession> rdSessions = new Dictionary<Guid, ReactionDiffusionSession>();

        sealed class ReactionDiffusionSession
        {
            internal RdSetupData Setup, Initial;
            internal GpuRdSession Engine;
            internal GpuFullSlimeSolverEngine FormulaEvaluator;
        }

        int SimulationCount => sessions.Count + rdSessions.Count;

        bool AtLimit(int lookAhead = 0) => sessions.Values.Any(session =>
            completedSteps + lookAhead >= session.Setup.Settings.MaxIterations);

        public SlimeAntBrainSolver() : base("Brain Solver", "Brain", "Advance connected simulations together on Grasshopper Trigger pulses", "Nuclei5", " Experiment")
        {
            SolutionExpired += (_, _) => directExpiration = expiringBrain;
        }
        protected override void RegisterInputParams(GH_InputParamManager p)
        {
            p.AddBooleanParameter("Reset", "reset", "Reset the simulations while true", GH_ParamAccess.item, false);
            p.AddGenericParameter("Simulations", "sim", "Connected simulation setups", GH_ParamAccess.list);
            p[1].DataMapping = GH_DataMapping.Flatten;
            p[1].Optional = true;
            p.AddGenericParameter("Recipes", "recipes", "GPU map recipes for the connected simulations", GH_ParamAccess.list);
            p[2].Optional = true;
            p[2].DataMapping = GH_DataMapping.Flatten;
        }

        protected override void RegisterOutputParams(GH_OutputParamManager p)
        {
            p.AddTextParameter("Status", "status", "Completed steps or actionable error", GH_ParamAccess.item);
            p.AddGenericParameter("Particles", "particles", "Particle populations in order: slime, ants", GH_ParamAccess.list);
            p.AddGenericParameter("Fields", "fields", "Voxel fields in order: slime, ants", GH_ParamAccess.list);
        }

        // Older graphs consume a manual solve that also changes a recipe
        // or reorders the same owners. Newly saved graphs stage these edits.
        bool legacyRecipeClock, opening;

        public override bool Write(GH_IWriter writer)
        {
            writer.SetInt32("BrainClockPolicy", 2);
            return base.Write(writer);
        }

        public override bool Read(GH_IReader reader)
        {
            legacyRecipeClock = !reader.ItemExists("BrainClockPolicy") || reader.GetInt32("BrainClockPolicy") < 2;
            opening = !legacyRecipeClock;
            legacyOutputs = reader.ChunkExists("param_output", 3);
            if (legacyOutputs && Params.Output.Count == 3)
            {
                Params.Output[1].Access = GH_ParamAccess.item;
                var ants = new Param_GenericObject { Name = "Ant Particles", NickName = "ants", Access = GH_ParamAccess.item };
                Params.RegisterOutputParam(ants, 2);
            }
            if (!base.Read(reader)) return false;
            // Legacy archives saved this port as required. A disconnected pair
            // must still solve so its live overlays are released.
            Params.Input[1].Optional = Params.Input[2].Optional = true;
            return true;
        }

        protected override void SolveInstance(IGH_DataAccess da)
        {
            TrackFastStartTrigger(SolverIterationLimit.FindFastStartTrigger(this));
            var inputs = new List<object>();
            var recipes = new List<object>();
            bool reset = false;
            da.GetData(0, ref reset);
            da.GetDataList(1, inputs);
            da.GetDataList(2, recipes);
            if (Params.Input[1].SourceCount == 0 && inputs.Count == 0)
            {
                ReleaseDocumentResources();
                AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "Connect a simulation setup.");
                return;
            }
            int fieldsOutput = legacyOutputs ? 3 : 2;
            GpuStepDemand fields = Params.Output[fieldsOutput].Recipients.Count > 0 ? GpuStepDemand.SynchronizeVoxels : GpuStepDemand.None;
            // Give fast automatic triggers a lower-cost frame between voxel
            // refreshes. Manual solves and short iteration runs stay synchronous.
            bool fastTimer = SolverIterationLimit.HasFastDedicatedTimer(this, 20);
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            var behaviorMaps = new HashSet<int>();
            foreach (var value in recipes)
            {
                var recipe = SlimeAntCanvasData.Get<SlimeAntRecipeData>(value);
                if (recipe != null && IsBehaviorMap(recipe.TargetKey))
                    behaviorMaps.Add((int)recipe.TargetKey - (int)SlimeAntFieldKey.MinimumDensity);
            }
            bool visibleVoxelPreview = false;
            bool previewConsumers = fields != GpuStepDemand.None && PreviewOnly(Params.Output[fieldsOutput], new HashSet<IGH_Param>(),
                    owner =>
                    {
                        if (owner is RdPreview || owner is RdExtract) return true;
                        if (!(owner is Preview_Voxel preview)) return false;
                        if (preview.Hidden || preview.Locked) return true;
                        visibleVoxelPreview = true;
                        return !preview.DisplaysAny(behaviorMaps);
                    });
            // A queued trail read can be one publication behind. Mixed displays
            // synchronize visible trails at the same completed step as the RD view.
            if (previewConsumers && !visibleVoxelPreview) fields = GpuStepDemand.None;
            bool previewOnly = previewConsumers && fastTimer && !reset && fields != GpuStepDemand.None
                && sessions.Count > 0 && rdSessions.Count == 0 && !AtLimit(1);
            bool queuePreview = previewOnly && visibleVoxelPreview && (lastVoxelSync == 0
                || (now - lastVoxelSync) * 1000.0 / System.Diagnostics.Stopwatch.Frequency >= 50);
            if (!previewOnly || queuePreview) lastVoxelSync = now;
            if (reset) lastVoxelSync = 0;
            if (previewOnly) fields = GpuStepDemand.None;
            var slimeDemand = fields | ParticleDemand(Params.Output[1], fastTimer);
            var antDemand = fields | ParticleDemand(Params.Output[legacyOutputs ? 2 : 1], fastTimer);
            bool edit = ObserveInputs(inputs, recipes) || opening;
            opening = false;
            string status = Params.Input[1].Sources.Any(source => source.VolatileDataCount == 0)
                ? "A connected simulation produced no value. Check its initial conditions and settings."
                : Params.Input[2].Sources.Any(source => source.VolatileDataCount == 0)
                ? "A connected recipe produced no value. Check the upstream Field Reference, Formula or Apply Field."
                : AdvancePair(inputs, recipes, reset, slimeDemand, antDemand, previewOnly, queuePreview, edit);
            Message = LiveMessage();
            if (!faulted)
            {
                var slime = SlimeParticles;
                var ants = AntParticles;
                if (slime != null) slime.DisplayName = "Slime Particles";
                if (ants != null) ants.DisplayName = "Ant Particles";
                if (legacyOutputs)
                {
                    if (slime != null) da.SetData(1, slime);
                    if (ants != null) da.SetData(2, ants);
                }
                else da.SetDataList(1, OrderedSessions
                    .Select(session => session.Sink.CurrentParticles)
                    .Where(population => population != null)
                    .Select(population => new GH_ObjectWrapper(population)));

                var fieldsItems = Fields.Cast<object>().Concat(rdSessions.Values.OrderBy(session => session.Setup.Id)
                    .Select(session => (object)new RdStateData(session.Setup, session.Engine)));
                da.SetDataList(fieldsOutput, fieldsItems.Select(field => new GH_ObjectWrapper(field)));
            }
            if (!status.StartsWith("Completed paired steps:", StringComparison.Ordinal))
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, status);
            if (!reset && (faulted || AtLimit()))
                SolverIterationLimit.PauseDedicatedTimers(this);
            da.SetData(0, status);
        }

        void TrackFastStartTrigger(GH_Timer trigger)
        {
            if (ReferenceEquals(trigger, fastStartTrigger)) return;
            if (fastStartTrigger != null) fastStartTrigger.ObjectChanged -= FastStartTriggerChanged;
            fastStartTrigger = trigger;
            fastStartRequest++;
            if (trigger != null) trigger.ObjectChanged += FastStartTriggerChanged;
        }

        void FastStartTriggerChanged(IGH_DocumentObject sender, GH_ObjectChangedEventArgs args)
        {
            if (args.Type != GH_ObjectEventType.Enabled || !(sender is GH_Timer trigger)) return;
            int request = ++fastStartRequest;
            if (trigger.Locked || Locked || faulted || SimulationCount == 0) return;

            var document = OnPingDocument();
            var canvas = Grasshopper.Instances.ActiveCanvas;
            if (document == null || canvas == null || canvas.IsDisposed || !canvas.IsHandleCreated
                || !ReferenceEquals(canvas.Document, document)) return;

            int previousSteps = completedSteps;
            // Post just the initial pulse to the UI queue. The original Trigger
            // continues to schedule subsequent pulses and remains the pause control.
            canvas.BeginInvoke(new MethodInvoker(() =>
            {
                if (request != fastStartRequest || completedSteps != previousSteps || Locked || faulted
                    || trigger.Locked || GH_Timer.GlobalTimerBlock || !GH_Document.EnableSolutions
                    || !document.Enabled || document.SolutionDepth != 0 || !ReferenceEquals(canvas.Document, document)
                    || !ReferenceEquals(OnPingDocument(), document)
                    || !ReferenceEquals(SolverIterationLimit.FindFastStartTrigger(this), trigger)) return;
                if (document.ScheduleDelay >= 0 && document.ScheduleDelay < trigger.Interval) return;
                if (AtLimit()) return;

                FastStartPulses++;
                ExpireSolution(false);
                document.NewSolution(false);
            }));
        }

        GpuStepDemand ParticleDemand(IGH_Param output, bool fastTimer)
        {
            if (output.Recipients.Count == 0) return GpuStepDemand.None;
            var full = GpuStepDemand.SynchronizeParticles | GpuStepDemand.BuildCpuPreviewCache;
            bool visible = false;
            bool onlyPreviews = PreviewOnly(output, new HashSet<IGH_Param>(), owner =>
            {
                if (!(owner is Preview_Particle preview)) return false;
                if (!preview.Hidden && !preview.Locked) visible = true;
                return true;
            });
            if (!onlyPreviews) return full;
            if (!visible) return GpuStepDemand.None;
            if (!fastTimer || sessions.Count == 0 || AtLimit(1)) return full;
            return GpuStepDemand.BuildCpuPreviewCache;
        }

        static bool PreviewOnly(IGH_Param output, HashSet<IGH_Param> visited, Func<IGH_DocumentObject, bool> isPreview)
        {
            if (!visited.Add(output)) return true;
            foreach (var recipient in output.Recipients)
            {
                var owner = recipient.Attributes.GetTopLevel.DocObject;
                if (isPreview(owner)) continue;
                if (owner is IGH_Param relay && !(relay is GH_Panel) && relay.Recipients.Count > 0)
                {
                    if (!PreviewOnly(relay, visited, isPreview)) return false;
                    continue;
                }
                // A native List Item used as a population selector forwards the
                // same reference and its solver-owned preview cache.
                if (owner is IGH_Component selector && (selector is SimulationResult || selector.GetType().Name.StartsWith("Component_ListItem", StringComparison.Ordinal))
                    && selector.Params.Input[0] == recipient && selector.Params.Output.All(port => PreviewOnly(port, visited, isPreview)))
                    continue;
                return false;
            }
            return true;
        }

        static void ConfigureParticlePreview(ParticleList particles, GpuFullSlimeSolverEngine engine)
        {
            if (particles == null) return;
            particles.PreviewCache.TryCompleteAsyncUpdate = engine == null ? (Func<bool>)null : engine.TryCompletePreviewCache;
        }

        internal ParticleList SlimeParticles => OrderedSessions.FirstOrDefault(session => !session.Ants)?.Sink.CurrentParticles;
        internal ParticleList AntParticles => OrderedSessions.FirstOrDefault(session => session.Ants)?.Sink.CurrentParticles;
        internal VoxelField[] Fields => OrderedSessions.Select(session => session.Sink.CurrentVoxelField).ToArray();

        internal string Advance(List<object> inputs, List<object> recipes, bool reset,
            GpuStepDemand sourceDemand, GpuStepDemand targetDemand)
        {
            return AdvancePair(inputs, recipes, reset, sourceDemand, targetDemand, false, false);
        }

        string AdvancePair(List<object> inputs, List<object> recipes, bool reset,
            GpuStepDemand sourceDemand, GpuStepDemand targetDemand, bool previewOnly, bool queuePreview, bool edit = false)
        {
            string error = Validate(inputs, recipes, out var setups, out var validated);
            if (error != null) return error;
            try { ValidateSpatialRecipes(setups, validated); }
            catch (ArgumentException invalid) { return invalid.Message; }
            if (!reset) resetApplied = false;
            if (faulted && !reset) return faultMessage + " Press Reset.";
            bool initializing = SimulationCount == 0 || (reset && (!resetApplied || faulted));
            if (!initializing)
            {
                string structural = StructuralChange(setups);
                if (structural != null) return structural + " Press Reset to apply the change.";
            }
            pendingSeed = !initializing && SeedChanged(setups);
            LastSolutionCause = reset ? "Reset held" : edit ? "Edit staged" : "Step";
            bool writesStarted = false;
            try
            {
                if (initializing)
                {
                    CreateSessions(setups);
                    Initializations++;
                    foreach (var owner in sessions.Values)
                    {
                        var field = owner.Sink.CurrentVoxelField;
                        field.BrainGeneration = field.RuntimeId;
                        field.BrainTick = 0;
                    }
                }
                resetApplied = reset;
                if (reset || edit || setups.Any(s => s.Particle != null && completedSteps >= s.Particle.Settings.MaxIterations))
                    return "Completed paired steps: " + completedSteps;

                var changes = PrepareRuntime(setups);
                var motion = new HashSet<Guid>();
                foreach (var recipe in validated)
                    foreach (var field in FormulaFields(recipe.Formula))
                        if (field != null && IsMotion(field.Key) && motion.Add(field.SourceId))
                            sessions[field.SourceId].Engine.PrepareParticleMotion();
                var active = sessions.Keys.Concat(rdSessions.Keys).ToDictionary(id => id,
                    id => new HashSet<GpuFullSlimeSolverEngine.CouplingDestination>());
                foreach (var session in sessions.Values)
                {
                    if (previewOnly) session.Engine.CompleteVoxelPreview();
                    session.Engine.BeginCouplingStep();
                }
                foreach (var recipe in validated)
                {
                    var destination = Destination(recipe.TargetKey);
                    if (destination != GpuFullSlimeSolverEngine.CouplingDestination.Food
                        && sessions.TryGetValue(recipe.TargetId, out var target))
                        target.Engine.CaptureCouplingSource(destination);
                    foreach (var field in FormulaFields(recipe.Formula))
                        if (field?.Key == SlimeAntFieldKey.Food)
                            sessions[field.SourceId].Engine.CaptureCouplingSource(GpuFullSlimeSolverEngine.CouplingDestination.Food);
                    active[recipe.TargetId].Add(destination);
                }
                foreach (var session in sessions.Values)
                    session.Engine.PrepareWritableBehaviorMaps(session.Snapshot, active[session.Setup.Id]);
                for (int i = 0; i < validated.Count; i++)
                {
                    RunRecipe(validated[i], prepareOnly: true);
                    VerifyRecipePreparation?.Invoke(i);
                }
                writesStarted = true;
                foreach (var commit in changes) commit();
                BeforeRecipeWrites?.Invoke(completedSteps);
                foreach (var session in sessions.Values)
                {
                    var targets = active[session.Setup.Id];
                    if (!motion.Contains(session.Setup.Id)) session.Engine.ReleaseParticleMotion();
                    session.Engine.CommitPreparedBehaviorMaps(session.Snapshot);
                    session.Engine.PruneCouplingPrograms(targets);
                    session.Engine.RestoreAuthoredCouplingMaps();
                    if (!targets.Contains(GpuFullSlimeSolverEngine.CouplingDestination.LegacySpeed))
                        session.Engine.ReleaseLiveSpeed();
                }
                foreach (var session in rdSessions.Values)
                {
                    var targets = active[session.Setup.Id];
                    session.FormulaEvaluator.PruneCouplingPrograms(targets);
                    session.Engine.PruneSpatialTargets(targets);
                    session.Engine.PruneTargets(
                        targets.Contains(GpuFullSlimeSolverEngine.CouplingDestination.RdA),
                        targets.Contains(GpuFullSlimeSolverEngine.CouplingDestination.RdB),
                        targets.Contains(GpuFullSlimeSolverEngine.CouplingDestination.RdFeed),
                        targets.Contains(GpuFullSlimeSolverEngine.CouplingDestination.RdKill));
                }
                foreach (var recipe in validated)
                {
                    RunRecipe(recipe, prepareOnly: false);
                    RecipeApplications++;
                }
                AfterRecipeWrites?.Invoke(completedSteps);
                foreach (var session in OrderedSessions)
                {
                    var demand = session.Ants ? targetDemand : sourceDemand;
                    if ((demand & GpuStepDemand.SynchronizeParticles) == 0) session.Engine.TryCompletePreviewCache();
                    bool measureMotion = motion.Contains(session.Setup.Id);
                    if (measureMotion) session.Engine.StartParticleMotion();
                    session.Engine.Step(session.Setup.Settings, new GpuStepRequest(completedSteps + 1, demand));
                    if (measureMotion) session.Engine.CompleteParticleMotion(session.Setup.Settings.WrapBoundaries);
                    VerifySessionAdvance?.Invoke(session.Setup.Id);
                }
                foreach (var session in rdSessions.Values.OrderBy(session => session.Setup.Id))
                {
                    session.Engine.Integrate();
                    VerifySessionAdvance?.Invoke(session.Setup.Id);
                }
                foreach (var session in sessions.Values)
                {
                    if (queuePreview) session.Engine.QueueVoxelPreview();
                    PublishBehaviorPreview(session, active[session.Setup.Id],
                        session.Ants ? targetDemand : sourceDemand);
                }
                foreach (var session in rdSessions.Values) session.Engine.PublishStep();
                foreach (var session in sessions.Values)
                {
                    session.Tick++;
                    var demand = session.Ants ? targetDemand : sourceDemand;
                    if ((demand & GpuStepDemand.SynchronizeVoxels) != 0)
                        session.Sink.CurrentVoxelField.BrainTick = session.Tick;
                }
                completedSteps++;
            }
            catch (Exception ex)
            {
                if (!writesStarted)
                    return "Brain could not prepare the recipes: " + ex.Message;
                foreach (var session in rdSessions.Values) session.Engine.Invalidate();
                faulted = true;
                faultMessage = "Brain GPU step failed: " + ex.Message;
                return faultMessage + " Press Reset.";
            }
            finally
            {
                foreach (var session in sessions.Values) session.Engine.DiscardCouplingPreparation();
                foreach (var session in rdSessions.Values)
                {
                    session.FormulaEvaluator.DiscardCouplingPreparation();
                    session.Engine.DiscardPreparedRuntime();
                }
            }
            return "Completed paired steps: " + completedSteps;
        }

        static void PublishBehaviorPreview(ParticleSession session,
            HashSet<GpuFullSlimeSolverEngine.CouplingDestination> destinations, GpuStepDemand demand)
        {
            var field = session.Sink.CurrentVoxelField;
            var maps = session.Snapshot.Field.Data;
            foreach (var destination in destinations)
            {
                if (destination < GpuFullSlimeSolverEngine.CouplingDestination.MinimumDensity
                    || destination > GpuFullSlimeSolverEngine.CouplingDestination.RotationAngle) continue;
                if ((demand & GpuStepDemand.SynchronizeVoxels) == 0) return;
                int index = (int)destination - (int)GpuFullSlimeSolverEngine.CouplingDestination.MinimumDensity;
                maps = maps.WithScalarMapValues(index, session.Engine.ReadBrainBehaviorPreview(destination), true);
            }
            if (!ReferenceEquals(maps, field.Data)) session.Sink.UpdateVoxelField(field.WithData(maps));
        }

        static bool IsBehaviorMap(SlimeAntFieldKey key) => key >= SlimeAntFieldKey.MinimumDensity && key <= SlimeAntFieldKey.RotationAngle;

        static GpuFullSlimeSolverEngine.CouplingDestination Destination(SlimeAntFieldKey key)
        {
            switch (key)
            {
                case SlimeAntFieldKey.SlimeDensity: return GpuFullSlimeSolverEngine.CouplingDestination.Density;
                case SlimeAntFieldKey.AntBasePheromone: return GpuFullSlimeSolverEngine.CouplingDestination.AntBase;
                case SlimeAntFieldKey.AntFoodPheromone: return GpuFullSlimeSolverEngine.CouplingDestination.AntFoodTrail;
                case SlimeAntFieldKey.SpeedMultiplier: return GpuFullSlimeSolverEngine.CouplingDestination.LegacySpeed;
                default: return (GpuFullSlimeSolverEngine.CouplingDestination)Enum.Parse(typeof(GpuFullSlimeSolverEngine.CouplingDestination), key.ToString());
            }
        }

        static RdField RdKey(SlimeAntFieldKey key) => key switch
        {
            SlimeAntFieldKey.RdA => RdField.A,
            SlimeAntFieldKey.RdB => RdField.B,
            SlimeAntFieldKey.RdFeed => RdField.Feed,
            SlimeAntFieldKey.RdKill => RdField.Kill,
            >= SlimeAntFieldKey.RdDa and <= SlimeAntFieldKey.RdVelocityY =>
                RdField.Da + (key - SlimeAntFieldKey.RdDa),
            _ => throw new ArgumentOutOfRangeException(nameof(key))
        };

        void RunRecipe(SlimeAntRecipeData recipe, bool prepareOnly)
        {
            var destination = Destination(recipe.TargetKey);
            if (sessions.TryGetValue(recipe.TargetId, out var particle))
            {
                if (prepareOnly && destination == GpuFullSlimeSolverEngine.CouplingDestination.LegacySpeed)
                    particle.Engine.PrepareLiveSpeed();
                ApplyExpression(particle.Engine, recipe.Formula, destination, recipe.Mode, prepareOnly);
                return;
            }

            var rd = rdSessions[recipe.TargetId];
            var key = RdKey(recipe.TargetKey);
            var view = prepareOnly ? rd.Engine.ReserveTarget(key) : rd.Engine.StageTarget(key);
            if (!prepareOnly && recipe.Mode != SlimeAntWriteMode.Set)
                sharedContext.CopyResource(view.Buffer, rd.Engine.GetCompletedField(key).Buffer);
            float motionScale = 1f / (rd.Setup.Settings.Dt * rd.Setup.Settings.Substeps);
            ApplyExpression(rd.FormulaEvaluator, recipe.Formula, destination, recipe.Mode, prepareOnly, view.WriteView, motionScale);
        }

        void ApplyExpression(GpuFullSlimeSolverEngine engine, SlimeAntFormulaData formula,
            GpuFullSlimeSolverEngine.CouplingDestination destination, SlimeAntWriteMode mode, bool prepareOnly,
            ID3D11UnorderedAccessView target = null, float motionScale = 1)
        {
            GpuFullSlimeSolverEngine.CouplingInput Input(SlimeAntFieldData field, int delay, float scalar)
            {
                if (field == null) return new GpuFullSlimeSolverEngine.CouplingInput(null, default, 0, scalar);
                if (rdSessions.TryGetValue(field.SourceId, out var rd))
                    return new GpuFullSlimeSolverEngine.CouplingInput(rd.Engine, RdKey(field.Key), delay);
                var map = field.Key switch
                {
                    SlimeAntFieldKey.SlimeDensity => GpuFullSlimeSolverEngine.CouplingMap.Density,
                    SlimeAntFieldKey.AntBasePheromone => GpuFullSlimeSolverEngine.CouplingMap.AntBase,
                    SlimeAntFieldKey.AntFoodPheromone => GpuFullSlimeSolverEngine.CouplingMap.AntFoodTrail,
                    SlimeAntFieldKey.Food => GpuFullSlimeSolverEngine.CouplingMap.EdibleFood,
                    SlimeAntFieldKey.ParticleVelocityX => GpuFullSlimeSolverEngine.CouplingMap.ParticleVelocityX,
                    SlimeAntFieldKey.ParticleVelocityY => GpuFullSlimeSolverEngine.CouplingMap.ParticleVelocityY,
                    _ => throw new InvalidOperationException("Unsupported recipe input: " + field.Key)
                };
                return new GpuFullSlimeSolverEngine.CouplingInput(sessions[field.SourceId].Engine, map, delay, 0);
            }

            string code;
            GpuFullSlimeSolverEngine.CouplingInput[] bindings;
            if (formula.Code != null)
            {
                code = formula.Code;
                bindings = formula.Bindings.Select(binding => Input(binding.Field, binding.Delay, binding.Scalar)).ToArray();
            }
            else if (formula.Operation == SlimeAntFormulaOperation.Multiply)
            {
                code = "Input0(index) * Input1(index)";
                bindings = new[] { Input(formula.Input, 0, 0), Input(null, 0, (float)formula.Gain) };
            }
            else
            {
                code = "Input1(index) + Input2(index) * saturate(Input0(index))";
                bindings = new[] { Input(formula.Input, 0, 0), Input(null, 0, formula.SpeedMinimum), Input(null, 0, formula.SpeedScale) };
            }
            if (prepareOnly) engine.PrepareCouplingMap(code, bindings, destination, target);
            else engine.ApplyCouplingMap(code, bindings, destination, (uint)mode, target, motionScale);
        }

        void CreateSessions(IReadOnlyList<BrainSetup> setups)
        {
            var oldParticles = sessions;
            var oldRd = rdSessions;
            var oldDevice = sharedDevice;
            var oldContext = sharedContext;
            sessions = new Dictionary<Guid, ParticleSession>();
            rdSessions = new Dictionary<Guid, ReactionDiffusionSession>();
            sharedDevice = null;
            sharedContext = null;
            try
            {
                var particles = setups.Where(setup => setup.Particle != null).Select(setup => setup.Particle).ToArray();
                var shared = particles.Select(setup => setup.Voxels).FirstOrDefault(grid => grid != null);
                if (shared == null && particles.Length > 0) shared = CreateAutomaticField(particles.Select(setup => setup.Groups));
                GpuFullSlimeSolverEngine.CreateDevice(out sharedDevice, out sharedContext, out bool softwareFallback);
                if (softwareFallback) throw new InvalidOperationException("Hardware D3D11 is required for this pilot.");
                foreach (var setup in particles)
                {
                    var snapshot = SolverGpuInputSnapshot.Capture(setup.Voxels ?? shared, setup.Groups, setup.Settings.WrapBoundaries);
                    var sink = new Gh1GpuSolverOutputSink(snapshot, snapshot.ParticleCount);
                    var engine = new GpuFullSlimeSolverEngine(snapshot, sink, setup.Settings,
                        false, false, false, 2, 0, sharedDevice, sharedContext, true);
                    sessions.Add(setup.Id, new ParticleSession { Setup = setup, Initial = setup, Snapshot = snapshot, Sink = sink, Engine = engine });
                    ConfigureParticlePreview(sink.CurrentParticles, engine);
                    sink.CurrentVoxelField.IsBrainOutput = true;
                    sink.CurrentVoxelField.BrainSetupId = setup.Id;
                    sink.CurrentVoxelField.DisplayName = setup.Groups[0].ant ? "Ant Field" : "Slime Field";
                    sink.CurrentParticles.DisplayName = setup.Groups[0].ant ? "Ant Particles" : "Slime Particles";
                }
                foreach (var setup in setups.Where(setup => setup.ReactionDiffusion != null))
                {
                    var rd = setup.ReactionDiffusion;
                    var engine = rd.CreateSession(sharedDevice, sharedContext);
                    rdSessions.Add(rd.Id, new ReactionDiffusionSession
                    {
                        Setup = rd, Initial = rd, Engine = engine,
                        FormulaEvaluator = new GpuFullSlimeSolverEngine(sharedDevice, sharedContext, rd.Grid.Count)
                    });
                }
                foreach (var session in sessions.Values)
                {
                    session.Engine.PrimeParticlePreview(session.Setup.Settings);
                    session.Engine.SynchronizeVoxelOutput();
                }
                completedSteps = 0;
                RecipeApplications = 0;
                faulted = false;
                faultMessage = null;
            }
            catch
            {
                DisposeSessions();
                sessions = oldParticles;
                rdSessions = oldRd;
                sharedDevice = oldDevice;
                sharedContext = oldContext;
                throw;
            }
            DisposeGroup(oldParticles, oldRd, oldDevice, oldContext);
        }

        internal static VoxelField CreateAutomaticField(IEnumerable<ParticleGroup[]> allGroups)
        {
            double maxX = 0, maxY = 0, maxZ = 0;
            int particles = 0;
            foreach (ParticleGroup[] groups in allGroups)
                foreach (ParticleGroup group in groups)
                    if (group != null && group.particles != null)
                        foreach (Particle particle in group.particles)
                        {
                            Point3d point = particle.pPlane.Origin;
                            if (!point.IsValid || point.X < 0 || point.Y < 0 || point.Z < 0)
                                throw new InvalidOperationException("Automatic field requires finite, nonnegative particle positions.");
                            maxX = Math.Max(maxX, point.X);
                            maxY = Math.Max(maxY, point.Y);
                            maxZ = Math.Max(maxZ, point.Z);
                            particles++;
                        }
            if (particles == 0) throw new InvalidOperationException("Provide starting points for the slime and ant particles.");
            int x = Math.Max(23, checked((int)Math.Ceiling(maxX) + 8));
            int y = Math.Max(13, checked((int)Math.Ceiling(maxY) + 8));
            int z = maxZ < 1 ? 1 : checked((int)Math.Ceiling(maxZ) + 8);
            if ((long)x * y * z > 2_000_000) throw new InvalidOperationException("Automatic field is too large; provide an explicit voxel field.");
            return new VoxelField(VoxelGridData.CreateFullDomain(x, y, z, 1.0));
        }

        internal void DisposeSessions()
        {
            DisposeGroup(sessions, rdSessions, sharedDevice, sharedContext);
            sharedDevice = null;
            sharedContext = null;
        }

        static void DisposeGroup(Dictionary<Guid, ParticleSession> sessions, Dictionary<Guid, ReactionDiffusionSession> rdSessions,
            ID3D11Device sharedDevice, ID3D11DeviceContext sharedContext)
        {
            try
            {
                foreach (var session in rdSessions.Values)
                {
                    session.FormulaEvaluator.ClearCouplingExpression();
                    session.Engine.Dispose();
                }
                foreach (var session in sessions.Values)
                {
                    ConfigureParticlePreview(session.Sink.CurrentParticles, null);
                    session.Engine.Dispose();
                }
            }
            finally
            {
                sessions.Clear();
                rdSessions.Clear();
                sharedContext?.Dispose();
                sharedContext = null;
                sharedDevice?.Dispose();
                sharedDevice = null;
            }
        }

        public override void RemovedFromDocument(GH_Document document)
        {
            ReleaseDocumentResources();
            base.RemovedFromDocument(document);
        }

        public override void DocumentContextChanged(GH_Document document, GH_DocumentContext context)
        {
            if (context == GH_DocumentContext.Close) ReleaseDocumentResources();
            base.DocumentContextChanged(document, context);
        }

        void ReleaseDocumentResources()
        {
            TrackFastStartTrigger(null);
            observedInputs = null;
            observedOwnerCount = 0;
            directExpiration = false;
            checkedSpatial.Clear();
            DisposeSessions();
            resetApplied = false;
            lastVoxelSync = 0;
            faulted = false;
            faultMessage = null;
        }
        static bool IsMotion(SlimeAntFieldKey key) =>
            key == SlimeAntFieldKey.ParticleVelocityX || key == SlimeAntFieldKey.ParticleVelocityY;

        static bool IsReadable(BrainSetup setup, SlimeAntFieldKey key)
        {
            if (setup.ReactionDiffusion != null) return key == SlimeAntFieldKey.RdA || key == SlimeAntFieldKey.RdB;
            if (key == SlimeAntFieldKey.Food) return true;
            if (IsMotion(key)) return setup.Particle.Voxels?.ResZ == 1;
            return setup.Particle.Groups[0].ant
                ? key == SlimeAntFieldKey.AntBasePheromone || key == SlimeAntFieldKey.AntFoodPheromone
                : key == SlimeAntFieldKey.SlimeDensity;
        }

        static IEnumerable<SlimeAntFieldData> FormulaFields(SlimeAntFormulaData formula) =>
            formula.Code == null ? new[] { formula.Input } : formula.Bindings.Select(binding => binding.Field);

        static string Validate(List<object> inputs, List<object> recipes, out IReadOnlyList<BrainSetup> connected,
            out List<SlimeAntRecipeData> validated)
        {
            connected = Array.Empty<BrainSetup>();
            validated = new List<SlimeAntRecipeData>(recipes.Count);
            if (inputs.Count == 0) return "Connect at least one simulation setup.";
            var setups = new Dictionary<Guid, BrainSetup>();
            (int X, int Y, int Z, double Size)? grid = null;
            bool automaticParticles = false;
            bool hasRd = false;
            foreach (var value in inputs)
            {
                var setup = BrainSetup.From(value);
                if (setup == null) return "Each Brain input must contain a simulation setup.";
                if (setups.ContainsKey(setup.Id)) return "Connect each Setup only once: " + setup.Id;
                setups.Add(setup.Id, setup);
                (int X, int Y, int Z, double Size) dimensions;
                if (setup.ReactionDiffusion != null)
                {
                    hasRd = true;
                    var rd = setup.ReactionDiffusion.Grid;
                    dimensions = (rd.Nx, rd.Ny, rd.Nz, rd.CellSize);
                }
                else
                {
                    if (SlimeAntTargetMaps.IsAnts(setup.Particle) == null)
                        return $"Setup {setup.Id} must contain particle groups of one species.";
                    var voxels = setup.Particle.Voxels;
                    if (voxels == null)
                    {
                        automaticParticles = true;
                        continue;
                    }
                    if (voxels.Count <= 0 || voxels.ActiveCount != voxels.Count)
                        return $"Setup {setup.Id} needs a full voxel grid. Use the Maximum Density map for obstacles.";
                    dimensions = (voxels.ResX, voxels.ResY, voxels.ResZ, voxels.VoxelSize);
                }
                if (grid.HasValue && grid.Value != dimensions)
                {
                    var expected = grid.Value;
                    return $"Setup {setup.Id} requires a {expected.X} x {expected.Y} x {expected.Z} grid with cell size {expected.Size}.";
                }
                grid = dimensions;
            }
            if (hasRd && automaticParticles) return "Each particle Setup needs an explicit full aligned grid when paired with RD.";
            connected = setups.Values.ToArray();
            var written = new HashSet<(Guid, SlimeAntFieldKey)>();
            for (int i = 0; i < recipes.Count; i++)
            {
                string prefix = "Recipe " + (i + 1) + ": ";
                var recipe = SlimeAntCanvasData.Get<SlimeAntRecipeData>(recipes[i]);
                var formula = recipe?.Formula;
                if (formula == null || !setups.TryGetValue(recipe.TargetId, out var destination))
                    return prefix + "Connect a GPU Formula and a target Setup belonging to Brain.";
                var targets = destination.ReactionDiffusion != null
                    ? SlimeAntTargetMaps.Rd
                    : SlimeAntTargetMaps.ForSpecies(SlimeAntTargetMaps.IsAnts(destination.Particle));
                if (!targets.Any(map => map.Key == recipe.TargetKey))
                    return prefix + "The selected target map does not belong to this Setup.";
                if (!SlimeAntTargetMaps.Supports(destination, recipe.TargetKey, recipe.Mode))
                    return prefix + "Select a compatible operation.";
                var key = recipe.TargetKey == SlimeAntFieldKey.SpeedMultiplier ? SlimeAntFieldKey.Speed : recipe.TargetKey;
                if (!written.Add((recipe.TargetId, key))) return prefix + "Two recipes cannot write the same map.";
                foreach (var field in FormulaFields(formula))
                {
                    if (field == null) continue;
                    if (IsMotion(field.Key) && recipe.TargetKey != SlimeAntFieldKey.RdVelocityX && recipe.TargetKey != SlimeAntFieldKey.RdVelocityY)
                        return prefix + "Particle motion needs a planar RD Velocity X or Velocity Y destination.";
                    bool readable = setups.TryGetValue(field.SourceId, out var owner) && IsReadable(owner, field.Key);
                    if (!readable || field.Kind != SlimeAntFieldKind.Scalar)
                        return prefix + $"Field {field.Key} is unavailable on Setup {field.SourceId}.";
                }
                validated.Add(recipe);
            }
            return null;
        }
        protected override Bitmap Icon { get { return null; } }
        public override Guid ComponentGuid { get { return new Guid("c56e7ff3-b896-abec-ba19-0a717692c5d5"); } }
    }
}
