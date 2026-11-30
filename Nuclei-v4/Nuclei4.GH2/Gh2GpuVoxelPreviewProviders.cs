using System;
using System.Collections.Generic;
using Nuclei4;

namespace Nuclei4.GH2
{
    internal static class Gh2GpuVoxelPreviewProviders
    {
        internal delegate GpuDensityFieldPreviewFrame Provider(int valueIndex, float minimum, float maximum, int scale);

        static readonly object Gate = new object();
        static readonly Dictionary<VoxelField, Provider> Providers = new Dictionary<VoxelField, Provider>();

        internal static void Register(VoxelField field, Provider provider)
        {
            if (field == null) return;
            lock (Gate)
            {
                if (provider == null) Providers.Remove(field);
                else Providers[field] = provider;
            }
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
