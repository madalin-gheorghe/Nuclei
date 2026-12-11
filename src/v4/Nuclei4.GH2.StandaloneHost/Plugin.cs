using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;

[assembly: Guid("3657fd46-76a2-4bc3-80c1-21049a8e41ba")]

namespace Nuclei4.GH2.Host;

public sealed class Nuclei4StandalonePlugin : Grasshopper2.Framework.Plugin
{
    private static readonly object Gate = new();
    private static Assembly inner;

    public override string Name => "Nuclei";

    protected override Assembly[] SatelliteAssemblies
    {
        get
        {
            lock (Gate)
            {
                if (inner == null)
                {
                    Assembly owner = typeof(Nuclei4StandalonePlugin).Assembly;
                    using Stream resource = owner.GetManifestResourceStream("Nuclei4.GH2.Standalone.Inner.rhp")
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
