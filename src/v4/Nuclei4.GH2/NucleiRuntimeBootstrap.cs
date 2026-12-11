using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace Nuclei4.GH2
{
    /// <summary>
    /// Anchor shared runtime contracts before GH1 interop can resolve a stale
    /// copy from Grasshopper/Libraries. Never overwrite another installation.
    /// </summary>
    internal static class NucleiRuntimeBootstrap
    {
#if NUCLEI_STANDALONE
        private static readonly object StandaloneGate = new object();
        private static readonly System.Collections.Generic.Dictionary<string, Assembly> StandaloneLoaded =
            new System.Collections.Generic.Dictionary<string, Assembly>(StringComparer.Ordinal);
        private static Assembly standaloneOwner;
#endif
        [ModuleInitializer]
        internal static void Initialize()
        {
            Assembly owner = typeof(NucleiRuntimeBootstrap).Assembly;
            AssemblyLoadContext context = AssemblyLoadContext.GetLoadContext(owner);
#if NUCLEI_STANDALONE
            standaloneOwner = owner;
            context.Resolving += ResolveStandalone;
#else
            string directory = Path.GetDirectoryName(owner.Location);
#endif
            // GH2 does not probe third-party DLLs merely because they are beside
            // an RHP. Pin them before D3D11 code is JIT compiled. Opening GH1
            // first used to hide this missing cold-start step.
            foreach (string name in new[]
            {
                "SharpGen.Runtime", "SharpGen.Runtime.COM", "Vortice.Mathematics",
                "Vortice.DirectX", "Vortice.DXGI", "Vortice.D3DCompiler", "Vortice.Direct3D11"
            })
            {
                Version version = name.StartsWith("SharpGen.", StringComparison.Ordinal)
                    ? new Version(2, 0, 0, 0)
                    : name == "Vortice.Mathematics" ? new Version(1, 4, 0, 0) : new Version(2, 4, 1, 0);
#if NUCLEI_STANDALONE
                PinStandalone(context, name, version);
#else
                Pin(context, directory, name, version);
#endif
            }
            foreach (string name in new[]
            {
                "Nuclei4.Core", "Nuclei4.Display.Abstractions", "Nuclei4.Gpu.Abstractions",
                "Nuclei4.Display.D3D11", "Nuclei4.Gpu.D3D11", "Nuclei4"
            })
            {
#if NUCLEI_STANDALONE
                PinStandalone(context, name, owner.GetName().Version);
#else
                Pin(context, directory, name, owner.GetName().Version);
#endif
            }
        }

#if NUCLEI_STANDALONE
        static Assembly ResolveStandalone(AssemblyLoadContext context, AssemblyName requested)
        {
            if (standaloneOwner.GetManifestResourceInfo("Nuclei4.Standalone." + requested.Name + ".dll") == null)
                return null;
            return PinStandalone(context, requested.Name, requested.Version);
        }

        static Assembly PinStandalone(AssemblyLoadContext context, string name, Version requiredVersion)
        {
            lock (StandaloneGate)
            {
                if (StandaloneLoaded.TryGetValue(name, out Assembly cached))
                    return cached;
                string resource = "Nuclei4.Standalone." + name + ".dll";
                using (Stream input = standaloneOwner.GetManifestResourceStream(resource))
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
                    Assembly existing = context.Assemblies.FirstOrDefault(a => a.GetName().Name == name);
                    if (existing != null)
                    {
                        if (existing.GetName().Version != requiredVersion || existing.ManifestModule.ModuleVersionId != expectedMvid)
                            throw new InvalidOperationException("Nuclei has a conflicting loaded assembly: " + existing.FullName + " (MVID " + existing.ManifestModule.ModuleVersionId + "). Install matching Nuclei files and restart Rhino.");
                        StandaloneLoaded.Add(name, existing);
                        return existing;
                    }
                        bytes.Position = 0;
                        Assembly loaded = context.LoadFromStream(bytes);
                        if (loaded.GetName().Name != name || loaded.GetName().Version != requiredVersion)
                            throw new InvalidOperationException("Nuclei standalone payload has an incompatible identity: " + resource);
                        StandaloneLoaded.Add(name, loaded);
                        return loaded;
                    }
                }
            }
        }
#else

        static void Pin(AssemblyLoadContext context, string directory, string name, Version requiredVersion)
        {
                string path = Path.Combine(directory, name + ".dll");
                if (!File.Exists(path))
                    throw new FileNotFoundException("Nuclei installation is incomplete. Install the entire matching runtime folder and restart Rhino.", path);
                AssemblyName expected = AssemblyName.GetAssemblyName(path);
                if (expected.Name != name || expected.Version != requiredVersion)
                    throw new InvalidOperationException("Nuclei installation contains mixed versions: " + path
                        + " is " + expected.Version + "; this adapter requires " + requiredVersion
                        + ". Install a complete matching version and restart Rhino.");
                Assembly loaded = context.Assemblies.FirstOrDefault(a => a.GetName().Name == name);
                if (loaded != null && loaded.FullName != expected.FullName)
                    throw new InvalidOperationException("Nuclei cannot use an older shared library already loaded by Rhino: "
                        + loaded.Location + " (" + loaded.GetName().Version + "). This installation needs "
                        + expected.Version + ". Update the old Nuclei installation and restart Rhino.");
                if (loaded == null)
                    loaded = context.LoadFromAssemblyPath(path);
                if (loaded.FullName != expected.FullName)
                    throw new InvalidOperationException("Rhino resolved a conflicting Nuclei runtime instead of " + path
                        + ". Align the installed Nuclei versions and restart Rhino.");
        }
#endif
    }
}
