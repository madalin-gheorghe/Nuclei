using System;
using System.Collections.Generic;

namespace Nuclei4
{
    internal static class VoxelPreviewSelection
    {
        // Backward-compatible expansion of saved combined entries. New lists
        // expose only individual maps; food and blocked density draw last.
        internal static int[] OrderAndExpand(IEnumerable<int> selected)
        {
            var values = new HashSet<int>();
            if (selected != null)
                foreach (int value in selected)
                {
                    if (value == VoxelPreviewField.AntFood)
                        values.Add(VoxelPreviewField.Food);
                    else if (value == VoxelPreviewField.AntPheromones)
                    {
                        values.Add(VoxelPreviewField.AntFoodPheromones);
                        values.Add(VoxelPreviewField.AntBasePheromones);
                    }
                    else if (value == VoxelPreviewField.AntsAndSlime)
                    {
                        values.Add(VoxelPreviewField.SlimeChemoattractants);
                        values.Add(VoxelPreviewField.AntFoodPheromones);
                        values.Add(VoxelPreviewField.AntBasePheromones);
                    }
                    else if (value >= VoxelPreviewField.MinimumDensity && value <= VoxelPreviewField.AntBasePheromones)
                        values.Add(value);
                }
            var ordered = new List<int>(values);
            ordered.Sort((a, b) => Priority(a).CompareTo(Priority(b)));
            return ordered.ToArray();
        }

        static int Priority(int value)
        {
            if (value == VoxelPreviewField.Food) return 100;
            if (value == VoxelPreviewField.MaximumDensity) return 90;
            if (value == VoxelPreviewField.SlimeChemoattractants) return 80;
            if (value == VoxelPreviewField.AntFoodPheromones) return 70;
            if (value == VoxelPreviewField.AntBasePheromones) return 60;
            return value;
        }
    }
}
