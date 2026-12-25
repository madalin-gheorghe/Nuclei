using System;
using System.Collections.Generic;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Grasshopper2.Parameters;
using Grasshopper2.UI;
using GrasshopperIO;
using Nuclei5;
using Rhino.Geometry;
using GH2Path = Grasshopper2.Data.Path;

namespace Nuclei5.GH2
{
    static class Gh2ParticleExtraction
    {
        internal static ParticleList GetParticles(IDataAccess access)
        {
            access.GetItem(0, out ParticleList particles);
            particles?.EnsureCpuStateCurrent();
            return particles;
        }

        internal static int GroupIndex(ParticleList particles, Particle particle)
        {
            int index = particles != null ? particles.GetGroupIndex(particle) : -1;
            if (index < 0 && particle != null)
                index = Globals.particleGroups.IndexOf(particle.parentParticleGroup);
            return index >= 0 ? index : 0;
        }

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
                trees.Add(Garden.TreeFromList(new GH2Path(new[] { i }), branches[i], null, null));
            }
            if (trees.Count == 0) return Garden.TreeFromList(Array.Empty<T>(), null, null);
            return Garden.MergeITrees(trees.ToArray());
        }

        internal static ITree BuildTree<T>(List<T> values, GH2Path path)
        {
            return Garden.TreeFromList(path, values, null, null);
        }

        internal static int ParentVoxel(Point3d point, VoxelGridData data)
        {
            double size = data.VoxelSize;
            int x = Convert.ToInt32((point.X - Math.Abs(point.X % size)) / size);
            int y = Convert.ToInt32((point.Y - Math.Abs(point.Y % size)) / size);
            int z = Convert.ToInt32((point.Z - Math.Abs(point.Z % size)) / size);
            if (x < 0 || x >= data.ResX || y < 0 || y >= data.ResY || z < 0 || z >= data.ResZ)
                return -1;
            return data.ActiveOrdinalFromFlatIndex(data.FlatIndex(x, y, z));
        }
    }

    /// <summary>Extracts particle positions grouped by their owning particle group.</summary>
    [IoId("20367c30-6dff-c34b-a5e1-673bfafb4d40")]
    public sealed class Gh2ExtractParticlePositions : NucleiGh2Component
    {
        public Gh2ExtractParticlePositions() : base(new Nomen("Extract Particle Positions", "Extract Particle Positions", "N5", "Particles")) { }
        public Gh2ExtractParticlePositions(IReader reader) : base(reader) { }
        protected override void AddInputs(InputAdder a) => a.AddGeneric("Particles", "particles", "Input particles.", Access.Item);
        protected override void AddOutputs(OutputAdder a) => a.AddPoint("Particle Positions", "particlePos", "Particle positions grouped by particle group.", Access.Tree);

        protected override void Process(IDataAccess a)
        {
            ParticleList particles = Gh2ParticleExtraction.GetParticles(a);
            if (particles == null)
            {
                a.SetTree(0, Garden.TreeFromList(Array.Empty<Point3d>(), null, null));
                return;
            }
            int groupCount = particles.OrderedParticleGroups?.Length ?? 0;
            var branches = Gh2ParticleExtraction.CreateBranches<Point3d>(groupCount);
            foreach (Particle particle in particles)
            {
                int group = Gh2ParticleExtraction.GroupIndex(particles, particle);
                if (group >= branches.Length)
                {
                    int previousLength = branches.Length;
                    Array.Resize(ref branches, group + 1);
                    for (int i = previousLength; i < branches.Length; i++) branches[i] = new List<Point3d>();
                }
                if (branches[group] == null) branches[group] = new List<Point3d>();
                branches[group].Add(particle.pPlane.Origin);
            }
            a.SetTree(0, Gh2ParticleExtraction.BuildTree(branches));
        }
    }

    /// <summary>Extracts the X axis of each particle plane in particle-list order.</summary>
    [IoId("805f9a3a-d26d-5de8-a871-40497f1cf855")]
    public sealed class Gh2ExtractParticleVectors : NucleiGh2Component
    {
        public Gh2ExtractParticleVectors() : base(new Nomen("Extract Particle Vectors", "Extract Particle Vectors", "N5", "Particles")) { }
        public Gh2ExtractParticleVectors(IReader reader) : base(reader) { }
        protected override void AddInputs(InputAdder a) => a.AddGeneric("Particles", "particles", "Input particles.", Access.Item);
        protected override void AddOutputs(OutputAdder a) => a.AddVector("Particle Vectors", "particleVec", "Particle directions.", Access.Twig);
        protected override void Process(IDataAccess a)
        {
            ParticleList particles = Gh2ParticleExtraction.GetParticles(a);
            var values = new List<Vector3d>();
            if (particles != null)
                foreach (Particle particle in particles) values.Add(particle.pPlane.XAxis);
            a.SetTwig(0, values.ToArray(), null, null);
        }
    }

    /// <summary>Extracts solver-computed division neighbour counts in particle order.</summary>
    [IoId("904e7007-860e-c0d6-84cc-ea988d89c8c1")]
    public sealed class Gh2ExtractParticleNeighbourCount : NucleiGh2Component
    {
        public Gh2ExtractParticleNeighbourCount() : base(new Nomen("Extract Particle Neighbour Count", "Extract Particle Neighbour Count", "N5", "Particles")) { }
        public Gh2ExtractParticleNeighbourCount(IReader reader) : base(reader) { }
        protected override void AddInputs(InputAdder a) => a.AddGeneric("Particles", "particles", "Input particles.", Access.Item);
        // V4 exposes this as a Number parameter even though each value is an
        // integer count. Keep the GH2 output type compatible with saved graphs.
        protected override void AddOutputs(OutputAdder a) => a.AddNumber("Particle Neighbour Count", "particleNC", "Particle division neighbour count.", Access.Twig);
        protected override void Process(IDataAccess a)
        {
            ParticleList particles = Gh2ParticleExtraction.GetParticles(a);
            var values = new List<double>();
            if (particles != null)
                foreach (Particle particle in particles) values.Add(particle.neighbourCount_Div);
            a.SetTwig(0, values.ToArray(), null, null);
        }
    }

    /// <summary>Extracts trail samples grouped by particle group and particle index.</summary>
    [IoId("5ad0af39-27dc-2c6b-51cf-cc38e9c23ebd")]
    public sealed class Gh2ExtractParticleTrails : NucleiGh2Component
    {
        public Gh2ExtractParticleTrails() : base(new Nomen("Extract Particle Trails", "Extract Particle Trails", "N5", "Particles")) { }
        public Gh2ExtractParticleTrails(IReader reader) : base(reader) { }
        protected override void AddInputs(InputAdder a) => a.AddGeneric("Particles", "particles", "Input particles.", Access.Item);
        protected override void AddOutputs(OutputAdder a) => a.AddPoint("Particle Positions", "trailPos", "Particle trail points.", Access.Tree);
        protected override void Process(IDataAccess a)
        {
            ParticleList particles = Gh2ParticleExtraction.GetParticles(a);
            if (particles == null)
            {
                a.SetTree(0, Garden.TreeFromList(Array.Empty<Point3d>(), null, null));
                return;
            }
            var trees = new List<ITree>();
            for (int i = 0; i < particles.Count; i++)
            {
                Particle particle = particles[i];
                if (particle?.trails == null || particle.trails.Count == 0) continue;
                int group = Gh2ParticleExtraction.GroupIndex(particles, particle);
                trees.Add(Garden.TreeFromList(new GH2Path(new[] { group, i }), particle.trails, null, null));
            }
            a.SetTree(0, trees.Count == 0
                ? Garden.TreeFromList(Array.Empty<Point3d>(), null, null)
                : Garden.MergeITrees(trees.ToArray()));
        }
    }

    /// <summary>Reports the active voxel ordinal containing each input point.</summary>
    [IoId("81aa4f89-1cc4-5e92-8cec-296de544d896")]
    public sealed class Gh2ExtractParentVoxel : NucleiGh2Component
    {
        public Gh2ExtractParentVoxel() : base(new Nomen("Extract Parent Voxel", "Extract Parent Voxel", "N5", "Utility")) { }
        public Gh2ExtractParentVoxel(IReader reader) : base(reader) { }
        protected override void AddInputs(InputAdder a)
        {
            a.AddPoint("Points", "points", "Input points.", Access.Tree);
            a.AddGeneric("Voxels", "voxels", "Voxel field.", Access.Item);
        }
        // V4 declares a Number output; preserve that wire/data type for migrated definitions.
        protected override void AddOutputs(OutputAdder a) => a.AddNumber("Point Parent Voxel", "parentVoxel", "Active voxel ordinal containing each point, or -1.", Access.Tree);

        protected override void Process(IDataAccess a)
        {
            a.GetTree(0, out Tree<Point3d> points);
            a.GetItem(1, out object rawField);
            if (!VoxelFieldAccess.TryResolve(rawField, Globals.voxelSize, out VoxelField field) || field == null)
            {
                a.AddWarning("A valid voxel field is required.", "Connect a Voxel Field to Voxels.");
                return;
            }
            VoxelGridData data = field.Data;
            var trees = new List<ITree>();
            for (int i = 0; i < points.Paths.Count; i++)
            {
                var twig = points.Twigs[i];
                if (twig.ItemCount == 0) continue;
                var indices = new List<double>(twig.ItemCount);
                for (int j = 0; j < twig.LeafCount; j++)
                    indices.Add(Gh2ParticleExtraction.ParentVoxel(twig.ItemAt(j), data));
                trees.Add(Garden.TreeFromList(points.Paths[i], indices, null, null));
            }
            a.SetTree(0, trees.Count == 0
                ? Garden.TreeFromList(Array.Empty<double>(), null, null)
                : Garden.MergeITrees(trees.ToArray()));
        }
    }
}
