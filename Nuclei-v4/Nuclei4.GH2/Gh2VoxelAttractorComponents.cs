using System;
using System.Collections.Generic;
using System.Linq;
using Eto.Forms;
using Grasshopper2.Components;
using Grasshopper2.Doc;
using Grasshopper2.Data;
using Grasshopper2.Parameters;
using Grasshopper2.UI;
using GrasshopperIO;
using Nuclei4;
using Rhino.Geometry;

namespace Nuclei4.GH2
{
    public abstract class Gh2VoxelAttractorComponent : NucleiGh2Component, IContextMenuAware
    {
        static readonly Name DistanceModeKey = new Name("DistanceMode");
        protected int distanceMode;
        string modeUpgradeIssue;

        protected Gh2VoxelAttractorComponent(Nomen nomen) : base(nomen) { }
        protected Gh2VoxelAttractorComponent(IReader reader)
            : this(Gh2ModeMenu.Upgrade(reader, "Distance Mode", DistanceModeKey, 0), true) { }
        private Gh2VoxelAttractorComponent(IReader reader, bool prepared) : base(reader)
        {
            SetDistanceMode(reader.TryRead(DistanceModeKey, 0));
            modeUpgradeIssue = reader.TryRead(Gh2ModeMenu.UpgradeIssueKey, "");
        }
        internal void SetDistanceMode(int mode)
        {
            distanceMode = mode == -1 || mode == 1 || mode == 2 ? mode : 0;
            modeUpgradeIssue = null;
        }
        public override void Store(IWriter writer)
        {
            writer.Integer32(DistanceModeKey, distanceMode);
            if (!string.IsNullOrEmpty(modeUpgradeIssue)) writer.String(Gh2ModeMenu.UpgradeIssueKey, modeUpgradeIssue);
            base.Store(writer);
        }
        public void AppendToMenu(ContextMenu menu) => Gh2ModeMenu.Append(menu, distanceMode, new[] { 0, 1, 2 }, mode =>
        {
            SetDistanceMode(mode);
            if (Document != null && SolutionServer.EnableSolutions) Document.Solution.DelayedExpire(this);
            else Expire();
        });
        protected bool CheckMode(IDataAccess access)
        {
            if (string.IsNullOrEmpty(modeUpgradeIssue)) return true;
            access.AddError(modeUpgradeIssue, "Choose Minimum, Maximum or Average from the component menu after reviewing the old connection.");
            return false;
        }
    }

    static class Gh2VoxelAttractorStatus
    {
        internal static void AddVoxelCount(IDataAccess access, int count) =>
            access.AddMessage(Message.Remark("Voxels: " + count,
                "Total number of voxels in the selected field."));
    }

    /// <summary>Selects voxel cells within a distance band of point attractors.</summary>
    [IoId("a0ac8ea3-c26e-4852-8e48-e507d0cc6132")]
    public sealed class Gh2VoxelAttractorPoint : Gh2VoxelAttractorComponent
    {
        public Gh2VoxelAttractorPoint()
            : base(new Nomen("Point Attractor for Voxels", "Point Attractor for Voxels", "Nuclei", "Environment")) { }
        public Gh2VoxelAttractorPoint(IReader reader) : base(reader) { }

        protected override void AddInputs(InputAdder adder)
        {
            adder.AddGeneric("Voxels", "voxels", "Input voxel field.", Access.Item);
            var points = adder.AddPoint("Attractor Points", "attractorPoints", "Point attractors; points in one voxel cell share the first point.", Access.Twig, Requirement.MustExist);
            points.Modifiers = points.Modifiers.WithFlatten();
            adder.AddNumber("Minimum Range", "minRange", VoxelAttractorRange.MinimumDescription, Gh2Input.Number(0), Access.Item, Requirement.MustExist);
            adder.AddNumber("Maximum Range", "maxRange", VoxelAttractorRange.MaximumDescription, Gh2Input.Number(1), Access.Item, Requirement.MustExist);
            var invertSelection = adder.AddBoolean("Invert Voxel Selection", "invertSelection", "Invert the selected voxel mask.", Access.Item, Requirement.MustExist);
            invertSelection.Set(new[] { false });
        }

        protected override void AddOutputs(OutputAdder adder)
        {
            adder.AddGeneric("Output Voxels", "voxels", "Selected voxel field.", Access.Item);
            adder.AddPoint("Output Voxel Positions", "voxelPosition", "Selected voxel centers grouped by closest attractor.", Access.Tree);
            adder.AddNumber("Output Distances to Voxels", "voxelDistance", "Distance values grouped by closest attractor.", Access.Tree);
            adder.AddInteger("Output Voxel Indices", "voxelIndex", "Selected voxel ordinal grouped by closest attractor.", Access.Tree);
        }

        protected override void Process(IDataAccess access)
        {
            if (!CheckMode(access)) return;
            VoxelField field = Gh2DataAccess.GetVoxelField(access, 0, Globals.voxelSize);
            Point3d[] inputPoints = Gh2DataAccess.GetTwigItems<Point3d>(access, 1);
            access.GetItem(2, out double minimum);
            access.GetItem(3, out double maximum);
            access.GetItem(4, out bool invert);
            if (field == null)
            {
                access.AddWarning("A valid voxel field is required.", "Connect a Voxel Field to the Voxels input.");
                Gh2VoxelAttractorStatus.AddVoxelCount(access, 0);
                return;
            }

            VoxelGridData input = field.Data;
            if (input.Count == 0 || input.VoxelSize <= 0)
            {
                Gh2VoxelAttractorStatus.AddVoxelCount(access, 0);
                return;
            }
            bool maxSupplied = Parameters.Inputs.ElementAt(3).Inputs.Count > 0 || maximum != 1.0;
            try { VoxelAttractorRange.Normalize(ref minimum, ref maximum, input.VoxelSize, maxSupplied); }
            catch (ArgumentException error)
            {
                access.AddError(error.Message, "Use finite, nonnegative ranges and a valid voxel size.");
                Gh2VoxelAttractorStatus.AddVoxelCount(access, 0);
                return;
            }

            Point3d[] attractors = UniqueCellPoints(input, inputPoints);
            double rangeMinimum = Math.Min(minimum, maximum);
            double rangeMaximum = Math.Max(minimum, maximum);
            var selected = new VoxelSelectionBuilder(input.Count);
            for (int a = 0; a < attractors.Length; a++)
            {
                Point3d attractor = attractors[a];
                Func<Point3d, double> distanceTo = center => attractor.DistanceTo(center);
                for (int ordinal = 0; ordinal < input.ActiveCount; ordinal++)
                {
                    int flatIndex = input.ActiveFlatIndexAt(ordinal);
                    Point3d center = input.CenterPoint(flatIndex);
                    double distance = attractor.DistanceTo(center);
                    if (VoxelAttractorBand.Contains(input, flatIndex, distance, distanceTo, rangeMinimum, rangeMaximum))
                        selected.Set(flatIndex);
                }
            }
            if (invert) selected.Invert();
            selected.IntersectWith(input);
            VoxelField output = field.WithData(selected.ApplyTo(input));
            access.SetItem(0, output);

            int branchCount = invert ? 1 : attractors.Length;
            var positions = CreateBranches<Point3d>(branchCount);
            var distances = CreateBranches<double>(branchCount);
            var indices = CreateBranches<int>(branchCount);
            VoxelGridData result = output.Data;
            for (int ordinal = 0; ordinal < result.ActiveCount; ordinal++)
            {
                int flatIndex = result.ActiveFlatIndexAt(ordinal);
                Point3d center = result.CenterPoint(flatIndex);
                int owner = invert ? 0 : -1;
                double closest = double.PositiveInfinity;
                double farthest = 0;
                double sum = 0;
                int count = 0;
                for (int a = 0; a < attractors.Length; a++)
                {
                    double distance = attractors[a].DistanceTo(center);
                    if (double.IsNaN(distance) || double.IsInfinity(distance) || distance < 0) continue;
                    if (!invert && !VoxelAttractorBand.Contains(input, flatIndex, distance,
                        point => attractors[a].DistanceTo(point), rangeMinimum, rangeMaximum)) continue;
                    if (distance < closest)
                    {
                        closest = distance;
                        if (!invert) owner = a;
                    }
                    if (distanceMode == 1 && distance > farthest) farthest = distance;
                    if (distanceMode == 2) sum += distance;
                    count++;
                }
                if (owner < 0 || owner >= positions.Length) continue;
                positions[owner].Add(center);
                indices[owner].Add(ordinal);
                if (count > 0 && distanceMode != -1)
                {
                    if (distanceMode == 1) distances[owner].Add(farthest);
                    else if (distanceMode == 2) distances[owner].Add(sum / count);
                    else distances[owner].Add(closest);
                }
            }
            access.SetTree(1, BuildTree(positions));
            access.SetTree(2, BuildTree(distances));
            access.SetTree(3, BuildTree(indices));
            Gh2VoxelAttractorStatus.AddVoxelCount(access, result.ActiveCount);
        }

        static Point3d[] UniqueCellPoints(VoxelGridData data, Point3d[] points)
        {
            var seen = new HashSet<int>();
            var unique = new List<Point3d>();
            foreach (Point3d point in points)
            {
                int x = VoxelIndex(point.X, data.VoxelSize);
                int y = VoxelIndex(point.Y, data.VoxelSize);
                int z = VoxelIndex(point.Z, data.VoxelSize);
                if (x < 0 || x >= data.ResX || y < 0 || y >= data.ResY || z < 0 || z >= data.ResZ) continue;
                int index = data.FlatIndex(x, y, z);
                if (seen.Add(index)) unique.Add(point);
            }
            return unique.ToArray();
        }

        internal static int VoxelIndex(double coordinate, double size) =>
            Convert.ToInt32((coordinate - Math.Abs(coordinate % size)) / size);

        internal static List<T>[] CreateBranches<T>(int count)
        {
            var branches = new List<T>[count];
            for (int i = 0; i < count; i++) branches[i] = new List<T>();
            return branches;
        }

        internal static ITree BuildTree<T>(List<T>[] branches)
        {
            var trees = new List<ITree>();
            for (int i = 0; i < branches.Length; i++)
            {
                if (branches[i].Count == 0) continue;
                trees.Add(Garden.TreeFromList(new Grasshopper2.Data.Path(new[] { i }), branches[i], null, null));
            }
            if (trees.Count == 0) return Garden.TreeFromList(Array.Empty<T>(), null, null);
            return Garden.MergeITrees(trees.ToArray());
        }
    }

    /// <summary>Selects voxel cells within a distance band of curve attractors.</summary>
    [IoId("59741edd-30fb-42a7-93cb-26f7dee3e03b")]
    public sealed class Gh2VoxelAttractorCurve : Gh2VoxelAttractorComponent
    {
        public Gh2VoxelAttractorCurve()
            : base(new Nomen("Curve Attractor for Voxels", "Curve Attractor for Voxels", "Nuclei", "Environment")) { }
        public Gh2VoxelAttractorCurve(IReader reader) : base(reader) { }

        protected override void AddInputs(InputAdder adder)
        {
            adder.AddGeneric("Voxels", "voxels", "Input voxel field.", Access.Item);
            var curves = adder.AddCurve("Attractor Curves", "attractorCurves", "Curve attractors.", Access.Twig, Requirement.MustExist);
            curves.Modifiers = curves.Modifiers.WithFlatten();
            adder.AddNumber("Minimum Range", "minRange", VoxelAttractorRange.MinimumDescription, Gh2Input.Number(0), Access.Item, Requirement.MustExist);
            adder.AddNumber("Maximum Range", "maxRange", VoxelAttractorRange.MaximumDescription, Gh2Input.Number(1), Access.Item, Requirement.MustExist);
            var invertSelection = adder.AddBoolean("Invert Voxel Selection", "invertSelection", "Invert the selected voxel mask.", Access.Item, Requirement.MustExist);
            invertSelection.Set(new[] { false });
        }

        protected override void AddOutputs(OutputAdder adder)
        {
            adder.AddGeneric("Output Voxels", "voxels", "Selected voxel field.", Access.Item);
            adder.AddPoint("Output Voxel Positions", "voxelPosition", "Selected voxel centers grouped by closest curve.", Access.Tree);
            adder.AddNumber("Output Distances to Voxels", "voxelDistance", "Distance values grouped by closest curve.", Access.Tree);
            adder.AddInteger("Output Voxel Indices", "voxelIndex", "Selected voxel ordinal grouped by closest curve.", Access.Tree);
        }

        protected override void Process(IDataAccess access)
        {
            VoxelField field = Gh2DataAccess.GetVoxelField(access, 0, Globals.voxelSize);
            Curve[] inputCurves = Gh2DataAccess.GetTwigItems<Curve>(access, 1);
            access.GetItem(2, out double minimum);
            access.GetItem(3, out double maximum);
            access.GetItem(4, out bool invert);
            if (!CheckMode(access)) return;
            if (field == null)
            {
                access.AddWarning("A valid voxel field is required.", "Connect a Voxel Field to the Voxels input.");
                Gh2VoxelAttractorStatus.AddVoxelCount(access, 0);
                return;
            }
            VoxelGridData input = field.Data;
            if (input.Count == 0 || input.VoxelSize <= 0)
            {
                Gh2VoxelAttractorStatus.AddVoxelCount(access, 0);
                return;
            }
            bool maxSupplied = Parameters.Inputs.ElementAt(3).Inputs.Count > 0 || maximum != 1.0;
            try { VoxelAttractorRange.Normalize(ref minimum, ref maximum, input.VoxelSize, maxSupplied); }
            catch (ArgumentException error)
            {
                access.AddError(error.Message, "Use finite, nonnegative ranges and a valid voxel size.");
                Gh2VoxelAttractorStatus.AddVoxelCount(access, 0);
                return;
            }

            Curve[] curves = inputCurves;
            double rangeMinimum = Math.Min(minimum, maximum);
            double rangeMaximum = Math.Max(minimum, maximum);
            bool pairBand = VoxelAttractorBand.NeedsPairs(rangeMinimum, rangeMaximum, input.VoxelSize);
            double searchMaximum = VoxelAttractorBand.SearchMaximum(rangeMinimum, rangeMaximum, input.VoxelSize);
            double minimumSquared = pairBand ? 0 : rangeMinimum * rangeMinimum;
            double maximumSquared = searchMaximum * searchMaximum;
            int maximumRange = Convert.ToInt32(Math.Ceiling(searchMaximum / input.VoxelSize));
            List<Point3d> samples = CollectSamples(input, curves);
            var selected = new VoxelSelectionBuilder(input.Count);

            foreach (Point3d point in samples)
            {
                int centerX = Gh2VoxelAttractorPoint.VoxelIndex(point.X, input.VoxelSize);
                int centerY = Gh2VoxelAttractorPoint.VoxelIndex(point.Y, input.VoxelSize);
                int centerZ = Gh2VoxelAttractorPoint.VoxelIndex(point.Z, input.VoxelSize);
                for (int x = centerX - maximumRange; x <= centerX + maximumRange; x++)
                {
                    if (x < 0 || x >= input.ResX) continue;
                    double dx = (x * input.VoxelSize + input.VoxelSize / 2) - point.X;
                    double dxSquared = dx * dx;
                    for (int y = centerY - maximumRange; y <= centerY + maximumRange; y++)
                    {
                        if (y < 0 || y >= input.ResY) continue;
                        double dy = (y * input.VoxelSize + input.VoxelSize / 2) - point.Y;
                        double dxySquared = dxSquared + dy * dy;
                        if (dxySquared > maximumSquared) continue;
                        for (int z = centerZ - maximumRange; z <= centerZ + maximumRange; z++)
                        {
                            if (z < 0 || z >= input.ResZ) continue;
                            double dz = (z * input.VoxelSize + input.VoxelSize / 2) - point.Z;
                            double distanceSquared = dxySquared + dz * dz;
                            if (distanceSquared >= minimumSquared && distanceSquared <= maximumSquared)
                                selected.Set(input.FlatIndex(x, y, z));
                        }
                    }
                }
            }

            if (!invert || rangeMinimum != 0)
            {
                selected.Filter(flatIndex =>
                {
                    Point3d center = input.CenterPoint(flatIndex);
                    for (int curveIndex = 0; curveIndex < curves.Length; curveIndex++)
                    {
                        if (TryCurveDistance(curves[curveIndex], center, out double distance) &&
                            VoxelAttractorBand.Contains(input, flatIndex, distance,
                                point => TryCurveDistance(curves[curveIndex], point, out double adjacentDistance) ? adjacentDistance : double.NaN,
                                rangeMinimum, rangeMaximum)) return true;
                    }
                    return false;
                });
            }
            if (invert) selected.Invert();
            selected.IntersectWith(input);
            VoxelField output = field.WithData(selected.ApplyTo(input));
            access.SetItem(0, output);
            WriteOutputs(access, input, output.Data, curves, rangeMinimum, rangeMaximum, invert, distanceMode);
            Gh2VoxelAttractorStatus.AddVoxelCount(access, output.Data.ActiveCount);
        }

        static List<Point3d> CollectSamples(VoxelGridData data, Curve[] curves)
        {
            var seen = new HashSet<int>();
            var samples = new List<Point3d>();
            foreach (Curve curve in curves)
            {
                if (curve == null) continue;
                Point3d[] points;
                if (curve.GetLength() > data.VoxelSize * 1.4)
                    curve.DivideByLength(data.VoxelSize * 0.7, true, out points);
                else
                    points = new[] { curve.PointAtStart, curve.PointAtEnd };
                if (points == null) continue;
                foreach (Point3d point in points)
                {
                    int x = Gh2VoxelAttractorPoint.VoxelIndex(point.X, data.VoxelSize);
                    int y = Gh2VoxelAttractorPoint.VoxelIndex(point.Y, data.VoxelSize);
                    int z = Gh2VoxelAttractorPoint.VoxelIndex(point.Z, data.VoxelSize);
                    if (x < 0 || x >= data.ResX || y < 0 || y >= data.ResY || z < 0 || z >= data.ResZ) continue;
                    if (seen.Add(data.FlatIndex(x, y, z))) samples.Add(point);
                }
            }
            return samples;
        }

        static bool TryCurveDistance(Curve curve, Point3d point, out double distance)
        {
            distance = 0;
            if (curve == null || !curve.ClosestPoint(point, out double parameter)) return false;
            distance = curve.PointAt(parameter).DistanceTo(point);
            return !double.IsNaN(distance) && !double.IsInfinity(distance);
        }

        static void WriteOutputs(IDataAccess access, VoxelGridData input, VoxelGridData result, Curve[] curves,
            double minimum, double maximum, bool invert, int distanceMode)
        {
            int branchCount = invert ? 1 : curves.Length;
            var positions = Gh2VoxelAttractorPoint.CreateBranches<Point3d>(branchCount);
            var distances = Gh2VoxelAttractorPoint.CreateBranches<double>(branchCount);
            var indices = Gh2VoxelAttractorPoint.CreateBranches<int>(branchCount);
            for (int ordinal = 0; ordinal < result.ActiveCount; ordinal++)
            {
                int flatIndex = result.ActiveFlatIndexAt(ordinal);
                Point3d center = result.CenterPoint(flatIndex);
                int owner = invert ? 0 : -1;
                double closest = double.PositiveInfinity, farthest = 0, sum = 0;
                int count = 0;
                for (int c = 0; c < curves.Length; c++)
                {
                    if (!TryCurveDistance(curves[c], center, out double distance)) continue;
                    if (!invert && !VoxelAttractorBand.Contains(input, flatIndex, distance,
                        point => TryCurveDistance(curves[c], point, out double adjacentDistance) ? adjacentDistance : double.NaN,
                        minimum, maximum)) continue;
                    if (distance < closest) { closest = distance; if (!invert) owner = c; }
                    if (distanceMode == 1 && distance > farthest) farthest = distance;
                    if (distanceMode == 2) sum += distance;
                    count++;
                }
                if (owner < 0 || owner >= positions.Length) continue;
                positions[owner].Add(center);
                indices[owner].Add(ordinal);
                if (count > 0 && distanceMode != -1)
                    distances[owner].Add(distanceMode == 1 ? farthest : distanceMode == 2 ? sum / count : closest);
            }
            access.SetTree(1, Gh2VoxelAttractorPoint.BuildTree(positions));
            access.SetTree(2, Gh2VoxelAttractorPoint.BuildTree(distances));
            access.SetTree(3, Gh2VoxelAttractorPoint.BuildTree(indices));
        }
    }

    /// <summary>Selects voxel cells within a distance band of mesh attractors.</summary>
    [IoId("6bb5c231-45a2-4fd8-8698-93da2b8631aa")]
    public sealed class Gh2VoxelAttractorMesh : Gh2VoxelAttractorComponent
    {
        public Gh2VoxelAttractorMesh()
            : base(new Nomen("Mesh Attractor for Voxel", "Mesh Attractor for Voxel", "Nuclei", "Environment")) { }
        public Gh2VoxelAttractorMesh(IReader reader) : base(reader) { }

        protected override void AddInputs(InputAdder adder)
        {
            adder.AddGeneric("Voxels", "voxels", "Input voxel field.", Access.Item);
            var meshes = adder.AddMesh("Attractor Meshes", "attractorMeshes", "Mesh attractors.", Access.Twig, Requirement.MustExist);
            meshes.Modifiers = meshes.Modifiers.WithFlatten();
            adder.AddNumber("Minimum Range", "minRange", VoxelAttractorRange.MinimumDescription, Gh2Input.Number(0), Access.Item, Requirement.MustExist);
            adder.AddNumber("Maximum Range", "maxRange", VoxelAttractorRange.MaximumDescription, Gh2Input.Number(1), Access.Item, Requirement.MustExist);
            var invertSelection = adder.AddBoolean("Invert Voxel Selection", "invertSelection", "Invert the selected voxel mask.", Access.Item, Requirement.MustExist);
            invertSelection.Set(new[] { false });
        }

        protected override void AddOutputs(OutputAdder adder)
        {
            adder.AddGeneric("Output Voxels", "voxels", "Selected voxel field.", Access.Item);
            adder.AddPoint("Output Voxel Positions", "voxelPosition", "Selected voxel centers grouped by closest mesh.", Access.Tree);
            adder.AddNumber("Output Distances to Voxels", "voxelDistance", "Distance values grouped by closest mesh.", Access.Tree);
            adder.AddInteger("Output Voxel Indices", "voxelIndex", "Selected voxel ordinal grouped by closest mesh.", Access.Tree);
        }

        protected override void Process(IDataAccess access)
        {
            VoxelField field = Gh2DataAccess.GetVoxelField(access, 0, Globals.voxelSize);
            Mesh[] inputMeshes = Gh2DataAccess.GetTwigItems<Mesh>(access, 1);
            access.GetItem(2, out double minimum);
            access.GetItem(3, out double maximum);
            access.GetItem(4, out bool invert);
            if (!CheckMode(access)) return;
            if (field == null)
            {
                access.AddWarning("A valid voxel field is required.", "Connect a Voxel Field to the Voxels input.");
                Gh2VoxelAttractorStatus.AddVoxelCount(access, 0);
                return;
            }
            VoxelGridData input = field.Data;
            if (input.Count == 0 || input.VoxelSize <= 0)
            {
                Gh2VoxelAttractorStatus.AddVoxelCount(access, 0);
                return;
            }
            bool maxSupplied = Parameters.Inputs.ElementAt(3).Inputs.Count > 0 || maximum != 1.0;
            try { VoxelAttractorRange.Normalize(ref minimum, ref maximum, input.VoxelSize, maxSupplied); }
            catch (ArgumentException error)
            {
                access.AddError(error.Message, "Use finite, nonnegative ranges and a valid voxel size.");
                Gh2VoxelAttractorStatus.AddVoxelCount(access, 0);
                return;
            }

            Mesh[] meshes = inputMeshes;
            double rangeMinimum = Math.Min(minimum, maximum);
            double rangeMaximum = Math.Max(minimum, maximum);
            double searchMaximum = VoxelAttractorBand.SearchMaximum(rangeMinimum, rangeMaximum, input.VoxelSize);
            var selected = new VoxelSelectionBuilder(input.Count);
            for (int meshIndex = 0; meshIndex < meshes.Length; meshIndex++)
            {
                Mesh mesh = meshes[meshIndex];
                if (mesh == null) continue;
                BoundingBox bounds = mesh.GetBoundingBox(true);
                if (!bounds.IsValid) continue;
                bounds.Inflate(searchMaximum);
                int minX = ClampVoxelIndex(Gh2VoxelAttractorPoint.VoxelIndex(bounds.Min.X, input.VoxelSize), input.ResX);
                int minY = ClampVoxelIndex(Gh2VoxelAttractorPoint.VoxelIndex(bounds.Min.Y, input.VoxelSize), input.ResY);
                int minZ = ClampVoxelIndex(Gh2VoxelAttractorPoint.VoxelIndex(bounds.Min.Z, input.VoxelSize), input.ResZ);
                int maxX = ClampVoxelIndex(Gh2VoxelAttractorPoint.VoxelIndex(bounds.Max.X, input.VoxelSize), input.ResX);
                int maxY = ClampVoxelIndex(Gh2VoxelAttractorPoint.VoxelIndex(bounds.Max.Y, input.VoxelSize), input.ResY);
                int maxZ = ClampVoxelIndex(Gh2VoxelAttractorPoint.VoxelIndex(bounds.Max.Z, input.VoxelSize), input.ResZ);
                Func<Point3d, double> distanceTo = center => Distance(mesh, center);
                for (int x = minX; x <= maxX; x++)
                for (int y = minY; y <= maxY; y++)
                for (int z = minZ; z <= maxZ; z++)
                {
                    int flatIndex = input.FlatIndex(x, y, z);
                    double distance = distanceTo(input.CenterPoint(flatIndex));
                    if (VoxelAttractorBand.Contains(input, flatIndex, distance, distanceTo, rangeMinimum, rangeMaximum))
                        selected.Set(flatIndex);
                }
            }
            if (invert) selected.Invert();
            selected.IntersectWith(input);
            VoxelField output = field.WithData(selected.ApplyTo(input));
            access.SetItem(0, output);
            WriteOutputs(access, input, output.Data, meshes, rangeMinimum, rangeMaximum, invert, distanceMode);
            Gh2VoxelAttractorStatus.AddVoxelCount(access, output.Data.ActiveCount);
        }

        static double Distance(Mesh mesh, Point3d center)
        {
            if (mesh == null) return double.NaN;
            Point3d closest = mesh.ClosestPoint(center);
            return closest == Point3d.Unset ? double.NaN : closest.DistanceTo(center);
        }

        static int ClampVoxelIndex(int index, int count)
        {
            if (index < 0) return 0;
            if (index >= count) return count - 1;
            return index;
        }

        static void WriteOutputs(IDataAccess access, VoxelGridData input, VoxelGridData result, Mesh[] meshes,
            double minimum, double maximum, bool invert, int distanceMode)
        {
            int branchCount = invert ? 1 : meshes.Length;
            var positions = Gh2VoxelAttractorPoint.CreateBranches<Point3d>(branchCount);
            var distances = Gh2VoxelAttractorPoint.CreateBranches<double>(branchCount);
            var indices = Gh2VoxelAttractorPoint.CreateBranches<int>(branchCount);
            for (int ordinal = 0; ordinal < result.ActiveCount; ordinal++)
            {
                int flatIndex = result.ActiveFlatIndexAt(ordinal);
                Point3d center = result.CenterPoint(flatIndex);
                int owner = invert ? 0 : -1;
                double closest = double.PositiveInfinity, farthest = 0, sum = 0;
                int count = 0;
                for (int m = 0; m < meshes.Length; m++)
                {
                    double distance = Distance(meshes[m], center);
                    if (double.IsNaN(distance) || double.IsInfinity(distance) || distance < 0) continue;
                    if (!invert && !VoxelAttractorBand.Contains(input, flatIndex, distance, point => Distance(meshes[m], point), minimum, maximum)) continue;
                    if (distance < closest) { closest = distance; if (!invert) owner = m; }
                    if (distanceMode == 1 && distance > farthest) farthest = distance;
                    if (distanceMode == 2) sum += distance;
                    count++;
                }
                if (owner < 0 || owner >= positions.Length) continue;
                positions[owner].Add(center);
                indices[owner].Add(ordinal);
                if (count > 0 && distanceMode != -1)
                    distances[owner].Add(distanceMode == 1 ? farthest : distanceMode == 2 ? sum / count : closest);
            }
            access.SetTree(1, Gh2VoxelAttractorPoint.BuildTree(positions));
            access.SetTree(2, Gh2VoxelAttractorPoint.BuildTree(distances));
            access.SetTree(3, Gh2VoxelAttractorPoint.BuildTree(indices));
        }
    }
}
