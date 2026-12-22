using System;
using System.Collections.Generic;
using System.Windows.Forms;
using Grasshopper.Kernel.Parameters;
using Grasshopper.Kernel.Types;
using GH_IO.Serialization;

namespace Nuclei5
{
    public sealed partial class RdSettings
    {
        internal static readonly string[] PresetNames = { "Custom", "Spots", "Stripes", "Branching" };
        // Same initial geometry, boundaries and substeps for all three pattern families.
        static readonly double[][] Rates =
        {
            null,
            new[] { .16, .08, .025, .060, 1 },
            new[] { .16, .08, .037, .060, 1 },
            new[] { .16, .08, .038, .059, 1 }
        };
        int presetIndex;

        protected override void AppendAdditionalComponentMenuItems(ToolStripDropDown menu)
        {
            base.AppendAdditionalComponentMenuItems(menu);
            Menu_AppendSeparator(menu);
            var picker = Menu_AppendItem(menu, "Preset", null);
            for (int i = 0; i < PresetNames.Length; i++)
            {
                int selected = i;
                Menu_AppendItem(picker.DropDown, PresetNames[i], (sender, args) =>
                {
                    RecordUndoEvent("RD preset");
                    ApplyPreset(selected);
                    ExpireSolution(true);
                }, true, presetIndex == selected);
            }
        }

        internal void ApplyPreset(int index)
        {
            if (index < 0 || index >= PresetNames.Length) throw new ArgumentOutOfRangeException(nameof(index));
            presetIndex = index;
            if (index == 0) return;
            for (int i = 0; i < Rates[index].Length; i++)
            {
                var socket = (Param_Number)Params.Input[i];
                // Persistent values are the fallback when an override is unplugged.
                // Never remove the wire or change its source.
                socket.PersistentData.Clear();
                socket.PersistentData.Append(new GH_Number(Rates[index][i]));
                socket.ExpireSolution(false);
            }
        }

        void UpdatePresetStatus(params double[] values)
        {
            var overrides = new List<string>();
            for (int i = 0; i < values.Length; i++)
            {
                if (Params.Input[i].SourceCount != 0) overrides.Add(Params.Input[i].NickName);
                else if (presetIndex != 0 && Math.Abs(values[i] - Rates[presetIndex][i]) > 1e-12)
                    presetIndex = 0;
            }
            if (Params.Input[6].SourceCount != 0) overrides.Add("Feed Map");
            if (Params.Input[7].SourceCount != 0) overrides.Add("Kill Map");
            Message = PresetNames[presetIndex] + (overrides.Count == 0 ? "" : " · wired " + string.Join(", ", overrides));
        }

        public override bool Write(GH_IWriter writer)
        {
            writer.SetInt32("RdPreset", presetIndex);
            return base.Write(writer);
        }
    }
}
