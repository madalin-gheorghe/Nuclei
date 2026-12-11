// Grasshopper Script Instance
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using Rhino.Geometry;
using Grasshopper;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Data;
using Grasshopper.Kernel.Types;

public class Script_Instance : GH_ScriptInstance
{
    private void RunScript(List<Point3d> points, List<double> values,
        List<object> colours, int nx, int ny, int stride, Vector3d offset,
        ref object locations, ref object texts, ref object contrasts)
    {
        if (stride < 1 || nx < 1 || ny < 1 || points.Count != nx * ny ||
            values.Count != points.Count || colours.Count != points.Count)
            throw new ArgumentException("The complete point, value and colour grids must agree.");

        var p = new List<Point3d>();
        var t = new List<string>();
        var c = new List<object>();
        // Voxel order is x-major, then y. Sample each selected column and row
        // directly, so nested data-tree paths cannot merge or overwrite cells.
        for (int x = 0; x < nx; x += stride)
        for (int y = 0; y < ny; y += stride)
        {
            int i = x * ny + y;
            p.Add(points[i] + offset);
            double v = Math.Floor(values[i] * 100.0) / 100.0;
            t.Add(v.ToString("0.##", CultureInfo.InvariantCulture));
            Color shade = ToColour(colours[i]);
            // Inverting a mid-grey yields mid-grey again. Pick a readable
            // black or white label instead of losing the central values.
            double light = 0.2126 * Linear(shade.R) + 0.7152 * Linear(shade.G) + 0.0722 * Linear(shade.B);
            c.Add(NativeColour(light > 0.179 ? Color.Black : Color.White));
        }
        locations = p; texts = t; contrasts = c;
    }

    private static Color ToColour(object value)
    {
        if (value is Color) return (Color)value;
        // GH2 supplies its native colour type when generic inputs are used.
        // Convert through its public ToEto API without a plugin-specific reference.
        var method = value.GetType().GetMethod("ToEto", Type.EmptyTypes);
        if (method == null) throw new ArgumentException("Unsupported gradient colour.");
        object eto = method.Invoke(value, null);
        Func<string, int> channel = name => Math.Max(0, Math.Min(255,
            (int)Math.Round(Convert.ToDouble(eto.GetType().GetProperty(name).GetValue(eto)) * 255)));
        return Color.FromArgb(255, channel("R"), channel("G"), channel("B"));
    }

    private static object NativeColour(Color colour)
    {
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (assembly.GetName().Name != "Grasshopper2") continue;
            var type = assembly.GetType("Grasshopper2.Types.Colour.Colour", true);
            var method = type.GetMethod("FromRgb", new[] { typeof(double), typeof(double), typeof(double), typeof(float) });
            return method.Invoke(null, new object[] { colour.R / 255.0, colour.G / 255.0, colour.B / 255.0, 1.0f });
        }
        throw new InvalidOperationException("GH2 colour conversion is unavailable.");
    }

    private static double Linear(byte channel)
    {
        double v = channel / 255.0;
        return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
    }
}
