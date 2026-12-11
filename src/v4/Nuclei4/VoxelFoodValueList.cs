using Grasshopper.Kernel;
using Grasshopper.Kernel.Special;
using System.Linq;

namespace Nuclei4
{
    /// <summary>
    /// Keeps legacy index 13 selections readable while presenting one shared
    /// Food choice (index 6) in saved and newly generated V4 lists.
    /// </summary>
    internal static class VoxelFoodValueList
    {
        public static void EnsureSeparateFoodChoices(GH_Component component, int inputIndex)
        {
            if (component == null || component.Params == null || component.Params.Input == null
                || inputIndex < 0 || inputIndex >= component.Params.Input.Count
                || component.Params.Input[inputIndex].SourceCount != 1)
            {
                return;
            }

            GH_ValueList valueList = component.Params.Input[inputIndex].Sources[0] as GH_ValueList;
            if (valueList == null) return;

            GH_ValueListItem food = valueList.ListItems.FirstOrDefault(item => item.Expression == "6");
            GH_ValueListItem antFood = valueList.ListItems.FirstOrDefault(item => item.Expression == "13");
            if (food != null)
            {
                food.Name = "Food";
                if (antFood != null && antFood.Selected) food.Selected = true;
            }
            else if (antFood != null)
            {
                valueList.ListItems.Add(new GH_ValueListItem("Food", "6") { Selected = antFood.Selected });
            }
            if (antFood != null) valueList.ListItems.Remove(antFood);
        }
    }
}
