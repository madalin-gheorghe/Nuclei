using System;
using System.Collections.Generic;

namespace Nuclei5
{
    // One immutable collection per RD Settings revision. Each channel is either
    // absent, a scalar constant, or one authored Float32 value per cell.
    internal sealed class RdSpatialData
    {
        internal const int ChannelCount = 9;
        internal static readonly RdSpatialData Empty = new RdSpatialData(new float[ChannelCount][]);
        internal readonly float[][] Values;
        internal readonly bool Enabled;
        internal readonly long MapBytes;
        internal readonly long Signature;
        internal RdSpatialData(float[][] values)
        {
            if (values.Length != ChannelCount) throw new ArgumentException("Expected nine RD spatial channels.");
            Values = new float[values.Length][];
            long hash = 1469598103934665603L;
            for (int k = 0; k < values.Length; k++)
            {
                var a = values[k];
                hash = unchecked((hash ^ (a?.Length ?? 0)) * 1099511628211L);
                if (a == null) continue;
                if (a.Length == 0 || a.Length > GpuRdSession.MaximumCells)
                    throw new ArgumentException($"{Field(k)} must have one scalar or a complete field.");
                Enabled = true;
                if (a.Length > 1) MapBytes += a.Length * sizeof(float);
                Values[k] = (float[])a.Clone();
                for (int i = 0; i < a.Length; i++)
                {
                    ValidateValue(Field(k), a[i]);
                    hash = unchecked((hash ^ a[i].GetHashCode()) * 1099511628211L);
                }
            }
            Signature = hash;
        }
        internal static RdField Field(int index) => RdField.Da + index;
        internal static int Index(RdField key) => (int)key - (int)RdField.Da;

        internal static void ValidateValue(RdField field, float value)
        {
            if (!GpuRdSession.Finite(value))
                throw new ArgumentException($"{field} requires finite values.");
            switch (field)
            {
                case RdField.Da:
                case RdField.Db:
                    if (value < 0) throw new ArgumentException($"{field} diffusion must be nonnegative.");
                    break;
                case RdField.Reaction:
                case RdField.Activity:
                case RdField.Obstacle:
                case RdField.Strength:
                    if (!GpuRdSession.Unit(value)) throw new ArgumentException($"{field} requires values from 0 to 1.");
                    break;
            }
        }

        internal float Fallback(int k, float da, float db)
        {
            var a = Values[k];
            if (a?.Length == 1) return a[0];
            switch (Field(k))
            {
                case RdField.Da: return da;
                case RdField.Db: return db;
                case RdField.Reaction:
                case RdField.Activity: return 1f;
                default: return 0f;
            }
        }

        internal void ValidateShape(int count)
        {
            for (int k = 0; k < ChannelCount; k++)
                if (Values[k] != null && Values[k].Length != 1 && Values[k].Length != count)
                    throw new ArgumentException($"{Field(k)} needs one scalar or exactly {count} cells.");
        }
    }
}
