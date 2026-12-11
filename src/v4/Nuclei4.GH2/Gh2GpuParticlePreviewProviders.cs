using System;
using System.Collections.Generic;
using Nuclei4;

namespace Nuclei4.GH2
{
    internal static class Gh2GpuParticlePreviewProviders
    {
        static readonly object Gate = new object();
        static readonly Dictionary<ParticleGroup, Func<GpuParticlePreviewFrame>> Providers =
            new Dictionary<ParticleGroup, Func<GpuParticlePreviewFrame>>();
        static readonly Dictionary<ParticleGroup, Func<GpuParticleTrailPreviewFrame>> TrailProviders =
            new Dictionary<ParticleGroup, Func<GpuParticleTrailPreviewFrame>>();

        internal static void Register(ParticleGroup group, Func<GpuParticlePreviewFrame> provider)
        {
            if (group == null) return;
            lock (Gate)
            {
                if (provider == null) Providers.Remove(group);
                else Providers[group] = provider;
            }
        }

        internal static GpuParticlePreviewFrame Get(ParticleGroup group)
        {
            if (group == null) return null;
            Func<GpuParticlePreviewFrame> provider;
            lock (Gate)
            {
                if (!Providers.TryGetValue(group, out provider)) return null;
            }
            return provider();
        }

        internal static void RegisterTrail(ParticleGroup group, Func<GpuParticleTrailPreviewFrame> provider)
        {
            if (group == null) return;
            lock (Gate)
            {
                if (provider == null) TrailProviders.Remove(group);
                else TrailProviders[group] = provider;
            }
        }

        internal static GpuParticleTrailPreviewFrame GetTrail(ParticleGroup group)
        {
            if (group == null) return null;
            Func<GpuParticleTrailPreviewFrame> provider;
            lock (Gate)
            {
                if (!TrailProviders.TryGetValue(group, out provider)) return null;
            }
            return provider();
        }
    }
}
