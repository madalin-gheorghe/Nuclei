using System;
using System.Collections.Generic;
using System.Linq;

namespace Nuclei5
{
    public sealed partial class SlimeAntBrainSolver
    {
        readonly Dictionary<Guid, (RdSetupData Setup, SlimeAntRecipeData[] Recipes)> checkedSpatial =
            new Dictionary<Guid, (RdSetupData, SlimeAntRecipeData[])>();

        void ValidateSpatialRecipes(IReadOnlyList<BrainSetup> setups, List<SlimeAntRecipeData> recipes)
        {
            foreach (var owner in setups)
            {
                var rd = owner.ReactionDiffusion;
                if (rd == null) continue;
                if (checkedSpatial.TryGetValue(rd.Id, out var validated)
                    && ReferenceEquals(validated.Setup, rd) && recipes.SequenceEqual(validated.Recipes)) continue;
                var bounds = new Dictionary<RdField, (float Min, float Max)>();
                foreach (var recipe in recipes)
                {
                    if (recipe.TargetId != rd.Id || recipe.TargetKey < SlimeAntFieldKey.RdDa) continue;
                    var field = RdKey(recipe.TargetKey);
                    if (!GpuRecipeExpression.TryOutputBounds(recipe.Formula.Code, out float min, out float max))
                        throw new ArgumentException($"Use an outer clamp(value, minimum, maximum) with finite numeric limits for {field}.");
                    RdSpatialData.ValidateValue(field, min);
                    RdSpatialData.ValidateValue(field, max);
                    bounds.Add(field, (min, max));
                }
                var settings = rd.Settings;
                if (bounds.Count > 0)
                    RdSpatialValidation.Validate(settings.Spatial, rd.Grid.Nx, rd.Grid.Ny, settings.Da, settings.Db,
                        settings.Dt, settings.Periodic, bounds);
                checkedSpatial[rd.Id] = (rd, recipes.ToArray());
            }
            foreach (var id in checkedSpatial.Keys.Where(id => !setups.Any(s => s.Id == id)).ToArray())
                checkedSpatial.Remove(id);
        }
    }
}
