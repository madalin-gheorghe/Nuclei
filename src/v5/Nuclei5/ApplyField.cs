using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Special;
using Grasshopper.Kernel.Undo;
using Grasshopper.Kernel.Undo.Actions;
using GH_IO.Serialization;

namespace Nuclei5
{
    internal static class SlimeAntTargetMaps
    {
        internal static readonly (string Name, SlimeAntFieldKey Key)[] Universal =
        {
            ("Minimum Density", SlimeAntFieldKey.MinimumDensity),
            ("Maximum Density", SlimeAntFieldKey.MaximumDensity),
            ("Speed", SlimeAntFieldKey.Speed),
            ("Sensor Distance", SlimeAntFieldKey.SensorDistance),
            ("Sensor Angle", SlimeAntFieldKey.SensorAngle),
            ("Rotation Angle", SlimeAntFieldKey.RotationAngle),
            ("Food", SlimeAntFieldKey.Food)
        };

        internal static IEnumerable<(string Name, SlimeAntFieldKey Key)> ForSpecies(bool? ants)
        {
            foreach (var map in Universal) yield return map;
            if (ants != true)
            {
                yield return ("Slime Chemoattractants", SlimeAntFieldKey.SlimeDensity);
                yield return ("Speed multiplier", SlimeAntFieldKey.SpeedMultiplier);
            }
            if (ants != false)
            {
                yield return ("Ant Food Pheromones", SlimeAntFieldKey.AntFoodPheromone);
                yield return ("Ant Base Pheromones", SlimeAntFieldKey.AntBasePheromone);
            }
        }

        internal static readonly (string Name, SlimeAntFieldKey Key)[] Rd =
        {
            ("Concentration A", SlimeAntFieldKey.RdA),
            ("Concentration B", SlimeAntFieldKey.RdB),
            ("Feed", SlimeAntFieldKey.RdFeed),
            ("Kill", SlimeAntFieldKey.RdKill),
            ("Diffusion A", SlimeAntFieldKey.RdDa),
            ("Diffusion B", SlimeAntFieldKey.RdDb),
            ("Reaction scale", SlimeAntFieldKey.RdReaction),
            ("Activity", SlimeAntFieldKey.RdActivity),
            ("Obstacle", SlimeAntFieldKey.RdObstacle),
            ("Direction angle", SlimeAntFieldKey.RdAngle),
            ("Direction strength", SlimeAntFieldKey.RdStrength),
            ("Velocity X", SlimeAntFieldKey.RdVelocityX),
            ("Velocity Y", SlimeAntFieldKey.RdVelocityY)
        };

        static readonly string[] AllModes = { "Set", "Add", "Subtract" };
        static readonly string[] SetMode = { "Set" };

        internal static bool UsesSetOnly(SlimeAntFieldKey key) => key == SlimeAntFieldKey.SpeedMultiplier
            || key >= SlimeAntFieldKey.RdFeed;

        internal static IReadOnlyList<string> Modes(SlimeAntFieldKey key) => UsesSetOnly(key) ? SetMode : AllModes;

        internal static IEnumerable<(string Name, SlimeAntFieldKey Key)> Fields(BrainSetup target)
        {
            if (target?.ReactionDiffusion != null) return Rd;
            bool? ants = IsAnts(target?.Particle);
            return ants.HasValue ? ForSpecies(ants) : Enumerable.Empty<(string, SlimeAntFieldKey)>();
        }

        internal static (string Name, SlimeAntFieldKey Key) ResolveField(
            IEnumerable<(string Name, SlimeAntFieldKey Key)> fields, string name)
        {
            if (string.Equals(name, "Remaining food", StringComparison.OrdinalIgnoreCase)) name = "Food";
            return fields.FirstOrDefault(field => string.Equals(field.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        internal static bool Supports(BrainSetup target, SlimeAntFieldKey key, SlimeAntWriteMode mode) =>
            Fields(target).Any(field => field.Key == key)
            && Modes(key).Contains(mode.ToString(), StringComparer.Ordinal);

        internal static bool? IsAnts(SlimeAntSetupData setup)
        {
            if (setup?.Groups?.Length > 0)
            {
                if (setup.Groups.All(group => group != null && group.ant)) return true;
                if (setup.Groups.All(group => group != null && !group.ant)) return false;
            }
            return null;
        }
    }

    public sealed class SlimeAntApplyField : GH_Component
    {
        const int ValueIndex = 0, TargetIndex = 1, FieldIndex = 2, ModeIndex = 3;

        sealed class PickerState
        {
            internal readonly int Index;
            internal readonly string Title;
            internal Guid Id, Token;
            internal string[] Choices = Array.Empty<string>();
            internal bool SeenUserSource;

            internal PickerState(int index, string title) { Index = index; Title = title; }

            internal string Description => "Choose the " + Title.ToLowerInvariant() +
                " for Apply Field. Managed list " + Token.ToString("N") + ".";

            internal void Write(GH_IWriter writer)
            {
                writer.SetGuid(Title + "Picker", Id);
                writer.SetGuid(Title + "PickerToken", Token);
                writer.SetString(Title + "PickerItems", string.Join("\n", Choices));
                writer.SetBoolean(Title + "PickerSeenUserSource", SeenUserSource);
            }

            internal void Read(GH_IReader reader)
            {
                Id = reader.ItemExists(Title + "Picker") ? reader.GetGuid(Title + "Picker") : Guid.Empty;
                Token = reader.ItemExists(Title + "PickerToken") ? reader.GetGuid(Title + "PickerToken") : Guid.Empty;
                Choices = reader.ItemExists(Title + "PickerItems")
                    ? reader.GetString(Title + "PickerItems").Split('\n') : Array.Empty<string>();
                SeenUserSource = reader.ItemExists(Title + "PickerSeenUserSource")
                    && reader.GetBoolean(Title + "PickerSeenUserSource");
            }
        }

        sealed class PickerChange
        {
            internal PickerState State;
            internal GH_ValueList List;
            internal string[] Items;
            internal string Selection;
            internal bool Add;
        }

        readonly PickerState fieldPicker = new PickerState(FieldIndex, "Field");
        readonly PickerState modePicker = new PickerState(ModeIndex, "Mode");
        Guid archiveInstance, observedTarget, observedSource, pendingTarget;
        string pendingField;
        bool legacyArchive, readDuringEdit, rebuild, undoInProgress, hasObservedTarget;
        int solveRevision;

        public SlimeAntApplyField() : base("Apply Field", "Apply Field", "Write a GPU Formula to a map on the connected Setup", "Nuclei5", " Experiment") { }

        protected override void RegisterInputParams(GH_InputParamManager p)
        {
            p.AddGenericParameter("Value", "value", "GPU Formula result", GH_ParamAccess.item);
            p.AddGenericParameter("Target", "target", "Choose the destination Setup by connecting it here", GH_ParamAccess.item);
            p.AddTextParameter("Field", "field", "Destination map on the connected Setup", GH_ParamAccess.item, "Food");
            p.AddTextParameter("Mode", "mode", "Set replaces the map. Add and Subtract change the current values.", GH_ParamAccess.item, "Add");
            p[ValueIndex].Optional = p[TargetIndex].Optional = true;
        }

        protected override void RegisterOutputParams(GH_OutputParamManager p) =>
            p.AddGenericParameter("Recipe", "recipe", "GPU transfer recipe", GH_ParamAccess.item);

        public override bool Write(GH_IWriter writer)
        {
            writer.SetGuid("PickerArchiveInstance", InstanceGuid);
            writer.SetGuid("PendingDestinationTarget", pendingTarget);
            if (pendingField != null) writer.SetString("PendingDestinationField", pendingField);
            fieldPicker.Write(writer);
            modePicker.Write(writer);
            return base.Write(writer);
        }

        public override bool Read(GH_IReader reader)
        {
            if (!base.Read(reader)) return false;
            solveRevision++;
            archiveInstance = reader.ItemExists("PickerArchiveInstance") ? reader.GetGuid("PickerArchiveInstance") : Guid.Empty;
            legacyArchive = archiveInstance == Guid.Empty;
            readDuringEdit = OnPingDocument() != null;
            pendingTarget = reader.ItemExists("PendingDestinationTarget") ? reader.GetGuid("PendingDestinationTarget") : Guid.Empty;
            pendingField = reader.ItemExists("PendingDestinationField") ? reader.GetString("PendingDestinationField") : null;
            fieldPicker.Read(reader);
            modePicker.Read(reader);
            Params.Input[ValueIndex].Optional = Params.Input[TargetIndex].Optional = true;
            Params.Input[TargetIndex].Description = "Choose the destination Setup by connecting it here";
            return true;
        }

        public override void AddedToDocument(GH_Document document)
        {
            base.AddedToDocument(document);
            document.UndoStateChanged += OnUndoStateChanged;
        }

        public override void RemovedFromDocument(GH_Document document)
        {
            document.UndoStateChanged -= OnUndoStateChanged;
            solveRevision++;
            base.RemovedFromDocument(document);
        }

        void OnUndoStateChanged(object sender, GH_DocUndoEventArgs args)
        {
            if (args.Operation != GH_UndoOperation.Undo && args.Operation != GH_UndoOperation.Redo) return;
            undoInProgress = true;
            solveRevision++;
            if (readDuringEdit && args.Operation == GH_UndoOperation.Undo && args.Record?.Name == "Update Apply Field lists")
            {
                if (Params.Input[FieldIndex].SourceCount == 0) fieldPicker.SeenUserSource = true;
                if (Params.Input[ModeIndex].SourceCount == 0) modePicker.SeenUserSource = true;
            }
            readDuringEdit = false;
        }

        protected override void AppendAdditionalComponentMenuItems(ToolStripDropDown menu)
        {
            base.AppendAdditionalComponentMenuItems(menu);
            Menu_AppendItem(menu, "Rebuild missing Field and Mode lists", (sender, args) =>
            {
                rebuild = true;
                ExpireSolution(true);
            }, Params.Input[TargetIndex].SourceCount == 1
                && (Params.Input[FieldIndex].SourceCount == 0 || Params.Input[ModeIndex].SourceCount == 0));
            if (pendingField != null)
                Menu_AppendItem(menu, "Confirm destination " + pendingField, (sender, args) =>
                {
                    RecordUndoEvent("Confirm Apply Field destination");
                    pendingTarget = Guid.Empty;
                    pendingField = null;
                    ExpireSolution(true);
                });
        }

        protected override void SolveInstance(IGH_DataAccess da)
        {
            if (da.Iteration != 0) return;
            int revision = ++solveRevision;
            var targetInput = Params.Input[TargetIndex];
            bool copied = archiveInstance != Guid.Empty && archiveInstance != InstanceGuid;
            if (copied)
            {
                RemapPicker(fieldPicker);
                RemapPicker(modePicker);
                archiveInstance = InstanceGuid;
            }
            bool mayRefresh = !undoInProgress;
            undoInProgress = false;
            Guid previousTarget = observedTarget;
            if (targetInput.SourceCount == 0)
            {
                observedSource = observedTarget = Guid.Empty;
                return;
            }

            object targetValue = null;
            var target = da.GetData(TargetIndex, ref targetValue) ? BrainSetup.From(targetValue) : null;
            var fields = SlimeAntTargetMaps.Fields(target).ToArray();
            if (targetInput.SourceCount != 1 || targetInput.VolatileDataCount != 1 || fields.Length == 0)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Target requires one valid slime, ant or RD Setup.");
                return;
            }
            if (copied && pendingField != null) pendingTarget = target.Id;

            Guid source = targetInput.Sources[0].InstanceGuid;
            bool rewired = hasObservedTarget && (observedSource != source || observedTarget != target.Id);
            hasObservedTarget = true;
            observedSource = source;
            observedTarget = target.Id;

            string field = "Food", mode = "Add";
            bool gotField = da.GetData(FieldIndex, ref field);
            bool gotMode = da.GetData(ModeIndex, ref mode);
            var map = SlimeAntTargetMaps.ResolveField(fields, field);
            var changes = new List<PickerChange>(2);
            string proposedField = map.Name ?? (target.ReactionDiffusion != null ? fields[0].Name : "Food");
            var fieldChange = PlanPicker(fieldPicker, fields.Select(choice => choice.Name).ToArray(), proposedField);
            if (fieldChange != null) changes.Add(fieldChange);

            var proposedMap = map.Name != null ? map : fieldChange != null
                ? SlimeAntTargetMaps.ResolveField(fields, proposedField) : default;
            if (proposedMap.Name != null)
            {
                var modes = SlimeAntTargetMaps.Modes(proposedMap.Key).ToArray();
                string proposedMode = modes.FirstOrDefault(choice => string.Equals(choice, mode, StringComparison.OrdinalIgnoreCase))
                    ?? modes[0];
                var modeChange = PlanPicker(modePicker, modes, proposedMode);
                if (modeChange != null) changes.Add(modeChange);
            }

            if (changes.Count > 0)
            {
                if (mayRefresh)
                {
                    bool needsConfirmation = fieldChange != null && !fieldChange.Add && map.Name == null;
                    SchedulePickerRefresh(revision, source, target, changes, needsConfirmation ? proposedField : null);
                }
                AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, "Check the destination Field and Mode as the lists update.");
                return;
            }
            // Preserve a valid descriptor on reset, including a duplicated
            // subgraph. Brain stages identity changes before any recipe write.
            if (pendingField != null)
            {
                // A copied internal target gets a fresh ID. Carry its pending confirmation forward.
                if (pendingTarget == target.Id || previousTarget == Guid.Empty)
                {
                    if (string.Equals(field, pendingField, StringComparison.OrdinalIgnoreCase))
                    {
                        pendingTarget = target.Id;
                        AddRuntimeMessage(GH_RuntimeMessageLevel.Warning,
                            "Confirm destination " + pendingField + " from the Apply Field menu, or choose another field.");
                        return;
                    }
                }
                pendingTarget = Guid.Empty;
                pendingField = null;
            }
            if (!gotField || map.Name == null)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Field '" + field + "' is unavailable on the connected Target.");
                return;
            }
            if (!gotMode || !Enum.TryParse(mode, true, out SlimeAntWriteMode writeMode)
                || !SlimeAntTargetMaps.Modes(map.Key).Contains(mode, StringComparer.OrdinalIgnoreCase))
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error,
                    "Mode '" + mode + "' is unavailable for " + map.Name + ". Choose " +
                    string.Join(", ", SlimeAntTargetMaps.Modes(map.Key)) + ".");
                return;
            }

            object value = null;
            var formula = da.GetData(ValueIndex, ref value) ? SlimeAntCanvasData.Get<SlimeAntFormulaData>(value) : null;
            if (formula == null)
            {
                if (Params.Input[ValueIndex].SourceCount != 0)
                    AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Value requires a valid GPU Formula.");
                return;
            }

            da.SetData(0, SlimeAntCanvasData.Wrap(new SlimeAntRecipeData
            {
                Formula = formula, TargetId = target.Id, TargetKey = map.Key, Mode = writeMode,
                StageOnChange = copied || rewired || !mayRefresh
            }));
        }

        PickerChange PlanPicker(PickerState state, string[] choices, string selected)
        {
            var input = Params.Input[state.Index];
            if (input.SourceCount == 0)
            {
                if (!rebuild && (legacyArchive || state.Id != Guid.Empty || state.SeenUserSource)) return null;
                return new PickerChange { State = state, Items = choices, Selection = selected, Add = true };
            }

            var list = ConnectedPicker(state);
            if (list == null || list.InstanceGuid != state.Id)
            {
                state.SeenUserSource = true;
                return null;
            }
            if (choices.SequenceEqual(state.Choices)) return null;
            return new PickerChange { State = state, List = list, Items = choices, Selection = selected };
        }

        GH_ValueList ConnectedPicker(PickerState state)
        {
            var input = Params.Input[state.Index];
            if (state.Token == Guid.Empty || input.SourceCount != 1 || !(input.Sources[0] is GH_ValueList list)
                || list.ListMode != GH_ValueListMode.DropDown || list.NickName != state.Title
                || list.Description != state.Description || list.Recipients.Count != 1 || list.Recipients[0] != input
                || list.ListItems.Count != state.Choices.Length)
                return null;

            for (int i = 0; i < state.Choices.Length; i++)
            {
                string choice = state.Choices[i];
                if (list.ListItems[i].Name != choice || list.ListItems[i].Expression != Quote(choice)) return null;
            }
            return list;
        }

        void RemapPicker(PickerState state)
        {
            var copied = ConnectedPicker(state);
            if (copied != null) state.Id = copied.InstanceGuid;
        }

        void SchedulePickerRefresh(int revision, Guid sourceId, BrainSetup target, List<PickerChange> changes,
            string replacement)
        {
            var document = OnPingDocument();
            if (document == null) return;
            Guid instance = InstanceGuid, targetId = target.Id;
            long targetSignature = target.Signature;
            document.ScheduleSolution(1, scheduled =>
            {
                var targetInput = Params.Input[TargetIndex];
                if (OnPingDocument() != scheduled || InstanceGuid != instance || revision != solveRevision
                    || targetInput.SourceCount != 1 || targetInput.Sources[0].InstanceGuid != sourceId)
                    return;
                var source = targetInput.Sources[0];
                if (source.VolatileDataCount != 1) return;
                var current = BrainSetup.From(source.VolatileData.AllData(true).FirstOrDefault());
                if (current?.Id != targetId || current.Signature != targetSignature) return;

                foreach (var change in changes)
                {
                    if (change.Add ? Params.Input[change.State.Index].SourceCount != 0
                        : ConnectedPicker(change.State) != change.List)
                        return;
                }
                ApplyPickerChanges(scheduled, changes, targetId, replacement);
            });
        }

        void ApplyPickerChanges(GH_Document document, List<PickerChange> changes, Guid targetId, string replacement)
        {
            var undo = new GH_UndoRecord("Update Apply Field lists", new GH_GenericObjectAction(this));
            foreach (var change in changes)
            {
                var state = change.State;
                var list = change.List;
                if (change.Add)
                {
                    state.Token = Guid.NewGuid();
                    list = new GH_ValueList
                    {
                        NickName = state.Title, Description = state.Description, ListMode = GH_ValueListMode.DropDown
                    };
                    list.CreateAttributes();
                }
                else undo.AddAction(new GH_GenericObjectAction(list));

                list.ListItems.Clear();
                foreach (string item in change.Items)
                    list.ListItems.Add(new GH_ValueListItem(item, Quote(item)) { Selected = item == change.Selection });

                if (change.Add)
                {
                    PlacePicker(document, list, state.Index);
                    if (!document.AddObject(list, false)) continue;
                    undo.AddAction(new GH_AddObjectAction(list));
                    Params.Input[state.Index].AddSource(list);
                }

                state.Id = list.InstanceGuid;
                state.Choices = change.Items;
                list.Attributes.ExpireLayout();
                list.ExpireSolution(false);
            }
            if (replacement != null)
            {
                pendingTarget = targetId;
                pendingField = replacement;
            }
            rebuild = false;
            document.UndoUtil.RecordEvent(undo);
            ExpireSolution(false);
        }

        void PlacePicker(GH_Document document, GH_ValueList list, int index)
        {
            Attributes.PerformLayout();
            PointF grip = Params.Input[index].Attributes.InputGrip;
            var occupied = document.Objects.Where(item => !(item is GH_Group)).Select(item => item.Attributes.Bounds).ToArray();
            for (int lane = 0; ; lane++)
            {
                list.Attributes.Pivot = new PointF(grip.X - 46 - lane * 34, grip.Y);
                list.Attributes.ExpireLayout();
                list.Attributes.PerformLayout();
                PointF output = list.Attributes.OutputGrip;
                PointF pivot = list.Attributes.Pivot;
                list.Attributes.Pivot = new PointF(pivot.X + grip.X - 46 - lane * 34 - output.X, pivot.Y + grip.Y - output.Y);
                list.Attributes.ExpireLayout();
                list.Attributes.PerformLayout();
                var bounds = list.Attributes.Bounds;
                bounds.Inflate(4, 3);
                if (!occupied.Any(rectangle => rectangle.IntersectsWith(bounds))) return;
            }
        }

        static string Quote(string value) => "\"" + value + "\"";

        protected override Bitmap Icon => null;
        public override Guid ComponentGuid => new Guid("33b64abb-a508-8f3e-f78b-e333a559a7fd");
    }
}
