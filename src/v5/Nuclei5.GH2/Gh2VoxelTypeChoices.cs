using System;
using System.Linq;
using System.Reflection;
using Grasshopper2.Components;
using Grasshopper2.Parameters;
using Grasshopper2.Parameters.Special;
using Nuclei5;

namespace Nuclei5.GH2
{
    internal static class Gh2VoxelTypeChoices
    {
        // GH2 exposes the current selection publicly, but keeps list-item replacement internal.
        const BindingFlags Internal = BindingFlags.Instance | BindingFlags.NonPublic;
        static readonly MethodInfo getListItem = typeof(ValueListObject).GetMethod("ItemInternal", Internal);
        static readonly Type listItemType = getListItem?.ReturnType;
        static readonly MethodInfo setListItems = listItemType == null ? null : typeof(ValueListObject).GetMethod(
            "Set", Internal, null, new[] { listItemType.MakeArrayType(), typeof(bool) }, null);
        static readonly ConstructorInfo createListItem = listItemType?.GetConstructors().SingleOrDefault(ctor => ctor.GetParameters().Length == 4);
        static readonly PropertyInfo itemText = listItemType?.GetProperty("Text");
        static readonly PropertyInfo itemName = listItemType?.GetProperty("Name");
        static readonly PropertyInfo itemMeta = listItemType?.GetProperty("Meta");

        internal static void AddPresets(InputAdder adder, string description, bool includeRuntimeFields = false)
        {
            var type = adder.AddInteger("Type", "type", description, Gh2Input.Integer(0), Access.Item, Requirement.MustExist);
            type.Presets.Add("Minimum Density", string.Empty, VoxelPreviewField.MinimumDensity);
            type.Presets.Add("Maximum Density", string.Empty, VoxelPreviewField.MaximumDensity);
            type.Presets.Add("Speed", string.Empty, VoxelPreviewField.Speed);
            type.Presets.Add("Sensor Distance", string.Empty, VoxelPreviewField.SensorDistance);
            type.Presets.Add("Sensor Angle", string.Empty, VoxelPreviewField.SensorAngle);
            type.Presets.Add("Rotation Angle", string.Empty, VoxelPreviewField.RotationAngle);
            type.Presets.Add("Food", string.Empty, VoxelPreviewField.Food);
            if (!includeRuntimeFields) return;
            type.Presets.Add("Slime Chemoattractants", string.Empty, VoxelPreviewField.SlimeChemoattractants);
            type.Presets.Add("Ant Food Pheromones", string.Empty, VoxelPreviewField.AntFoodPheromones);
            type.Presets.Add("Ant Base Pheromones", string.Empty, VoxelPreviewField.AntBasePheromones);
        }

        internal static void MigratePresets(NucleiGh2Component component)
        {
            if (!(component.Parameters.Input(1) is IParameter<int> parameter)) return;
            MigrateFoodPresets(parameter.Presets);
        }

        static void MigrateFoodPresets(Presets<int> presets)
        {
            var items = presets.AllPresets.ToArray();
            if (!items.Any(item => item.Value == VoxelPreviewField.AntFood
                || (item.Value == VoxelPreviewField.Food && item.Name != "Food"))) return;

            presets.Clear();
            bool addedFood = false;
            foreach (var item in items)
            {
                if (VoxelPreviewField.SourceField(item.Value) != VoxelPreviewField.Food)
                {
                    presets.Add(item);
                    continue;
                }
                if (addedFood) continue;
                presets.Add("Food", string.Empty, VoxelPreviewField.Food);
                addedFood = true;
            }
        }

        internal static void MigrateList(NucleiGh2Component component, bool multiple = false)
        {
            var document = component.Document;
            if (document == null) return;
            var input = component.Parameters.Inputs.ElementAt(1);
            for (int i = 0; i < input.Inputs.Count; i++)
                if (document.Objects.FindParameter(input.Inputs[i]) is ValueListObject list) MigrateItems(list, multiple);
        }

        static void MigrateItems(ValueListObject list, bool multiple)
        {
            if (multiple && list.Mode != ValueListMode.PickAll) list.Mode = ValueListMode.PickAll;

            if (setListItems == null || createListItem == null || itemText == null || itemName == null || itemMeta == null) return;
            var items = Enumerable.Range(0, list.ItemCount).Select(index => getListItem.Invoke(list, new object[] { index })).ToArray();
            int food = Array.FindIndex(items, item => (itemText.GetValue(item) as string)?.Trim() == "6");
            int legacy = Array.FindIndex(items, item => (itemText.GetValue(item) as string)?.Trim() == "13");
            if (legacy < 0 && (food < 0 || (string)itemName.GetValue(items[food]) == "Food")) return;

            // Keep a selected legacy value available to authoring components until they merge the maps.
            int keep = legacy >= 0 && list.ItemSelected(legacy) && (food < 0 || !list.ItemSelected(food)) ? legacy : food >= 0 ? food : legacy;
            object original = items[keep];
            items[keep] = createListItem.Invoke(new[] { "Food", itemText.GetValue(original), list.ItemSelected(keep), itemMeta.GetValue(original) });
            var retained = items.Where((item, index) => index == keep || (index != food && index != legacy)).ToArray();
            Array replacement = Array.CreateInstance(listItemType, retained.Length);
            Array.Copy(retained, replacement, retained.Length);
            setListItems.Invoke(list, new object[] { replacement, false });
        }
    }
}
