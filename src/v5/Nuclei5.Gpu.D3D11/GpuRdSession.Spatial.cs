using System;
using System.Collections.Generic;
using Vortice.Direct3D11;

namespace Nuclei5
{
    internal sealed partial class GpuRdSession
    {
        readonly Planes[] spatialMaps = new Planes[RdSpatialData.ChannelCount];
        readonly Planes[] reservedSpatial = new Planes[RdSpatialData.ChannelCount];
        readonly bool[] changedSpatial = new bool[RdSpatialData.ChannelCount];
        RdSpatialData currentSpatial = RdSpatialData.Empty, nextSpatial;
        ID3D11ComputeShader spatialShader;

        void EnsureSpatialShader()
        {
            if (spatialShader == null) spatialShader = LoadShader("GrayScottSpatialStep");
        }

        void PrepareSpatial(RdSpatialData value)
        {
            if (ReferenceEquals(value, currentSpatial)) return;
            value.ValidateShape(count);
            if (value.Enabled) EnsureSpatialShader();
            nextSpatial = value;
            for (int k = 0; k < spatialMaps.Length; k++)
            {
                var old = currentSpatial.Values[k];
                var values = value.Values[k];
                if (values == null || values.Length < 2)
                {
                    changedSpatial[k] = spatialMaps[k] != null;
                    continue;
                }
                if (spatialMaps[k] == null)
                {
                    reservedSpatial[k] = new Planes(device, count, false);
                    changedSpatial[k] = true;
                }
                else if (!ReferenceEquals(old, values))
                {
                    for (int i = 0; i < count; i++)
                        if (old[i] != values[i]) { changedSpatial[k] = true; break; }
                }
            }
        }

        void ApplySpatial()
        {
            if (nextSpatial == null) return;
            for (int k = 0; k < spatialMaps.Length; k++)
            {
                if (!changedSpatial[k]) continue;
                var values = nextSpatial.Values[k];
                if (values == null || values.Length < 2)
                {
                    spatialMaps[k]?.Dispose();
                    spatialMaps[k] = null;
                }
                else
                {
                    if (spatialMaps[k] == null)
                    {
                        spatialMaps[k] = reservedSpatial[k];
                        reservedSpatial[k] = null;
                    }
                    Upload(values, spatialMaps[k]);
                    AuthoredMapUploadBytes += count * sizeof(float);
                }
            }
            currentSpatial = nextSpatial;
            DiscardSpatial();
        }

        void DiscardSpatial()
        {
            if (nextSpatial == null) return;
            for (int k = 0; k < reservedSpatial.Length; k++)
            {
                reservedSpatial[k]?.Dispose();
                reservedSpatial[k] = null;
                changedSpatial[k] = false;
            }
            nextSpatial = null;
        }

        internal void PruneSpatialTargets(ISet<GpuFullSlimeSolverEngine.CouplingDestination> active)
        {
            for (int k = 0; k < spatialMaps.Length; k++)
                DropTarget(k + 4, active.Contains(GpuFullSlimeSolverEngine.CouplingDestination.RdDa + k));
        }

        bool BindSpatial(ref Parameters p)
        {
            if (spatialShader == null) return false;
            bool enabled = currentSpatial.Enabled;
            for (int k = 0; k < spatialMaps.Length; k++)
            {
                var plane = hasStage[k + 4] ? staged[k + 4] : spatialMaps[k];
                if (plane == null) continue;
                enabled = true;
                p.SpatialMask |= 1 << k;
                context.CSSetShaderResource(5 + k, plane.View);
            }
            if (!enabled) return false;
            float da = p.Da, db = p.Db;
            float Value(int k) => currentSpatial.Fallback(k, da, db);
            p.Da = Value(0);
            p.Db = Value(1);
            p.ReactionScale = Value(2);
            p.Activity = Value(3);
            p.Obstacle = Value(4);
            p.Angle = Value(5);
            p.Strength = Value(6);
            p.VelocityX = Value(7);
            p.VelocityY = Value(8);
            if (hasStage[0] || hasStage[1])
            {
                p.ProtectStaged = 1;
                context.CSSetShaderResource(14, published[0].View);
                context.CSSetShaderResource(15, published[1].View);
            }
            return true;
        }
    }
}
