using Grasshopper2.UI.Icon;

namespace Nuclei5.GH2
{
  public sealed class Nuclei5_GH2PluginInfo : Grasshopper2.Framework.Plugin
    {
    // Id, name, description, version, author and copyright are read from the assembly
    // attributes in the project file and AssemblyInfo.cs. Override the matching
    // properties here to supply them yourself.

    public override string Name => "N5";
    public override IIcon Icon => AbstractIcon.FromResource("Nuclei5.GH2Plugin", typeof(Nuclei5_GH2PluginInfo));
  }
}
