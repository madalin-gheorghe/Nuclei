using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using GH_IO.Serialization;

namespace Nuclei5
{
    public partial class Preview_Voxel
    {
        sealed class LayerStyle
        {
            internal bool Visible = true;
            internal double Minimum, Maximum = 1, Opacity = 1;
            internal Color Color = Color.White;
        }

        readonly Dictionary<(Guid Owner, int Type), LayerStyle> layerStyles = new Dictionary<(Guid, int), LayerStyle>();
        readonly List<(Guid Owner, int Type, string Name)> editableLayers = new List<(Guid, int, string)>();
        int layerStyleRevision;
        double layerOpacity = 1;
        bool layerUsesExplicitTint;
        Color layerTint;

        LayerStyle GetLayerStyle(Guid owner, int type) => layerStyles.TryGetValue((owner, type), out var style) ? style : null;

        static readonly Dictionary<string, string> LayerLabels =
            VoxelTypeChoices.CreatePreview().ToDictionary(item => item.Expression, item => item.Name);

        void UpdateEditableLayers(List<VoxelField> fields, List<RdStateData> states, int[] selected,
            List<(int Field, int Type)> eligibleLayers)
        {
            editableLayers.Clear();
            // These are the same eligible layers used by the preview, before applying user visibility.
            // Retaining hidden layers lets the user reopen their settings and make them visible again.
            foreach (var layer in eligibleLayers)
            {
                var field = fields[layer.Field];
                int type = layer.Type;
                string id = field.BrainSetupId == Guid.Empty ? "" : " " + field.BrainSetupId.ToString("N").Substring(0, 8);
                string key = type.ToString(CultureInfo.InvariantCulture);
                editableLayers.Add((field.BrainSetupId, type, (field.DisplayName ?? "Voxel") + id + " / "
                    + (LayerLabels.TryGetValue(key, out string label) ? label : key)));
            }
            foreach (var state in states)
                foreach (int type in new[] { VoxelPreviewField.ConcentrationA, VoxelPreviewField.ConcentrationB })
                    if (selected.Contains(type))
                        editableLayers.Add((state.SetupId, type, "RD " + state.SetupId.ToString("N").Substring(0, 8)
                            + (type == VoxelPreviewField.ConcentrationA ? " / A" : " / B")));
        }

        void ProcessStyledLayer(Preview_Voxel layer, VoxelField field, int type, double min, double max,
            Color color, bool auto, bool composite, bool automaticLayers, bool sharedPlanar)
        {
            var style = GetLayerStyle(field.BrainSetupId, type);
            layer.layerOpacity = style?.Opacity ?? 1;
            layer.layerUsesExplicitTint = style != null;
            layer.layerTint = style?.Color ?? Color.White;
            layer.ProcessLayer(field, type, style?.Minimum ?? min, style?.Maximum ?? max,
                style?.Color ?? color, style == null && auto, composite, automaticLayers, sharedPlanar);
        }

        protected override void AppendAdditionalComponentMenuItems(ToolStripDropDown menu)
        {
            base.AppendAdditionalComponentMenuItems(menu);
            AppendVolumeDisplayMenu(menu);
            var layers = editableLayers.Distinct().ToArray();
            if (layers.Length < 2) return;
            var parent = new ToolStripMenuItem("Layer settings");
            foreach (var entry in layers)
            {
                var captured = entry;
                parent.DropDownItems.Add(entry.Name, null, (sender, args) => EditLayer(captured.Owner, captured.Type, captured.Name));
            }
            menu.Items.Add(parent);
        }

        void EditLayer(Guid owner, int type, string title)
        {
            var old = GetLayerStyle(owner, type);
            using (var dialog = new Form { Text = title, Width = 350, Height = 250, StartPosition = FormStartPosition.CenterParent })
            using (var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 6 })
            {
                var visible = new CheckBox { Checked = old?.Visible ?? true, Text = "Visible", AutoSize = true };
                var min = new TextBox { Text = (old?.Minimum ?? 0).ToString("R", CultureInfo.InvariantCulture), Dock = DockStyle.Fill };
                var max = new TextBox { Text = (old?.Maximum ?? 1).ToString("R", CultureInfo.InvariantCulture), Dock = DockStyle.Fill };
                var opacity = new TextBox { Text = (old?.Opacity ?? 1).ToString("R", CultureInfo.InvariantCulture), Dock = DockStyle.Fill };
                Color chosen = old?.Color ?? Color.White;
                var color = new Button { Text = "Choose color", BackColor = chosen, Dock = DockStyle.Fill };
                color.Click += (sender, args) => { using (var picker = new ColorDialog { Color = chosen }) if (picker.ShowDialog(dialog) == DialogResult.OK) { chosen = picker.Color; color.BackColor = chosen; } };
                table.Controls.Add(visible, 1, 0);
                table.Controls.Add(new Label { Text = "Minimum", AutoSize = true }, 0, 1); table.Controls.Add(min, 1, 1);
                table.Controls.Add(new Label { Text = "Maximum", AutoSize = true }, 0, 2); table.Controls.Add(max, 1, 2);
                table.Controls.Add(new Label { Text = "Opacity (0–1)", AutoSize = true }, 0, 3); table.Controls.Add(opacity, 1, 3);
                table.Controls.Add(color, 1, 4);
                var ok = new Button { Text = "Apply", Dock = DockStyle.Fill };
                ok.Click += (sender, args) =>
                {
                    if (!double.TryParse(min.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double lo)
                        || !double.TryParse(max.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double hi)
                        || !double.TryParse(opacity.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double alpha)
                        || double.IsNaN(lo) || double.IsInfinity(lo) || double.IsNaN(hi) || double.IsInfinity(hi)
                        || double.IsNaN(alpha) || double.IsInfinity(alpha) || !(lo < hi) || alpha < 0 || alpha > 1)
                    { MessageBox.Show(dialog, "Enter a finite increasing range and opacity from 0 to 1."); return; }
                    RecordUndoEvent("Voxel layer settings");
                    layerStyles[(owner, type)] = new LayerStyle { Visible = visible.Checked, Minimum = lo, Maximum = hi, Opacity = alpha, Color = chosen };
                    layerStyleRevision++;
                    lastCompositeLayers = Array.Empty<(VoxelField, (int, int, double, double, int, bool, bool, bool, bool, bool, bool))>();
                    dialog.DialogResult = DialogResult.OK;
                };
                table.Controls.Add(ok, 1, 5); dialog.Controls.Add(table);
                if (dialog.ShowDialog() == DialogResult.OK) ExpireSolution(true);
            }
        }

        public override bool Write(GH_IWriter writer)
        {
            var ci = CultureInfo.InvariantCulture;
            writer.SetInt32("VoxelVolumeDisplayMode", (int)volumeDisplayMode);
            writer.SetString("VoxelLayerStyles", string.Join("\n", layerStyles.Select(pair => string.Join(",",
                pair.Key.Owner.ToString("N"), pair.Key.Type.ToString(ci), pair.Value.Visible ? "1" : "0",
                pair.Value.Minimum.ToString("R", ci), pair.Value.Maximum.ToString("R", ci),
                pair.Value.Opacity.ToString("R", ci), pair.Value.Color.ToArgb().ToString(ci)))));
            return base.Write(writer);
        }

        void ReadLayerStyles(GH_IReader reader)
        {
            layerStyles.Clear();
            string data = null;
            if (!reader.TryGetString("VoxelLayerStyles", ref data) || string.IsNullOrEmpty(data)) return;
            var ci = CultureInfo.InvariantCulture;
            foreach (string line in data.Split('\n'))
            {
                var p = line.Split(',');
                if (p.Length != 7 || !Guid.TryParseExact(p[0], "N", out Guid owner) || !int.TryParse(p[1], out int type)
                    || !double.TryParse(p[3], NumberStyles.Float, ci, out double lo) || !double.TryParse(p[4], NumberStyles.Float, ci, out double hi)
                    || !double.TryParse(p[5], NumberStyles.Float, ci, out double opacity) || !int.TryParse(p[6], out int color)
                    || double.IsNaN(lo) || double.IsInfinity(lo) || double.IsNaN(hi) || double.IsInfinity(hi)
                    || !(lo < hi) || double.IsNaN(opacity) || opacity < 0 || opacity > 1) continue;
                layerStyles[(owner, type)] = new LayerStyle { Visible = p[2] == "1", Minimum = lo, Maximum = hi, Opacity = opacity, Color = Color.FromArgb(color) };
            }
            layerStyleRevision++;
        }
    }
}
