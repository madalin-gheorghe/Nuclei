using System;
using System.Linq;
using System.Windows.Forms;
using GH_IO.Serialization;
using Rhino;
using Rhino.Display;

namespace Nuclei5
{
    public partial class Preview_Voxel
    {
        enum VolumeDisplayMode { Auto, Translucent, Opaque }
        VolumeDisplayMode volumeDisplayMode = VolumeDisplayMode.Auto;

        void ReadVolumeDisplayMode(GH_IReader reader)
        {
            int stored = 0;
            reader.TryGetInt32("VoxelVolumeDisplayMode", ref stored);
            volumeDisplayMode = stored >= 0 && stored <= 2 ? (VolumeDisplayMode)stored : VolumeDisplayMode.Auto;
        }

        void AppendVolumeDisplayMenu(ToolStripDropDown menu)
        {
            if (!DisplayLayers().Any(layer => layer.voxel != null && layer.voxel.ResX > 1
                && layer.voxel.ResY > 1 && layer.voxel.ResZ > 1)) return;

            var display = new ToolStripMenuItem("Volume display");
            foreach (VolumeDisplayMode value in Enum.GetValues(typeof(VolumeDisplayMode)))
            {
                VolumeDisplayMode selected = value;
                var item = new ToolStripMenuItem(selected.ToString()) { Checked = volumeDisplayMode == selected, CheckOnClick = false };
                item.ToolTipText = selected == VolumeDisplayMode.Auto ? "Wireframe and Ghosted: translucent; Shaded, Arctic and Rendered: opaque. Standard GPU slime density preview." : selected == VolumeDisplayMode.Translucent ? "Luminous Honey 128" : "D4 satin-gold first-hit surface";
                item.Click += (sender, args) => SetVolumeDisplayMode(selected);
                display.DropDownItems.Add(item);
            }
            menu.Items.Add(display);
        }

        void SetVolumeDisplayMode(VolumeDisplayMode mode)
        {
            if (volumeDisplayMode == mode) return;
            RecordUndoEvent("Voxel volume display mode");
            volumeDisplayMode = mode;
            RhinoDoc.ActiveDoc?.Views.Redraw();
        }

        internal VolumePreviewStyle ResolveVolumeDisplayStyle(RhinoViewport viewport)
        {
            if (volumeDisplayMode == VolumeDisplayMode.Translucent) return VolumePreviewStyle.Translucent;
            if (volumeDisplayMode == VolumeDisplayMode.Opaque) return VolumePreviewStyle.Opaque;
            var mode = viewport?.DisplayMode;
            if (mode == null) return VolumePreviewStyle.Translucent;
            if (mode.Id == DisplayModeDescription.ShadedId || mode.Id == DisplayModeDescription.RenderedId ||
                string.Equals(mode.EnglishName, "Arctic", StringComparison.OrdinalIgnoreCase))
                return VolumePreviewStyle.Opaque;
            return VolumePreviewStyle.Translucent;
        }
    }
}
