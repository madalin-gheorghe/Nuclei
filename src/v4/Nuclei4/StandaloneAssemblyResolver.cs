#if NUCLEI_STANDALONE
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace Nuclei4
{
    // This module initializer uses only framework types, so it can run before
    // Grasshopper discovers any component that references a private assembly.
    internal static class StandaloneAssemblyResolver
    {
        private static readonly string[] Names = {
            "SharpGen.Runtime", "SharpGen.Runtime.COM", "Vortice.Mathematics",
            "Vortice.DirectX", "Vortice.DXGI", "Vortice.D3DCompiler", "Vortice.Direct3D11",
            "Nuclei4.Core", "Nuclei4.Gpu.Abstractions", "Nuclei4.Gpu.D3D11",
            "Nuclei4.Display.Abstractions", "Nuclei4.Display.D3D11"
        };
        private static readonly object Gate = new object();
        private static readonly Dictionary<string, Assembly> Loaded = new Dictionary<string, Assembly>(StringComparer.Ordinal);
        private static Assembly owner;
        private static AssemblyLoadContext context;

        [ModuleInitializer]
        internal static void Initialize()
        {
            owner = typeof(StandaloneAssemblyResolver).Assembly;
            context = AssemblyLoadContext.GetLoadContext(owner);
            context.Resolving += Resolve;
            foreach (string name in Names)
                Resolve(context, new AssemblyName(name));
        }

        private static Assembly Resolve(AssemblyLoadContext requestedContext, AssemblyName requested)
        {
            if (requestedContext != context || !Names.Contains(requested.Name, StringComparer.Ordinal))
                return null;
            lock (Gate)
            {
                if (Loaded.TryGetValue(requested.Name, out Assembly cached))
                    return cached;
                string resource = "Nuclei4.Standalone." + requested.Name + ".dll";
                using (Stream input = owner.GetManifestResourceStream(resource))
                {
                    if (input == null)
                        throw new FileNotFoundException("Nuclei standalone payload is missing: " + resource);
                    using (var bytes = new MemoryStream())
                    {
                        input.CopyTo(bytes);
                        bytes.Position = 0;
                        Guid expectedMvid;
                        using (var pe = new PEReader(bytes, PEStreamOptions.LeaveOpen))
                        {
                            MetadataReader metadata = pe.GetMetadataReader();
                            expectedMvid = metadata.GetGuid(metadata.GetModuleDefinition().Mvid);
                        }
                        Assembly existing = context.Assemblies.FirstOrDefault(a => a.GetName().Name == requested.Name);
                        if (existing != null)
                        {
                            if (existing.ManifestModule.ModuleVersionId != expectedMvid)
                                throw new InvalidOperationException("Nuclei has a conflicting loaded assembly: " + existing.FullName + " (MVID " + existing.ManifestModule.ModuleVersionId + "). Install matching Nuclei files and restart Rhino.");
                            Loaded.Add(requested.Name, existing);
                            return existing;
                        }
                        bytes.Position = 0;
                        Assembly loaded = context.LoadFromStream(bytes);
                        if (!String.Equals(loaded.GetName().Name, requested.Name, StringComparison.Ordinal) ||
                            (requested.Version != null && loaded.GetName().Version != requested.Version))
                            throw new InvalidOperationException("Nuclei standalone payload has an incompatible identity: " + resource);
                        Loaded.Add(requested.Name, loaded);
                        return loaded;
                    }
                }
            }
        }
    }
}
#endif
