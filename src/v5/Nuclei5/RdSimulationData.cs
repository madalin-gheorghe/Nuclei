using System;
using System.Collections.Generic;
using System.Linq;
using Rhino.Geometry;
using Vortice.Direct3D11;

namespace Nuclei5
{
    internal sealed class RdGrid
    {
        internal readonly int Nx, Ny;
        internal int Nz => 1;
        internal readonly double CellSize;
        internal int Count => Nx * Ny;

        internal RdGrid(int nx, int ny, int nz, double cellSize)
        {
            if (nz != 1)
                throw new ArgumentException("RD is planar and requires Nz = 1.");
            if (nx <= 0 || ny <= 0 || (long)nx * ny > GpuRdSession.MaximumCells)
                throw new ArgumentException("Nx and Ny must be positive with at most 4,194,304 cells overall.");
            if (!(cellSize > 0) || !Rhino.RhinoMath.IsValidDouble(cellSize)
                || !Rhino.RhinoMath.IsValidDouble(Math.Max(nx, ny) * cellSize))
                throw new ArgumentException("Cell size must be positive and produce finite world bounds.");
            Nx = nx;
            Ny = ny;
            CellSize = cellSize;
        }

        internal Point3d Center(int index)
        {
            return new Point3d((index / Ny + 0.5) * CellSize, (index % Ny + 0.5) * CellSize, 0.5 * CellSize);
        }

        internal BoundingBox Bounds => new BoundingBox(Point3d.Origin, new Point3d(Nx * CellSize, Ny * CellSize, CellSize));
        // Both models describe world-origin, axis-aligned lattices. VoxelGridData
        // has no translation or rotation, so no coordinate transform is needed.
        internal static RdGrid FromVoxels(VoxelField field)
        {
            var data = field.Data;
            if (!data.AllVoxelsActive)
                throw new ArgumentException("RD requires a full XY grid. The connected voxel field is partial.");
            return new RdGrid(data.ResX, data.ResY, data.ResZ, data.VoxelSize);
        }

        internal bool AlignedWith(RdGrid other) =>
            other != null && Nx == other.Nx && Ny == other.Ny && CellSize == other.CellSize;

        public override string ToString() => $"RD grid {Nx} × {Ny} × 1 · cell size {CellSize:G}";
    }

    internal sealed class RdSeedDescription
    {
        readonly Point3d[] centers;
        readonly int[] cells;
        readonly double[] aValues, bValues;
        readonly double radius;
        readonly bool defaultCenter;

        internal RdSeedDescription(IReadOnlyList<Point3d> centers, IReadOnlyList<int> cells, double radius,
            IReadOnlyList<double> aValues, IReadOnlyList<double> bValues, bool defaultCenter)
        {
            if (!Rhino.RhinoMath.IsValidDouble(radius) || radius < 0)
                throw new ArgumentException("Radius must be finite and nonnegative.");
            if (centers.Any(point => !point.IsValid) || cells.Any(index => index < 0))
                throw new ArgumentException("Seed centers must be finite and cell indices must be nonnegative.");

            int count = defaultCenter ? 1 : centers.Count + cells.Count;
            if (!ValidSeedValues(aValues, count) || !ValidSeedValues(bValues, count))
                throw new ArgumentException("Supply one A and B value or one pair per seed. All concentrations must be in [0,1].");

            this.centers = centers.ToArray();
            this.cells = cells.ToArray();
            this.radius = radius;
            this.aValues = aValues.ToArray();
            this.bValues = bValues.ToArray();
            this.defaultCenter = defaultCenter;
        }

        internal void Validate(RdGrid grid)
        {
            if (cells.Any(index => index >= grid.Count))
                throw new ArgumentException("Seed cell indices must be between 0 and " + (grid.Count - 1) + ".");
        }

        internal void Paint(RdGrid grid, float[] a, float[] b)
        {
            if (defaultCenter)
                PaintDisk(grid, a, b, grid.Nx * 0.5, grid.Ny * 0.5, radius,
                    Select(aValues, 0), Select(bValues, 0));
            for (int i = 0; i < centers.Length; i++)
            {
                var point = centers[i];
                PaintDisk(grid, a, b, point.X / grid.CellSize, point.Y / grid.CellSize, radius,
                    Select(aValues, i), Select(bValues, i));
            }
            for (int i = 0; i < cells.Length; i++)
            {
                int index = cells[i];
                a[index] = Select(aValues, centers.Length + i);
                b[index] = Select(bValues, centers.Length + i);
            }
        }

        static bool ValidSeedValues(IReadOnlyList<double> values, int count) =>
            (values.Count == 1 || values.Count == count) && values.All(RdSettingsData.Unit);

        static float Select(double[] values, int index) => (float)values[values.Length == 1 ? 0 : index];

        static void PaintDisk(RdGrid grid, float[] a, float[] b, double cx, double cy, double radius, float av, float bv)
        {
            if (double.IsInfinity(cx) || double.IsInfinity(cy)) return;
            double minX = Math.Max(0, Math.Ceiling(cx - radius - 0.5));
            double minY = Math.Max(0, Math.Ceiling(cy - radius - 0.5));
            double maxX = Math.Min(grid.Nx - 1, Math.Floor(cx + radius - 0.5));
            double maxY = Math.Min(grid.Ny - 1, Math.Floor(cy + radius - 0.5));
            if (minX > maxX || minY > maxY) return;

            for (int x = (int)minX; x <= (int)maxX; x++)
            for (int y = (int)minY; y <= (int)maxY; y++)
            {
                double dx = Math.Abs(x + 0.5 - cx), dy = Math.Abs(y + 0.5 - cy);
                bool inside = radius == 0 ? dx == 0 && dy == 0
                    : (dx / radius) * (dx / radius) + (dy / radius) * (dy / radius) <= 1;
                if (!inside) continue;
                int index = x * grid.Ny + y;
                a[index] = av;
                b[index] = bv;
            }
        }

        public override string ToString() => defaultCenter ? "RD seed at the grid center"
            : $"RD seed · {centers.Length} disks, {cells.Length} exact cells";
    }

    internal sealed class RdSeededGrid
    {
        internal readonly RdGrid Grid;
        internal readonly RdSeedDescription Description;
        readonly float[] a, b;
        internal readonly long Signature;

        internal RdSeededGrid(RdGrid grid, float[] a, float[] b)
            : this(grid, (float[])a.Clone(), (float[])b.Clone(), null) { }

        RdSeededGrid(RdGrid grid, float[] a, float[] b, RdSeedDescription description)
        {
            Grid = grid;
            Description = description;
            this.a = a;
            this.b = b;
            long signature = RdSignature.Add(1469598103934665603L, (long)grid.Nx);
            signature = RdSignature.Add(signature, (long)grid.Ny);
            signature = RdSignature.Add(signature, grid.CellSize);
            signature = RdSignature.Add(signature, this.a);
            Signature = RdSignature.Add(signature, this.b);
        }

        internal static RdSeededGrid Bake(RdGrid grid, IReadOnlyList<object> seeds)
        {
            for (int i = 0; i < seeds.Count; i++)
            {
                if (seeds[i] is RdSeedDescription description) description.Validate(grid);
                else if (seeds[i] is RdSeededGrid baked)
                {
                    if (!grid.AlignedWith(baked.Grid))
                        throw new ArgumentException("Baked RD seed grid does not match Voxels. Check X and Y dimensions and cell size.");
                    if (i > 0 && baked.Description == null)
                        throw new ArgumentException("An RD seed without its original seed description must be first.");
                    if (seeds.Count == 1) return baked;
                }
                else throw new ArgumentException("Connect only RD Seed values to Initial Conditions.");
            }

            var a = new float[grid.Count];
            var b = new float[grid.Count];
            for (int i = 0; i < a.Length; i++) a[i] = 1;
            foreach (object value in seeds)
            {
                var baked = value as RdSeededGrid;
                var description = baked?.Description ?? value as RdSeedDescription;
                if (description != null) description.Paint(grid, a, b);
                else
                {
                    Array.Copy(baked.a, a, a.Length);
                    Array.Copy(baked.b, b, b.Length);
                }
            }
            return new RdSeededGrid(grid, a, b, seeds.Count == 1 ? seeds[0] as RdSeedDescription : null);
        }

        internal GpuRdSession Start(RdSettingsData settings, ID3D11Device device, ID3D11DeviceContext context)
        {
            return settings.Start(Grid, a, b, device, context);
        }

        public override string ToString() => "Seeded " + Grid;
    }

    internal sealed class RdSettingsData
    {
        internal readonly float Da, Db, Feed, Kill, Dt;
        internal readonly bool Periodic;
        internal readonly int Substeps;
        internal readonly RdSpatialData Spatial;
        internal string FeedSource => feedMap == null ? "scalar" : "map";
        internal string KillSource => killMap == null ? "scalar" : "map";
        readonly float[] feedMap, killMap;
        internal readonly long Signature;

        internal RdSettingsData(double da, double db, double feed, double kill, double dt, bool periodic,
            float[] feedMap, float[] killMap) : this(da, db, feed, kill, dt, periodic, feedMap, killMap, 1) { }

        internal RdSettingsData(double da, double db, double feed, double kill, double dt, bool periodic,
            float[] feedMap, float[] killMap, double substeps)
            : this(da, db, feed, kill, dt, periodic, feedMap, killMap, substeps, RdSpatialData.Empty) { }

        internal RdSettingsData(double da, double db, double feed, double kill, double dt, bool periodic,
            float[] feedMap, float[] killMap, double substeps, RdSpatialData spatial)
        {
            Spatial = spatial ?? RdSpatialData.Empty;
            if (!(substeps >= 1 && substeps <= GpuRdSession.MaximumSubsteps && substeps == Math.Truncate(substeps)))
                throw new ArgumentException("Substeps must be a whole number from 1 to 64.");
            Substeps = (int)substeps;
            if (!Nonnegative(da) || !Nonnegative(db) || !Nonnegative(dt) || dt == 0
                || 4 * dt * Math.Max(da, db) > 1)
                throw new ArgumentException("Da and Db must be finite and nonnegative. The timestep must be positive and satisfy 4 × dt × max(Da, Db) ≤ 1.");
            if (!Unit(feed) || !Unit(kill))
                throw new ArgumentException("Authored Feed and Kill must be in [0,1].");

            Da = (float)da;
            Db = (float)db;
            Dt = (float)dt;
            // Keep the accepted CFL boundary when conversion to float rounds upward.
            if (4.0 * Dt * Math.Max(Da, Db) > 1.0)
                Dt *= 0.9999999f;
            if (Dt <= 0)
                throw new ArgumentException("Timestep is too small for float32.");

            Feed = (float)feed;
            Kill = (float)kill;
            Periodic = periodic;
            this.feedMap = feedMap == null ? null : (float[])feedMap.Clone();
            this.killMap = killMap == null ? null : (float[])killMap.Clone();

            long signature = RdSignature.Add(1469598103934665603L, Da);
            signature = RdSignature.Add(signature, Db);
            signature = RdSignature.Add(signature, Feed);
            signature = RdSignature.Add(signature, Kill);
            signature = RdSignature.Add(signature, Dt);
            signature = RdSignature.Add(signature, Periodic ? 1L : 0L);
            signature = RdSignature.Add(signature, (long)Substeps);
            signature = RdSignature.Add(signature, this.feedMap);
            signature = RdSignature.Add(signature, this.killMap);
            Signature = RdSignature.Add(signature, Spatial.Signature);
        }

        internal void ValidateGrid(RdGrid grid)
        {
            ValidateMap(feedMap, "Feed", grid.Count);
            ValidateMap(killMap, "Kill", grid.Count);
            Spatial.ValidateShape(grid.Count);
            if (Spatial.Enabled) RdSpatialValidation.Validate(Spatial, grid.Nx, grid.Ny, Da, Db, Dt, Periodic, null);
        }

        internal GpuRdSession Start(RdGrid grid, float[] a, float[] b, ID3D11Device device, ID3D11DeviceContext context)
        {
            return new GpuRdSession(grid.Nx, grid.Ny, a, b, Da, Db, Feed, Kill, Dt, Periodic, feedMap, killMap, device, context, Substeps, Spatial);
        }

        internal void Prepare(GpuRdSession session)
        {
            session.PrepareRuntime(Da, Db, Feed, Kill, Dt, Periodic, feedMap, killMap, Substeps, Spatial);
        }

        internal static bool Unit(double value) => value >= 0 && value <= 1;
        static bool Nonnegative(double value) => value >= 0 && value <= float.MaxValue;

        static void ValidateMap(float[] map, string name, int count)
        {
            if (map != null && map.Length != count)
                throw new ArgumentException($"{name} map has {map.Length} values. The selected RD grid requires {count} in flat order.");
        }

        public override string ToString() => $"Gray–Scott · Da {Da:G} · Db {Db:G} · F {Feed:G} · K {Kill:G} · dt {Dt:G} · {Substeps} substeps";
    }

    internal sealed class RdSetupData
    {
        internal readonly Guid Id;
        internal readonly RdSeededGrid Seed;
        internal readonly RdSettingsData Settings;
        internal RdGrid Grid => Seed.Grid;
        internal readonly long InputSignature;

        internal RdSetupData(Guid id, RdSeededGrid seed, RdSettingsData settings)
        {
            settings.ValidateGrid(seed.Grid);
            Id = id;
            Seed = seed;
            Settings = settings;
            InputSignature = RdSignature.Add(seed.Signature, settings.Signature);
        }

        internal bool AlignedWith(RdSetupData other) => Id == other.Id && Grid.AlignedWith(other.Grid)
            && Settings.Periodic == other.Settings.Periodic;

        internal GpuRdSession CreateSession(ID3D11Device device = null, ID3D11DeviceContext context = null)
        {
            return Seed.Start(Settings, device, context);
        }

        public override string ToString() => "RD Setup · " + Grid;
    }

    internal sealed class RdStateData
    {
        internal readonly Guid SetupId;
        internal readonly RdGrid Grid;
        internal readonly GpuRdSession Session;
        internal readonly int Tick;
        internal readonly long Generation;

        internal RdStateData(RdSetupData setup, GpuRdSession session)
        {
            SetupId = setup.Id;
            Grid = setup.Grid;
            Session = session;
            Tick = session.Tick;
            Generation = session.Generation;
        }

        public override string ToString() => $"RD · {Grid.Nx} × {Grid.Ny} · tick {Tick}";
    }

    internal static class RdSignature
    {
        internal static long Add(long hash, long value) => unchecked((hash ^ value) * 1099511628211L);
        internal static long Add(long hash, double value) => Add(hash, BitConverter.DoubleToInt64Bits(value));

        internal static long Add(long hash, float[] values)
        {
            if (values == null) return Add(hash, -1L);
            hash = Add(hash, (long)values.Length);
            foreach (float value in values) hash = Add(hash, (double)value);
            return hash;
        }
    }
}

