using System;
using System.Collections.Generic;
using System.Linq;
using Rhino.Geometry;

namespace Nuclei5
{
    // SolverGpuInputSnapshot copies these immutable initial planes into each solver.
    // Recomputing a scalar must not generate, upload or traverse a scattered population.
    internal sealed class ParticleSpawnCache
    {
        readonly Dictionary<int, ParticleGroup> entries = new Dictionary<int, ParticleGroup>();
        readonly HashSet<int> seen = new HashSet<int>();

        internal List<Particle> Get(ParticleGroup group, VoxelField field, List<Point3d> points, int count)
        {
            long key = field?.Data.ContentSignature() ?? 0;
            key = RdSignature.Add(key, (long)(points.Count == 0 ? count : -points.Count));
            foreach (var point in points)
            {
                key = RdSignature.Add(key, point.X);
                key = RdSignature.Add(key, point.Y);
                key = RdSignature.Add(key, point.Z);
            }
            group.SpawnSignature = key;
            seen.Add(group.SourceIteration);
            if (entries.TryGetValue(group.SourceIteration, out var saved) && saved.SpawnSignature == key)
            {
                group.RequestedParticleCount = saved.RequestedParticleCount;
                group.particles = saved.particles;
            }
            else
            {
                group.particles = points.Count > 0 || group.ant
                    ? ParticleGenerator.CreateFromPointsInField(points, group, field)
                    : ParticleGenerator.CreateScatteredParticlesForField(count, group, field);
                entries[group.SourceIteration] = group;
            }
            return group.particles;
        }

        internal void EndSolution()
        {
            if (seen.Count != entries.Count)
                foreach (int i in entries.Keys.Where(i => !seen.Contains(i)).ToArray()) entries.Remove(i);
            seen.Clear();
        }
    }
}
