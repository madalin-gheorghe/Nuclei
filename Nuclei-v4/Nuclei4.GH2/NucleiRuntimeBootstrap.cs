using System;
using System.IO;
using System.Linq;
using System.Reflection;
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
        [ModuleInitializer]
        internal static void Initialize()
        {
            Assembly owner = typeof(NucleiRuntimeBootstrap).Assembly;
            AssemblyLoadContext context = AssemblyLoadContext.GetLoadContext(owner);
            string directory = Path.GetDirectoryName(owner.Location);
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
                Pin(context, directory, name, version);
            }
            foreach (string name in new[]
            {
                "Nuclei4.Core", "Nuclei4.Display.Abstractions", "Nuclei4.Gpu.Abstractions",
                "Nuclei4.Display.D3D11", "Nuclei4.Gpu.D3D11", "Nuclei4"
            })
            {
                Pin(context, directory, name, owner.GetName().Version);
            }
        }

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
    }
}
