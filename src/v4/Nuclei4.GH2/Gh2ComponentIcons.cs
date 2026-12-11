using System;
using System.Collections.Generic;
using Grasshopper2.UI.Icon;
using Grasshopper2.UI.Icon.Vector;

namespace Nuclei4.GH2
{
    /// <summary>Loads and caches the approved native GH2 vector component artwork.</summary>
    internal static class Gh2ComponentIcons
    {
        static readonly Dictionary<string, IIcon> Cache = new Dictionary<string, IIcon>();

        internal static IIcon For(Type component)
        {
            switch (component.Name)
            {
                case "Gh2LegacyPointCharge": return Load("PointCharge");
                case "ConstructAntParticles": return Load("Particle_Ant");
                case "Gh2VoxelSettingsAnt": return Load("EnvironmentSettings_Ant");
                case "Gh2ParticleSettingsAntSlime": return Load("ParticleSettings_Interaction");
                case "Gh2Iterations": return Load("Counter");
                case "Gh2ExtractParticlePositions": return Load("ParticlePositions");
                case "Gh2ExtractParticleVectors": return Load("ParticleVectors");
                case "Gh2ExtractParticleNeighbourCount": return Load("ParticleNeighborCount");
                case "Gh2ExtractParticleTrails": return Load("ParticleTrails");
                case "Gh2ExtractParentVoxel": return Load("Point_ParentVoxel");
                case "Gh2ParticlePreviewComponent": return Load("PreviewParticles");
                case "Gh2ParticleDeathSettings": return Load("ParticleDeath");
                case "Gh2ParticleDivisionSettings": return Load("ParticleDivision");
                case "Gh2ParticlePopulationSettings": return Load("ParticlePopulationSettings");
                case "Gh2VolumeToMesh": return Load("NucleiToDendroVolume");
                case "Gh2VoxelAttractorPoint": return Load("VoxelPointAttractor");
                case "Gh2VoxelAttractorCurve": return Load("VoxelCurveAttractor");
                case "Gh2VoxelAttractorMesh": return Load("VoxelMeshAttractor");
                case "Gh2ExtractVoxelPositions": return Load("VoxelPosition");
                case "Gh2ExtractVoxelBoundingBox": return Load("VoxelBox");
                case "Gh2VoxelValuesBlendAll": return Load("EnvironmentWithValues");
                case "Gh2VoxelPeriodicSurface": return Load("VoxelFunctionAttractor");
                case "Gh2VoxelImageMapper": return Load("VoxelImageMapper");
                case "Gh2VoxelMeshInclusion": return Load("VoxelMeshInclusion");
                case "Gh2VoxelPreviewComponent": return Load("PreviewVoxelDensities");
                case "Gh2VoxelSelectionIntersection": return Load("VoxelsIntersection");
                case "Gh2VoxelSelectionUnion": return Load("VoxelsUnion");
                case "Gh2VoxelSelectionDifference": return Load("VoxelsDifference");
                case "Gh2VoxelSettingsSlime": return Load("EnvironmentSettings_Slime");
                case "Gh2VoxelSettingsWrap": return Load("EnvironmentSettings_Wrap");
                case "Gh2DefineVoxelValues": return Load("EnvironmentWithValues2");
                case "Gh2ExtractVoxelValues": return Load("VoxelDensity");
                case "Gh2DefineVoxelVectors": return Load("EnvironmentVectors3");
                case "Gh2ExtractVoxelVectors": return Load("VoxelVector");
                case "Gh2VoxelVectorsBlend": return Load("VoxelBlendVectors2");
                case "Gh2DefineDiscreteVectors": return Load("discretize");
                case "ConstructVoxels": return Load("Environment");
                case "SlimeParticleGroup": return Load("Particle_Slime");
                case "SolverGpu": return Load("Solver");
                case "ParticlePositions": return Load("ParticlePositions");
                case "ParticleTrailSettings": return Load("ParticleTrailSettings");
                case "ParticleTrailPreview": return Load("PreviewParticleTrails");
                default: return null;
            }
        }

        internal static IIcon Load(string artwork)
        {
            lock (Cache)
            {
                if (Cache.TryGetValue(artwork, out IIcon icon)) return icon;
                string resource = "Nuclei4.GH2.Artwork." + artwork + ".ghicon";
                using (var stream = typeof(Gh2ComponentIcons).Assembly.GetManifestResourceStream(resource))
                {
                    if (stream == null) throw new InvalidOperationException("Missing GH2 vector icon: " + resource);
                    icon = AbstractIcon.FromStream(stream);
                    if (icon is not VectorIcon)
                        throw new InvalidOperationException("Expected a native GH2 vector icon: " + resource);
                }
                Cache.Add(artwork, icon);
                return icon;
            }
        }
    }
}
