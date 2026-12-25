using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;

[assembly: Guid("3e2796a5-0579-c10f-1d27-c1284fa1b233")]

namespace Nuclei5.GH2.Host;

public sealed class Nuclei5StandalonePlugin : Grasshopper2.Framework.Plugin
{
    private static readonly object Gate = new();
    private static Assembly inner;

    public override string Name => "N5";

    protected override Assembly[] SatelliteAssemblies
    {
        get
        {
            lock (Gate)
            {
                if (inner == null)
                {
                    Assembly owner = typeof(Nuclei5StandalonePlugin).Assembly;
                    using Stream resource = owner.GetManifestResourceStream("Nuclei5.GH2.Standalone.Inner.rhp")
                        ?? throw new FileNotFoundException("Embedded Nuclei GH2 adapter is missing.");
                    using var bytes = new MemoryStream();
                    resource.CopyTo(bytes);
                    bytes.Position = 0;
                    AssemblyLoadContext context = AssemblyLoadContext.GetLoadContext(owner)
                        ?? throw new InvalidOperationException("GH2 assembly load context is unavailable.");
                    Assembly loaded = context.LoadFromStream(bytes);
                    RuntimeHelpers.RunModuleConstructor(loaded.ManifestModule.ModuleHandle);
                    inner = loaded;
                }
                return new[] { inner };
            }
        }
    }
}
