using System;
using System.IO;

namespace Nuclei4
{
    internal static class RendererDiagnostics
    {
        internal static readonly string RunDirectory = ResolveDirectory();

        // One session per loaded Core assembly. Never create a checkout on a user's machine.
        private static string ResolveDirectory()
        {
            try
            {
                string root = Environment.GetEnvironmentVariable("NUCLEI_REPO_ROOT");
                if (string.IsNullOrWhiteSpace(root)) root = @"C:\Nuclei";
                if (!Path.IsPathRooted(root) || !File.Exists(Path.Combine(root, "AGENTS.md"))
                    || !Directory.Exists(Path.Combine(root, "src", "v4"))) return null;
                string run = "v4-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture)
                    + "-" + Guid.NewGuid().ToString("N");
                return Path.Combine(Path.GetFullPath(root), "development", "renderer-diagnostics", "scratch", run);
            }
            catch (Exception) { return null; }
        }

        internal static string FilePath(string name)
        {
            return RunDirectory == null ? null : Path.Combine(RunDirectory, name);
        }
    }
}
