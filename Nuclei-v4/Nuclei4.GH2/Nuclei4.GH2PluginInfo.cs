using Grasshopper2.UI.Icon;

namespace Nuclei4.GH2
{
  public sealed class Nuclei4_GH2PluginInfo : Grasshopper2.Framework.Plugin
    {
    // Id, name, description, version, author and copyright are read from the assembly
    // attributes in the project file and AssemblyInfo.cs. Override the matching
    // properties here to supply them yourself.
    
    public override string Name => "Nuclei4.GH2";
    public override IIcon Icon => AbstractIcon.FromResource("Nuclei4.GH2Plugin", typeof(Nuclei4_GH2PluginInfo));
  }
}
