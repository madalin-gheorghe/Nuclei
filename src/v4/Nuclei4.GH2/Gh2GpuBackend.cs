using System;
using Nuclei4;

namespace Nuclei4.GH2
{
    /// <summary>
    /// GH2-facing session contract. Keep graph lifecycle and demand handling
    /// independent from a specific compute API; preview/mesh results use the
    /// shared V4 display contracts and may report backend-native resources.
    /// </summary>
    internal interface IGh2GpuBackend : IDisposable
    {
        int ParticleCapacity { get; }
        bool SupportsPopulationCapacity(SolverGpuSettings settings);
        bool TryCompletePopulationReadback(int[] groupPopulations, out int totalPopulation);
        bool UpdateGroupSettings(float[] groupData0, float[] groupData1, float[] groupColors);
        bool UpdateVoxelBehaviorFields(GpuSolverInput snapshot);
        GpuFullSolverStepResult Step(SolverGpuSettings settings, GpuStepRequest request);
        int SynchronizeParticleOutput(SolverGpuSettings settings, int iteration);
        void SynchronizeVoxelOutput();
        void SetSharedParticlePreviewEnabled(bool enabled);
        void RefreshParticlePreview(SolverGpuSettings settings, SolverGpuDimensionMode mode, int iteration);
        GpuParticlePreviewFrame CreateParticlePreviewFrame();
        GpuDensityFieldPreviewFrame CreateVoxelFieldPreviewFrame(int valueIndex, SolverGpuDimensionMode mode, float minimum, float maximum, int scale);
        GpuVolumeMeshResult CreateDensityMesh(float isoValue, int maximumTriangles, int smoothingIterations);
        void SetSharedParticleTrailPreviewEnabled(bool enabled, int trailSize);
        void RefreshParticleTrailPreview(SolverGpuSettings settings, SolverGpuDimensionMode mode, int iteration);
        GpuParticleTrailPreviewFrame CreateParticleTrailPreviewFrame();
    }

    /// <summary>
    /// Central backend selection point for GH2. Direct3D 11 is the current
    /// Windows implementation; Metal can be added here without coupling the
    /// solver component to its implementation class.
    /// </summary>
    internal static class Gh2GpuBackendFactory
    {
        // Internal-only probe seam for deterministic GH2 lifecycle fault checks.
        // Production callers leave this unset, so backend behavior is unchanged.
        internal static Action<string> FaultTestHook { get; set; }

        internal static void NotifyFaultTestHook(string stage)
        {
            FaultTestHook?.Invoke(stage);
        }

        internal static IGh2GpuBackend Create(
            GpuBackendKind backend,
            GpuSolverInput snapshot,
            IGpuSolverOutputSink outputSink,
            SolverGpuSettings settings,
            bool enableSharedDensityPreview,
            bool enableSharedParticlePreview,
            bool enableSharedParticleTrailPreview,
            int particleTrailSize,
            int densityPreviewScale)
        {
            switch (backend)
            {
                case GpuBackendKind.Direct3D11:
                    NotifyFaultTestHook("Create");
                    return new Direct3D11Gh2GpuBackend(snapshot, outputSink, settings,
                        enableSharedDensityPreview, enableSharedParticlePreview,
                        enableSharedParticleTrailPreview, particleTrailSize,
                        densityPreviewScale);
                case GpuBackendKind.Metal:
                    throw new PlatformNotSupportedException("The Metal compute backend is not implemented yet.");
                default:
                    throw new ArgumentOutOfRangeException(nameof(backend), backend, "No GH2 GPU backend is registered for this selection.");
            }
        }
    }

    /// <summary>Adapts the shared V4 D3D11 engine to the GH2 session contract.</summary>
    internal sealed class Direct3D11Gh2GpuBackend : IGh2GpuBackend
    {
        readonly GpuFullSlimeSolverEngine engine;

        internal Direct3D11Gh2GpuBackend(
            GpuSolverInput snapshot,
            IGpuSolverOutputSink outputSink,
            SolverGpuSettings settings,
            bool enableSharedDensityPreview,
            bool enableSharedParticlePreview,
            bool enableSharedParticleTrailPreview,
            int particleTrailSize,
            int densityPreviewScale)
        {
            engine = new GpuFullSlimeSolverEngine(snapshot, outputSink, settings,
                enableSharedDensityPreview, enableSharedParticlePreview,
                enableSharedParticleTrailPreview, particleTrailSize,
                densityPreviewScale);
        }

        public int ParticleCapacity => engine.ParticleCapacity;
        public bool SupportsPopulationCapacity(SolverGpuSettings settings) => engine.SupportsPopulationCapacity(settings);
        public bool TryCompletePopulationReadback(int[] groupPopulations, out int totalPopulation) => engine.TryCompletePopulationReadback(groupPopulations, out totalPopulation);
        public bool UpdateGroupSettings(float[] groupData0, float[] groupData1, float[] groupColors)
        {
            Gh2GpuBackendFactory.NotifyFaultTestHook("UpdateGroupSettings");
            return engine.UpdateGroupSettings(groupData0, groupData1, groupColors);
        }

        public bool UpdateVoxelBehaviorFields(GpuSolverInput snapshot)
        {
            Gh2GpuBackendFactory.NotifyFaultTestHook("UpdateVoxelBehaviorFields");
            return engine.UpdateVoxelBehaviorFields(snapshot);
        }

        public GpuFullSolverStepResult Step(SolverGpuSettings settings, GpuStepRequest request)
        {
            Gh2GpuBackendFactory.NotifyFaultTestHook("Step");
            return engine.Step(settings, request);
        }

        public int SynchronizeParticleOutput(SolverGpuSettings settings, int iteration)
        {
            Gh2GpuBackendFactory.NotifyFaultTestHook("SynchronizeParticleOutput");
            return engine.SynchronizeParticleOutput(settings, iteration);
        }

        public void SynchronizeVoxelOutput()
        {
            Gh2GpuBackendFactory.NotifyFaultTestHook("SynchronizeVoxelOutput");
            engine.SynchronizeVoxelOutput();
        }
        public void SetSharedParticlePreviewEnabled(bool enabled) => engine.SetSharedParticlePreviewEnabled(enabled);
        public void RefreshParticlePreview(SolverGpuSettings settings, SolverGpuDimensionMode mode, int iteration) => engine.RefreshParticlePreview(settings, mode, iteration);
        public GpuParticlePreviewFrame CreateParticlePreviewFrame() => engine.CreateParticlePreviewFrame();
        public GpuDensityFieldPreviewFrame CreateVoxelFieldPreviewFrame(int valueIndex, SolverGpuDimensionMode mode, float minimum, float maximum, int scale) => engine.CreateVoxelFieldPreviewFrame(valueIndex, mode, minimum, maximum, scale);
        public GpuVolumeMeshResult CreateDensityMesh(float isoValue, int maximumTriangles, int smoothingIterations) => engine.CreateDensityMesh(isoValue, maximumTriangles, smoothingIterations);
        public void SetSharedParticleTrailPreviewEnabled(bool enabled, int trailSize) => engine.SetSharedParticleTrailPreviewEnabled(enabled, trailSize);
        public void RefreshParticleTrailPreview(SolverGpuSettings settings, SolverGpuDimensionMode mode, int iteration) => engine.RefreshParticleTrailPreview(settings, mode, iteration);
        public GpuParticleTrailPreviewFrame CreateParticleTrailPreviewFrame() => engine.CreateParticleTrailPreviewFrame();
        public void Dispose() => engine.Dispose();
    }
}
