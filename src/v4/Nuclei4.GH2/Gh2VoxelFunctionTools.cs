using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Grasshopper2.Components;
using Grasshopper2.Doc;
using Grasshopper2.Parameters;
using Grasshopper2.UI;
using GrasshopperIO;
using Nuclei4;
using Rhino.Geometry;

namespace Nuclei4.GH2
{
    public enum Gh2PeriodicSurfacePreset
    {
        [UiName("Gyroid")] Gyroid = 1,
        [UiName("Schwarz D")] SchwarzD = 2,
        [UiName("Schwarz G")] SchwarzG = 3,
        [UiName("Schwarz P")] SchwarzP = 4,
        [UiName("Neovius")] Neovius = 5,
        [UiName("Diamond")] Diamond = 6,
        [UiName("P W Hybrid")] PWHybrid = 7,
        [UiName("IWP")] IWP = 9,
        [UiName("Fischer-Koch S")] FischerKochS = 10,
        [UiName("Lidinoid")] Lidinoid = 11,
        [UiName("Twisted Sheets")] TwistedSheets = 12,
        [UiName("Interference Field")] InterferenceField = 14,
        [UiName("Tanglecube")] Tanglecube = 15,
        [UiName("Trefoil Knot")] TrefoilKnot = 16,
        [UiName("Warped Caves")] WarpedCaves = 18
    }

    /// <summary>Applies V4's sequential separable voxel-value blend.</summary>
    [IoId("0a968da4-646c-41fb-b48c-7e1d6c258d94")]
    public sealed class Gh2VoxelValuesBlendAll : NucleiGh2Component
    {
        public Gh2VoxelValuesBlendAll()
            : base(new Nomen("Voxel Values Blend", "Voxel Values Blend", "Nuclei", "Environment")) { }
        public Gh2VoxelValuesBlendAll(IReader reader) : base(reader) {
            Gh2VoxelTypeChoices.MigratePresets(this);
        }

        protected override void AddInputs(InputAdder adder)
        {
            adder.AddGeneric("Voxels", "voxels", "Connects to Voxel Constructor.", Access.Item);
            Gh2VoxelTypeChoices.AddPresets(adder, "Type of voxel value.");
            adder.AddNumber("Blend Strength", "blendStrength", "Strength of Blend. Values between 0 and 1.", Gh2Input.Number(0.25), Access.Item, Requirement.MayBeMissing);
            adder.AddInteger("Blend Range", "range", "The range of blend.", Gh2Input.Integer(1), Access.Item, Requirement.MayBeMissing);
            adder.AddInteger("Blend Iterations", "iterations", "Number of blend iterations.", Gh2Input.Integer(1), Access.Item, Requirement.MayBeMissing);
            var wrap = adder.AddBoolean("Wrap Blend", "wrap", "Boundary conditions.", Access.Item, Requirement.MayBeMissing);
            wrap.Set(new[] { false });
        }

        protected override void AddOutputs(OutputAdder adder) =>
            adder.AddGeneric("Output Voxels", "voxels", "Output Voxels.", Access.Item);

        protected override void Process(IDataAccess access)
        {
            Gh2VoxelTypeChoices.MigrateList(this);
            VoxelField inputField = Gh2DataAccess.GetVoxelField(access, 0, Globals.voxelSize);
            if (inputField == null) return;

            access.GetItem(1, out int valueIndex);
            access.GetItem(2, out double diffuse);
            access.GetItem(3, out int diffuseRange);
            access.GetItem(4, out int blendIterations);
            access.GetItem(5, out bool wrapBoundaries);

            if ((valueIndex < 0 || valueIndex > 6) && valueIndex != VoxelPreviewField.AntFood)
            {
                access.SetItem(0, inputField);
                return;
            }

            if (diffuse > 1) diffuse = 1;
            diffuse *= 0.5;
            blendIterations += blendIterations % 2;
            if (blendIterations < 2) blendIterations = 2;

            VoxelGridData data = inputField.Data;
            bool tridimensional = data.ResX > 1 && data.ResY > 1 && data.ResZ > 1;
            Globals.tridimensional = tridimensional;
            if (diffuse <= 0 || data.ActiveCount == 0)
            {
                access.SetItem(0, inputField);
                return;
            }

            if (diffuseRange < 0) diffuseRange = 0;
            double[] weights = PrecomputeWeights(diffuseRange);
            float[] current = new float[data.Count];
            float[] next = new float[data.Count];
            Parallel.For(0, data.Count, flatIndex => current[flatIndex] = (float)inputField.GetScalarValue(valueIndex, flatIndex));

            bool planarXY = false;
            bool planarXZ = false;
            bool planarYZ = false;
            if (data.ResX == 1) planarYZ = true;
            if (data.ResY == 1) { planarXY = false; planarXZ = true; planarYZ = false; }
            if (data.ResZ == 1) { planarXY = true; planarXZ = false; planarYZ = false; }
            if (tridimensional) { planarXY = false; planarXZ = false; planarYZ = false; }

            for (int iteration = 0; iteration < blendIterations; iteration++)
            {
                if ((iteration & 1) == 0)
                {
                    if (!planarYZ) RunAxisPass(data, weights, diffuseRange, 0, diffuse, wrapBoundaries, valueIndex, ref current, ref next);
                    if (!planarXZ) RunAxisPass(data, weights, diffuseRange, 1, diffuse, wrapBoundaries, valueIndex, ref current, ref next);
                    if (!planarXY) RunAxisPass(data, weights, diffuseRange, 2, diffuse, wrapBoundaries, valueIndex, ref current, ref next);
                }
                else
                {
                    if (!planarXY) RunAxisPass(data, weights, diffuseRange, 2, diffuse, wrapBoundaries, valueIndex, ref current, ref next);
                    if (!planarXZ) RunAxisPass(data, weights, diffuseRange, 1, diffuse, wrapBoundaries, valueIndex, ref current, ref next);
                    if (!planarYZ) RunAxisPass(data, weights, diffuseRange, 0, diffuse, wrapBoundaries, valueIndex, ref current, ref next);
                }
            }

            access.SetItem(0, inputField.WithData(data.WithScalarMapValues(valueIndex, current, transform: true)));
        }

        static void RunAxisPass(VoxelGridData data, double[] weights, int range, int axis, double diffuse, bool wrap,
            int valueIndex, ref float[] current, ref float[] next)
        {
            float[] source = current;
            float[] destination = next;
            Parallel.For(0, data.ActiveCount, ordinal =>
            {
                int flatIndex = data.ActiveFlatIndexAt(ordinal);
                data.CoordinatesFromFlatIndex(flatIndex, out int x, out int y, out int z);
                double neighbourSum = 0;
                for (int offset = -range; offset <= range; offset++)
                {
                    int nx = x, ny = y, nz = z;
                    if (axis == 0) nx += offset;
                    else if (axis == 1) ny += offset;
                    else nz += offset;
                    if (wrap)
                    {
                        if (nx < 0) nx += data.ResX;
                        if (nx >= data.ResX) nx -= data.ResX;
                        if (ny < 0) ny += data.ResY;
                        if (ny >= data.ResY) ny -= data.ResY;
                        if (nz < 0) nz += data.ResZ;
                        if (nz >= data.ResZ) nz -= data.ResZ;
                    }
                    if (nx < 0 || nx >= data.ResX || ny < 0 || ny >= data.ResY || nz < 0 || nz >= data.ResZ) continue;
                    int neighbourIndex = data.FlatIndex(nx, ny, nz);
                    if (!data.IsWalkableFlatIndex(neighbourIndex)) continue;
                    double neighbourValue = source[neighbourIndex];
                    if (neighbourValue != -1) neighbourSum += neighbourValue * weights[offset + range];
                }
                double value = source[flatIndex] * (1 - diffuse) + diffuse * neighbourSum;
                if ((valueIndex == 0 || valueIndex == 1) && value != -1)
                    value = Math.Max(0, Math.Min(1, value));
                destination[flatIndex] = (float)value;
            });
            float[] swap = current;
            current = next;
            next = swap;
        }

        static double[] PrecomputeWeights(int range)
        {
            int total = (range + 1) * 2 + 1;
            double[] expanded = new double[total];
            double weightSum = 0;
            for (int i = 0; i < total; i++)
            {
                double n = Math.PI * (i - (range + 1)) / (range + 1);
                expanded[i] = (1 + Math.Cos(n)) / 2;
                weightSum += expanded[i];
            }
            double[] weights = new double[total - 2];
            for (int i = 1; i < total - 1; i++) weights[i - 1] = expanded[i] / weightSum;
            return weights;
        }
    }

    /// <summary>Selects voxels near a V4 periodic or user-defined function surface.</summary>
    [IoId("99408ead-53f2-4ecb-8d3d-afd2f4dca58c")]
    public sealed class Gh2VoxelPeriodicSurface : NucleiGh2ModularComponent
    {
        const string MinimumDescription = "Minimum distance in model units. Supplied reversed ranges are sorted. Thin walls retain neighboring voxels bracketing the wall; rasterized centers can extend beyond the requested interval. Function distances are approximate, on both sides of the surface.";
        const string MaximumDescription = "Maximum distance in model units. An omitted maximum grows from minRange if needed. Range width is at least one voxel size; thin walls additionally retain bracketing voxel pairs for at least two neighboring layers total, subject to available input voxels. Function distances are approximate. Limited to available input voxels and grid-resolved features.";
        internal static readonly int[] Values = { 1, 2, 3, 4, 5, 6, 7, 9, 10, 11, 12, 14, 15, 16, 18 };
        internal static readonly string[] Names = { "Gyroid", "Schwarz D", "Schwarz G", "Schwarz P", "Neovius", "Diamond", "P W Hybrid", "IWP", "Fischer-Koch S", "Lidinoid", "Twisted Sheets", "Interference Field", "Tanglecube", "Trefoil Knot", "Warped Caves" };
        internal static readonly string[] Formulas =
        {
            "cos(x)*sin(y)+cos(y)*sin(z)+cos(z)*sin(x)",
            "cos(x)*cos(y)*cos(z)-sin(x)*sin(y)*sin(z)",
            "sin(x)*cos(y)+sin(z)*cos(x)+sin(y)*cos(z)",
            "-cos(x)+cos(y)+cos(z)",
            "3*(cos(x)+cos(y)+cos(z))+4*cos(x)*cos(y)*cos(z)",
            "sin(x)*sin(y)*sin(z)+sin(x)*cos(y)*cos(z)+cos(x)*sin(y)*cos(z)+cos(x)*cos(y)*sin(z)",
            "cos(x)+cos(y)+cos(z)+4*cos(x)*cos(y)*cos(z)",
            "2*(cos(x)*cos(y)+cos(y)*cos(z)+cos(z)*cos(x))-cos(2*x)-cos(2*y)-cos(2*z)",
            "cos(2*x)*sin(y)*cos(z)+cos(2*y)*sin(z)*cos(x)+cos(2*z)*sin(x)*cos(y)",
            "sin(2*x)*cos(y)*sin(z)+sin(2*y)*cos(z)*sin(x)+sin(2*z)*cos(x)*sin(y)-cos(2*x)*cos(2*y)-cos(2*y)*cos(2*z)-cos(2*z)*cos(2*x)+0.3",
            "y*cos(z+0.12*z*z*z)-x*sin(z+0.12*z*z*z)",
            "sin(x*y)+sin(y*z)+sin(z*x)",
            "x*x*x*x-5*x*x+y*y*y*y-5*y*y+z*z*z*z-5*z*z+11.8",
            TrefoilFormula(),
            "sin(x+0.8*sin(1.7*y+0.6*sin(z)))+sin(y+0.8*sin(1.3*z+0.6*sin(x)))+sin(z+0.8*sin(1.5*x+0.6*sin(y)))"
        };
        GpuPeriodicSurface gpu;
        long selectedVoxelCount;

        public Gh2VoxelPeriodicSurface()
            : base(new Nomen("Function Attractor", "Function Attractor", "Nuclei", "Environment"))
        { DocumentChanged += OnDocumentChanged; }
        public Gh2VoxelPeriodicSurface(IReader reader) : base(reader) { DocumentChanged += OnDocumentChanged; }

        protected override void AddInputs(ModularInputAdder adder)
        {
            var color = Eto.Drawing.Colors.Transparent;
            adder.AddGeneric("Voxels", "voxels", "Voxels from Construct Voxels or a voxel selection; preserves voxel settings.", "", color, Access.Item, Requirement.MustExist);
            adder.AddEnum("Surface", "surface", "Predefined function; a connected Custom formula overrides this selection.", "", color, Gh2PeriodicSurfacePreset.Gyroid, Access.Item, Requirement.MayBeMissing);
            var custom = adder.AddText("Custom", "custom", "Function f(x,y,z); supports arithmetic and Math trig, hyperbolic, Abs, Sqrt, Pow, Exp, Log, Log10, Floor, Ceiling, Min, Max, PI and E.", "", color, Access.Item, Requirement.MayBeMissing);
            custom.Set(new[] { string.Empty });
            var scale = adder.AddNumber("Scale", "scale", "Coordinate span across each grid axis; 2*pi gives one period for periodic presets.", "", color, Access.Item, Requirement.MustExist);
            scale.Hint = Gh2Input.Number(2 * Math.PI);
            scale.Set(new[] { 2 * Math.PI });
            var iso = adder.AddNumber("Iso Value", "isoValue", "Function level defining the surface: f(x,y,z) = isoValue.", "", color, Access.Item, Requirement.MustExist);
            iso.Hint = Gh2Input.Number(0);
            iso.Set(new[] { 0.0 });
            var minimum = adder.AddNumber("Minimum Range", "minRange", MinimumDescription, "", color, Access.Item, Requirement.MustExist);
            minimum.Hint = Gh2Input.Number(0);
            minimum.Set(new[] { 0.0 });
            var maximum = adder.AddNumber("Maximum Range", "maxRange", MaximumDescription, "", color, Access.Item, Requirement.MustExist);
            maximum.Hint = Gh2Input.Number(2);
            maximum.Set(new[] { 2.0 });
        }

        protected override void AddOutputs(ModularOutputAdder adder)
        {
            var color = Eto.Drawing.Colors.Transparent;
            adder.AddGeneric("Output Voxels", "voxels", "Selected voxels.", "", color, Access.Item);
            adder.AddHiddenPoint("Output Voxel Positions", "voxelPosition", "Selected centers; hidden by default and computed only when connected.", "Optional outputs", color, Access.Twig);
            adder.AddInteger("Output Voxel Indices", "voxelIndex", "Zero-based ordinals in the output selection; computed only when connected.", "", color, Access.Twig);
        }

        protected override void PreProcess(Solution solution)
        {
            base.PreProcess(solution);
            selectedVoxelCount = 0;
        }

        protected override void PostProcess(Solution solution, FleetingCustomData customData)
        {
            base.PostProcess(solution, customData);
            Label = "Voxels: " + selectedVoxelCount.ToString(CultureInfo.InvariantCulture);
        }

        protected override void Process(IDataAccess access)
        {
            VoxelField field = Gh2DataAccess.GetVoxelField(access, 0, Globals.voxelSize);
            if (field == null) return;
            bool useCustom = Parameters.Inputs.ElementAt(2).Inputs.Count > 0;
            access.GetItem(2, out string custom);
            int surface = 1;
            double scale = 2 * Math.PI, iso = 0, minimum = 0, maximum = 2;
            if (!access.GetItem(1, out surface)) surface = 1;
            if (!access.GetItem(3, out scale)) scale = 2 * Math.PI;
            if (!access.GetItem(4, out iso)) iso = 0;
            if (!access.GetItem(5, out minimum)) minimum = 0;
            if (!access.GetItem(6, out maximum)) maximum = 2;

            if (useCustom && string.IsNullOrWhiteSpace(custom))
            {
                access.AddError("Custom is connected but contains no formula.", "Supply f(x,y,z), or disconnect Custom to use Surface.");
                return;
            }
            int preset = surface == 8 ? 0 : Array.IndexOf(Values, surface);
            if (!useCustom && preset < 0)
            {
                access.AddError("Choose a valid surface from the value list.", "Connect a supported surface value.");
                return;
            }
            if (!FiniteFloat(scale) || !FiniteFloat(iso))
            {
                access.AddError("Use finite scale/isoValue within float range.", "Set finite numeric inputs.");
                return;
            }
            bool maximumSupplied = Parameters.Inputs.ElementAt(6).Inputs.Count > 0 || maximum != 2.0;
            try { VoxelAttractorRange.Normalize(ref minimum, ref maximum, field.VoxelSize, maximumSupplied); }
            catch (ArgumentException error)
            {
                access.AddError(error.Message, "Use finite, nonnegative ranges and a positive voxel size.");
                return;
            }
            if (maximum > float.MaxValue)
            {
                access.AddError("The effective range exceeds GPU float precision.", "Use a smaller maximum range.");
                return;
            }

            try
            {
                string formula = GpuPeriodicSurface.Translate(useCustom ? custom : Formulas[preset]);
                VoxelGridData data = field.Data;
                VoxelGridData output = data;
                if (data.Count > 0 && data.ActiveCount > 0)
                {
                    if (gpu == null) gpu = new GpuPeriodicSurface();
                    int[] selection = !useCustom && preset >= 10
                        ? gpu.SelectCentered(data, formula, (float)scale, (float)iso, (float)minimum, (float)maximum)
                        : gpu.Select(data, formula, (float)scale, (float)iso, (float)minimum, (float)maximum);
                    output = data.WithActiveWords(selection);
                }
                access.SetItem(0, field.WithData(output));
                selectedVoxelCount += output.ActiveCount;
                if (Parameters.Outputs.ElementAt(1).Outputs.Count > 0)
                {
                    var positions = new Point3d[output.ActiveCount];
                    for (int i = 0; i < positions.Length; i++) positions[i] = output.CenterPoint(output.ActiveFlatIndexAt(i));
                    access.SetTwig(1, positions, null, null);
                }
                if (Parameters.Outputs.ElementAt(2).Outputs.Count > 0)
                    access.SetTwig(2, Enumerable.Range(0, output.ActiveCount).ToArray(), null, null);
            }
            catch (Exception error)
            {
                gpu?.Dispose();
                gpu = null;
                access.AddError("GPU Function Attractor: " + error.Message, "Check the formula, GPU availability and range inputs.");
            }
        }

        void OnDocumentChanged(object sender, EventArgs args)
        {
            if (Document == null) { gpu?.Dispose(); gpu = null; }
        }

        static bool FiniteFloat(double value) => !double.IsNaN(value) && !double.IsInfinity(value) && Math.Abs(value) <= float.MaxValue;

        static string TrefoilFormula()
        {
            const string r2 = "(x*x+y*y+z*z)", d = "(1+x*x+y*y+z*z)";
            string real = "(8*x*(x*x-3*y*y)-" + d + "*(4*z*z-(" + r2 + "-1)*(" + r2 + "-1)))";
            string imag = "(8*y*(3*x*x-y*y)-4*z*(" + r2 + "-1)*" + d + ")";
            return "(" + real + "*" + real + "+" + imag + "*" + imag + ")/pow(" + d + ",6)-0.02";
        }
    }
}
