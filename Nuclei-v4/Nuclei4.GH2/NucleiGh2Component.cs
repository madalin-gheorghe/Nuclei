using System.Linq;
using Grasshopper2.Components;
using Grasshopper2.Doc;
using Grasshopper2.UI;
using GrasshopperIO;

namespace Nuclei4.GH2
{
    /// <summary>
    /// Gives GH2 ports the same visible short names used by the V4 GH1
    /// components, while leaving each port's descriptive help text intact.
    /// </summary>
    public abstract class NucleiGh2Component : Component
    {
        protected override Grasshopper2.UI.Icon.IIcon IconInternal => Gh2ComponentIcons.For(GetType()) ?? base.IconInternal;
        protected NucleiGh2Component(Nomen nomen) : base(nomen.WithName(Gh2ComponentNames.Clean(nomen.Name))) => UseShortPortNames();

        protected NucleiGh2Component(IReader reader) : base(Gh2ComponentNames.CleanReader(reader)) => UseShortPortNames();

        void UseShortPortNames()
        {
            if (!string.IsNullOrWhiteSpace(UserName)) UserName = Gh2ComponentNames.Clean(UserName);
            if (GetType() == typeof(Gh2Iterations) && (string.IsNullOrWhiteSpace(UserName) || UserName == "Solver Iterations")) UserName = "Iterations";
            if (Parameters == null) return;
            foreach (var parameter in Parameters.Inputs.Concat(Parameters.Outputs))
            {
                if (!string.IsNullOrWhiteSpace(parameter.UserName)) continue;
                string shortName = parameter.DisplayName;
                if (!string.IsNullOrWhiteSpace(shortName)) parameter.UserName = shortName;
            }
        }
    }

    /// <summary>Short-name policy for components that define modular ports.</summary>
    public abstract class NucleiGh2ModularComponent : ModularComponent
    {
        protected override Grasshopper2.UI.Icon.IIcon IconInternal => Gh2ComponentIcons.For(GetType()) ?? base.IconInternal;
        protected NucleiGh2ModularComponent(Nomen nomen) : base(nomen.WithName(Gh2ComponentNames.Clean(nomen.Name))) => UseShortPortNames();

        protected NucleiGh2ModularComponent(IReader reader) : base(Gh2ComponentNames.CleanReader(reader)) => UseShortPortNames();

        void UseShortPortNames()
        {
            if (!string.IsNullOrWhiteSpace(UserName)) UserName = Gh2ComponentNames.Clean(UserName);
            if (Parameters == null) return;
            foreach (var parameter in Parameters.Inputs.Concat(Parameters.Outputs))
            {
                if (!string.IsNullOrWhiteSpace(parameter.UserName)) continue;
                string shortName = parameter.DisplayName;
                if (!string.IsNullOrWhiteSpace(shortName)) parameter.UserName = shortName;
            }
        }
    }

    internal static class Gh2ComponentNames
    {
        internal static IReader MatchPortName(IReader reader, string side, int index, string oldName, string name)
        {
            var nomen = reader.FindReader(new Name("Parameters"))?.FindReader(new Name(side))?
                .FindReader(new Name("i", index))?.FindReader(new Name("Nomen"));
            if (nomen?.TryRead(new Name("Name"), "") != oldName) return reader;
            if (reader is not IWriter writer) return reader;
            using (var stream = new System.IO.MemoryStream(IO.WriteNodeToByteArray(writer, "Port label parity")))
            {
                var copy = (GrasshopperIO.DataBase.Node)IO.ReadNodeFromStream(stream, null);
                var target = copy.FindNode(new Name("Parameters")).FindNode(new Name(side))
                    .FindNode(new Name("i", index)).FindNode(new Name("Nomen"));
                target.RemoveItem(new Name("Name"));
                ((IWriter)target).String(new Name("Name"), name);
                return (IReader)copy;
            }
        }

        internal static IReader CleanReader(IReader reader)
        {
            var nomen = reader.FindReader(new Name("Nomen"));
            string name = nomen?.TryRead(new Name("Name"), "") ?? "";
            string clean = Clean(name);
            if (clean == name) return reader;
            if (reader is not IWriter writer) return reader;
            var node = (GrasshopperIO.DataBase.Node)IO.ReadNodeFromStream(
                new System.IO.MemoryStream(IO.WriteNodeToByteArray(writer, "Component name upgrade")), null);
            var target = node.FindNode(new Name("Nomen"));
            target.RemoveItem(new Name("Name"));
            ((IWriter)target).String(new Name("Name"), clean);
            return (IReader)node;
        }
        internal static string Clean(string name)
        {
            string clean = System.Text.RegularExpressions.Regex.Replace(name ?? "",
                @"\b(?:Nuclei\s*(?:v\s*)?4|Grasshopper\s*2|GH2)\b[\s:·.\-]*", "",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim();
            if (clean == "to Dendro Volume") clean = "To Dendro Volume";
            return clean;
        }
    }
}
