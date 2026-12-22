using System;
using System.Runtime.InteropServices;
using Vortice.Direct3D11;
using Vortice.Mathematics;

namespace Nuclei5
{
    internal sealed partial class GpuFullSlimeSolverEngine
    {
        [StructLayout(LayoutKind.Sequential)]
        struct MotionParameters
        {
            internal int Nx, Ny, Capacity, GenerationOffset;
            internal int SpeedOffset, HasMultiplier, Groups, Periodic;
            internal float CellSize, SpeedDefault, PaddingX, PaddingY;
        }

        // Only particle sources of a motion recipe own these resources.
        sealed class MotionFields : IDisposable
        {
            internal ID3D11ComputeShader Snapshot, Bin, Resolve;
            internal ID3D11Buffer Constants, Previous, Bins, X, Y;
            internal ID3D11ShaderResourceView ReadX, ReadY;
            internal ID3D11UnorderedAccessView StorePrevious, StoreBins, StoreX, StoreY;
            internal bool Started;

            public void Dispose()
            {
                ReadX?.Dispose();
                ReadY?.Dispose();
                StorePrevious?.Dispose();
                StoreBins?.Dispose();
                StoreX?.Dispose();
                StoreY?.Dispose();
                Previous?.Dispose();
                Bins?.Dispose();
                X?.Dispose();
                Y?.Dispose();
                Constants?.Dispose();
                Snapshot?.Dispose();
                Bin?.Dispose();
                Resolve?.Dispose();
            }
        }

        MotionFields motionFields;
        internal long ParticleMotionBytes => motionFields == null ? 0L :
            (long)particleCapacity * 16 + (long)voxelCount * 28 + Marshal.SizeOf<MotionParameters>();
        internal long ParticleMotionSteps { get; private set; }

        internal void PrepareParticleMotion()
        {
            if (motionFields != null) return;
            if (resX <= 0 || resY <= 0 || resZ != 1 || (long)resX * resY != voxelCount
                || voxelCount > GpuRdSession.MaximumCells || !(voxelSize > 0) || !GpuRdSession.Finite(voxelSize)
                || !GpuRdSession.Finite(dimX) || !GpuRdSession.Finite(dimY))
                throw new InvalidOperationException("Particle motion requires a finite planar XY grid matching RD.");
            if (particleCapacity <= 0 || particleGenerationOffset < 0
                || (long)particleGenerationOffset + particleCapacity > depositElementCount
                || particlePositionView == null || particleDirectionView == null || particleYAxisView == null
                || depositView == null || groupCount <= 0 || groupData0View == null)
                throw new InvalidOperationException("Particle motion requires an initialized particle solver.");
            // Every component is bounded by the grid extent in cells. Even if
            // every slot lands in one cell its sum must fit signed Q44.20.
            if ((long)Math.Max(resX, resY) * particleCapacity > (long.MaxValue >> 20)
                || particleCapacity > int.MaxValue / 16)
                throw new InvalidOperationException("Particle capacity and grid exceed the motion accumulator limit.");

            var m = new MotionFields();
            try
            {
                m.Snapshot = CreateComputeShader("SnapshotParticleMotion");
                m.Bin = CreateComputeShader("BinParticleMotion");
                m.Resolve = CreateComputeShader("ResolveParticleMotion");
                m.Constants = device.CreateBuffer(Marshal.SizeOf<MotionParameters>(), BindFlags.ConstantBuffer,
                    ResourceUsage.Default, CpuAccessFlags.None, ResourceOptionFlags.None, 0);
                m.Previous = CreateStructuredBuffer(particleCapacity, 16, BindFlags.UnorderedAccess);
                m.StorePrevious = CreateUav(m.Previous, particleCapacity);
                int words = checked(voxelCount * 5);
                m.Bins = CreateStructuredBuffer(words, sizeof(uint), BindFlags.UnorderedAccess);
                m.StoreBins = CreateUav(m.Bins, words);
                const BindFlags output = BindFlags.ShaderResource | BindFlags.UnorderedAccess;
                m.X = CreateStructuredBuffer(voxelCount, sizeof(float), output);
                m.Y = CreateStructuredBuffer(voxelCount, sizeof(float), output);
                m.ReadX = CreateSrv(m.X, voxelCount);
                m.ReadY = CreateSrv(m.Y, voxelCount);
                m.StoreX = CreateUav(m.X, voxelCount);
                m.StoreY = CreateUav(m.Y, voxelCount);
                // No prior movement on the first pulse or after reconnection.
                context.ClearUnorderedAccessView(m.StoreX, new Int4(0));
                context.ClearUnorderedAccessView(m.StoreY, new Int4(0));
                motionFields = m;
            }
            catch
            {
                m.Dispose();
                throw;
            }
        }

        MotionFields RequiredMotion => motionFields ??
            throw new InvalidOperationException("Prepare the particle motion fields before use.");

        internal ID3D11Buffer ParticleMotionBuffer(bool y) => y ? RequiredMotion.Y : RequiredMotion.X;
        internal ID3D11ShaderResourceView ParticleMotionView(bool y) => y ? RequiredMotion.ReadY : RequiredMotion.ReadX;

        void BindMotion(MotionFields m, bool periodic)
        {
            var values = new MotionParameters
            {
                Nx = resX, Ny = resY, Capacity = particleCapacity, GenerationOffset = particleGenerationOffset,
                SpeedOffset = hasVoxelBehavior ? speedOffset : -1,
                HasMultiplier = !hasAntParticles && liveSpeedReadView != null ? 1 : 0,
                Groups = groupCount, Periodic = periodic ? 1 : 0,
                CellSize = voxelSize, SpeedDefault = hasVoxelBehavior ? speedDefault : 1f
            };
            context.UpdateSubresourceSafe(ref values, m.Constants, 0, 0, 0, 0, false);
            context.CSSetConstantBuffer(0, m.Constants);
            context.CSSetUnorderedAccessView(0, particlePositionView, -1);
            context.CSSetUnorderedAccessView(1, depositView, -1);
            context.CSSetUnorderedAccessView(2, m.StorePrevious, -1);
        }

        internal void StartParticleMotion()
        {
            var m = RequiredMotion;
            if (m.Started) throw new InvalidOperationException("Particle motion is already in progress.");
            try
            {
                BindMotion(m, false);
                context.CSSetShaderResource(0, groupData0View);
                context.CSSetShaderResource(1, voxelBehaviorView);
                context.CSSetShaderResource(2, liveSpeedReadView);
                context.CSSetUnorderedAccessView(6, particleDirectionView, -1);
                context.CSSetShader(m.Snapshot);
                DispatchLinear256(particleCapacity);
                m.Started = true;
            }
            finally
            {
                UnbindComputeResources();
                context.CSSetConstantBuffer(0, null);
            }
        }

        internal void CompleteParticleMotion(bool periodic)
        {
            var m = RequiredMotion;
            if (!m.Started) throw new InvalidOperationException("Particle motion has no starting snapshot.");
            try
            {
                context.ClearUnorderedAccessView(m.StoreBins, new Int4(0));
                BindMotion(m, periodic);
                context.CSSetUnorderedAccessView(3, m.StoreBins, -1);
                context.CSSetUnorderedAccessView(7, particleYAxisView, -1);
                context.CSSetShader(m.Bin);
                DispatchLinear256(particleCapacity);

                // A separate dispatch guarantees all integer sums are complete.
                // Write every cell, including empty cells which were occupied before.
                context.CSSetUnorderedAccessView(4, m.StoreX, -1);
                context.CSSetUnorderedAccessView(5, m.StoreY, -1);
                context.CSSetShader(m.Resolve);
                DispatchLinear256(voxelCount);
                device.DeviceRemovedReason.CheckError();
                ParticleMotionSteps++;
            }
            finally
            {
                m.Started = false;
                UnbindComputeResources();
                context.CSSetConstantBuffer(0, null);
            }
        }

        internal void ReleaseParticleMotion()
        {
            motionFields?.Dispose();
            motionFields = null;
            ParticleMotionSteps = 0;
        }
    }
}
