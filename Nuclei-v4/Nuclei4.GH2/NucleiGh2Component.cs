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
        protected NucleiGh2Component(Nomen nomen) : base(nomen) => UseShortPortNames();

        protected NucleiGh2Component(IReader reader) : base(reader) => UseShortPortNames();

        void UseShortPortNames()
        {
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
        protected NucleiGh2ModularComponent(Nomen nomen) : base(nomen) => UseShortPortNames();

        protected NucleiGh2ModularComponent(IReader reader) : base(reader) => UseShortPortNames();

        void UseShortPortNames()
        {
            if (Parameters == null) return;
            foreach (var parameter in Parameters.Inputs.Concat(Parameters.Outputs))
            {
                if (!string.IsNullOrWhiteSpace(parameter.UserName)) continue;
                string shortName = parameter.DisplayName;
                if (!string.IsNullOrWhiteSpace(shortName)) parameter.UserName = shortName;
            }
        }
    }
}
