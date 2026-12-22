using System;
using System.Collections.Generic;
using System.Linq;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Data;

namespace Nuclei5
{
    public sealed partial class RdSettings
    {
        const int SpatialStart = 9;
        static readonly (string Name, string Label, string Description)[] SpatialPorts =
        {
            ("Diffusion A", "Da Map", "Nonnegative diffusion of A. Each face uses the average of both cells."),
            ("Diffusion B", "Db Map", "Nonnegative diffusion of B. Each face uses the average of both cells."),
            ("Reaction scale", "Reaction", "Scale the A to B conversion from 0 to 1. Feed and Kill remain active."),
            ("Activity", "Activity", "Cells below 0.5 remain fixed and can exchange with active neighbors."),
            ("Obstacle", "Wall", "Cells at or above 0.5 remain fixed and block exchange including diagonal corners."),
            ("Direction angle", "Angle", "Degrees from X, rounded to the closest undirected axis at 0, 45, 90 or 135 degrees."),
            ("Direction strength", "Strength", "Anisotropy from 0 (isotropic) to 1 (preferred axis only)."),
            ("Velocity X", "Vx", "Signed X velocity in cells per RD time unit."),
            ("Velocity Y", "Vy", "Signed Y velocity in cells per RD time unit.")
        };
        static void RegisterSpatial(GH_InputParamManager p)
        {
            foreach (var port in SpatialPorts)
            {
                int i = p.AddNumberParameter(port.Name, port.Label, port.Description
                    + " Supply one value or a complete flat map.", GH_ParamAccess.list);
                p[i].Optional = true;
                p[i].DataMapping = GH_DataMapping.Flatten;
            }
        }

        RdSpatialData ReadSpatial(IGH_DataAccess da)
        {
            float[][] channels = null;
            for (int k = 0; k < SpatialPorts.Length; k++)
            {
                int index = SpatialStart + k;
                var values = new List<double>();
                if (!da.GetDataList(index, values) && Params.Input[index].SourceCount == 0) continue;
                if (values.Count == 0 || values.Count > GpuRdSession.MaximumCells || values.Any(x => !(Math.Abs(x) <= float.MaxValue)))
                    throw new ArgumentException(SpatialPorts[k].Name + " requires a finite scalar or a map on the RD grid.");
                if (channels == null) channels = new float[SpatialPorts.Length][];
                channels[k] = values.ConvertAll(v => (float)v).ToArray();
            }
            return channels == null ? RdSpatialData.Empty : new RdSpatialData(channels);
        }
    }
}
