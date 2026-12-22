using System;
using System.Collections.Generic;

namespace Nuclei5
{
    // Validate immutable authored data and enforced recipe intervals before staging any writes.
    internal static class RdSpatialValidation
    {
        // Offsets are opposite pairs. Axis IDs follow the four undirected 45 degree sectors.
        static readonly int[] Dx = { -1, 1, 0, 0, -1, 1, -1, 1 };
        static readonly int[] Dy = { 0, 0, -1, 1, -1, 1, 1, -1 };
        static readonly int[] Axis = { 0, 0, 2, 2, 1, 1, 3, 3 };

        readonly struct Channel
        {
            readonly float[] map;
            readonly float lower, upper;

            internal Channel(RdSpatialData data, RdField field, float da, float db,
                IReadOnlyDictionary<RdField, (float Min, float Max)> bounds)
            {
                int k = RdSpatialData.Index(field);
                if (bounds != null && bounds.TryGetValue(field, out var range))
                {
                    map = null;
                    lower = range.Min;
                    upper = range.Max;
                }
                else
                {
                    map = data.Values[k]?.Length > 1 ? data.Values[k] : null;
                    lower = upper = data.Fallback(k, da, db);
                }
            }

            internal float Min(int i) => map == null ? lower : map[i];
            internal float Max(int i) => map == null ? upper : map[i];
            internal bool Zero => map == null && lower == 0 && upper == 0;

            // Both velocities on an axis use the same cell value. A live signed
            // interval cannot point out through both opposite faces at maximum speed.
            internal double Outgoing(int i, int negative, int positive)
            {
                if (negative < 0 && positive < 0) return 0;
                if (lower != upper)
                    return Math.Max(negative < 0 ? 0 : -lower, positive < 0 ? 0 : upper);
                double v = Max(i);
                return (negative < 0 ? 0 : Math.Max(0, -0.5 * (v + Max(negative))))
                     + (positive < 0 ? 0 : Math.Max(0, 0.5 * (v + Max(positive))));
            }
        }

        static int Sector(float degrees) => (int)Math.Floor(((double)degrees % 180 + 22.5) / 45) & 3;

        // A variable live angle can select any sector crossed by its clamp interval.
        static int Axes(Channel angle, int i)
        {
            float lo = angle.Min(i), hi = angle.Max(i);
            int first = Sector(lo);
            if (lo == hi) return 1 << first;
            if ((double)hi - lo >= 135) return 15;
            int last = Sector(hi);
            int mask = 1 << first;
            while (first != last)
            {
                first = (first + 1) & 3;
                mask |= 1 << first;
            }
            return mask;
        }

        // Maximum sum of weights at one endpoint. All directions at the center
        // share a single angle and strength. Neighbor intervals are independent.
        static double Weight(int cardinal, int preferred, Channel strength, int i)
        {
            int delta = preferred - cardinal;
            return cardinal + delta * (double)(delta > 0 ? strength.Max(i) : strength.Min(i));
        }

        internal static void Validate(RdSpatialData data, int nx, int ny, float da, float db,
            float dt, bool periodic, IReadOnlyDictionary<RdField, (float Min, float Max)> bounds)
        {
            if (nx <= 0 || ny <= 0 || (long)nx * ny > GpuRdSession.MaximumCells)
                throw new ArgumentOutOfRangeException(nameof(nx), "Invalid RD spatial grid dimensions.");
            if (!GpuRdSession.Finite(dt) || dt <= 0)
                throw new ArgumentException("RD spatial timestep must be positive and finite.");
            RdSpatialData.ValidateValue(RdField.Da, da);
            RdSpatialData.ValidateValue(RdField.Db, db);
            data = data ?? RdSpatialData.Empty;
            data.ValidateShape(nx * ny);
            if (bounds != null)
            {
                foreach (var pair in bounds)
                {
                    if (pair.Key < RdField.Da || pair.Key > RdField.VelocityY) continue;
                    RdSpatialData.ValidateValue(pair.Key, pair.Value.Min);
                    RdSpatialData.ValidateValue(pair.Key, pair.Value.Max);
                    if (pair.Value.Min > pair.Value.Max)
                        throw new ArgumentException($"Reversed RD clamp interval for {pair.Key}.");
                }
            }

            Channel Read(RdField key) => new Channel(data, key, da, db, bounds);
            var a = Read(RdField.Da);
            var b = Read(RdField.Db);
            var activity = Read(RdField.Activity);
            var obstacle = Read(RdField.Obstacle);
            var angle = Read(RdField.Angle);
            var strength = Read(RdField.Strength);
            var vx = Read(RdField.VelocityX);
            var vy = Read(RdField.VelocityY);
            bool directional = !strength.Zero;
            var adjacent = new int[4];
            var preferred = new int[4];

            for (int x = 0; x < nx; x++)
            for (int y = 0; y < ny; y++)
            {
                int i = x * ny + y;
                // A frozen cell can still supply an active neighbor. Only a
                // guaranteed wall removes a face from the worst-case stencil.
                if (activity.Max(i) < .5f || obstacle.Min(i) >= .5f) continue;
                int cardinal = 0;
                if (directional) Array.Clear(preferred, 0, preferred.Length);
                double neighborA = 0, neighborB = 0;
                for (int d = 0; d < (directional ? 8 : 4); d++)
                {
                    bool axial = d < 4;
                    if (axial) adjacent[d] = -1;
                    int u = x + Dx[d], v = y + Dy[d];
                    if (periodic)
                    {
                        if (u < 0) u = nx - 1;
                        else if (u == nx) u = 0;
                        if (v < 0) v = ny - 1;
                        else if (v == ny) v = 0;
                    }
                    else if (u < 0 || u >= nx || v < 0 || v >= ny) continue;

                    int j = u * ny + v;
                    if (i == j || obstacle.Min(j) >= .5f) continue;
                    if (!axial && (obstacle.Min(u * ny + y) >= .5f || obstacle.Min(x * ny + v) >= .5f))
                        continue;
                    if (axial)
                    {
                        adjacent[d] = j;
                        cardinal++;
                    }
                    double weight = 1;
                    if (directional)
                    {
                        int axis = Axis[d], boost = axial ? 2 : 1;
                        preferred[axis] += boost;
                        weight = Weight(axial ? 1 : 0, (Axes(angle, j) & (1 << axis)) != 0 ? boost : 0,
                            strength, j);
                    }
                    neighborA += weight * a.Max(j);
                    neighborB += weight * b.Max(j);
                }

                double center = cardinal;
                if (directional)
                {
                    int axes = Axes(angle, i), best = 0;
                    for (int k = 0; k < 4; k++)
                        if ((axes & (1 << k)) != 0) best = Math.Max(best, preferred[k]);
                    center = Weight(cardinal, best, strength, i);
                }
                double outgoing = vx.Outgoing(i, adjacent[0], adjacent[1])
                                + vy.Outgoing(i, adjacent[2], adjacent[3]);
                double sumA = 0.5 * (center * a.Max(i) + neighborA) + outgoing;
                double sumB = 0.5 * (center * b.Max(i) + neighborB) + outgoing;
                double limit = dt * Math.Max(sumA, sumB);
                if ((float)limit > 1f)
                    throw new ArgumentException($"Unstable RD {(sumA >= sumB ? "A" : "B")} at ({x},{y}). "
                        + $"Timestep × (diffusion + outward velocity) = {limit:G9} must be ≤ 1. "
                        + "Reduce timestep, diffusion, velocity or live clamp bounds.");
            }
        }
    }
}
