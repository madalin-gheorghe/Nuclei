using System;
using System.Collections.Generic;
using System.Diagnostics;
using Nuclei4;

namespace Nuclei4.GH2
{
    internal static class Gh2GpuVoxelPreviewProviders
    {
        internal delegate GpuDensityFieldPreviewFrame Provider(int valueIndex, float minimum, float maximum, int scale);

        static readonly object Gate = new object();
        static readonly Dictionary<VoxelField, Provider> Providers = new Dictionary<VoxelField, Provider>();
        static readonly Dictionary<VoxelField, long> Active3dPreview = new Dictionary<VoxelField, long>();

        internal static void Register(VoxelField field, Provider provider)
        {
            if (field == null) return;
            lock (Gate)
            {
                if (provider == null)
                {
                    Providers.Remove(field);
                    Active3dPreview.Remove(field);
                }
                else Providers[field] = provider;
            }
        }

        internal static void Mark3dPreview(VoxelField field)
        {
            if (field == null) return;
            lock (Gate) Active3dPreview[field] = Stopwatch.GetTimestamp();
        }

        internal static bool HasRecent3dPreview(VoxelField field)
        {
            if (field == null) return false;
            lock (Gate)
                return Active3dPreview.TryGetValue(field, out long seen)
                    && (Stopwatch.GetTimestamp() - seen) < Stopwatch.Frequency;
        }

        internal static GpuDensityFieldPreviewFrame Get(VoxelField field, int valueIndex, float minimum, float maximum, int scale)
        {
            if (field == null) return null;
            Provider provider;
            lock (Gate)
            {
                if (!Providers.TryGetValue(field, out provider)) return null;
            }
            return provider(valueIndex, minimum, maximum, scale);
        }
    }
}
