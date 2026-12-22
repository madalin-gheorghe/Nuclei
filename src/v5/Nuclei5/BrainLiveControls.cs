using System;
using System.Collections.Generic;
using System.Linq;

namespace Nuclei5
{
    public sealed partial class SlimeAntBrainSolver
    {
        internal long Initializations { get; private set; }
        internal long RecipeApplications { get; private set; }
        internal string LastSolutionCause { get; private set; }
        internal Action<int> BeforeRecipeWrites;
        internal Action<int> AfterRecipeWrites;
        object[] observedInputs;
        bool pendingSeed;
        int observedOwnerCount;
        bool expiringBrain;
        bool directExpiration;

        // A GH1 input expires its parent, then forwards its own SolutionExpired
        // notification to that parent. A targeted Brain expiry has no trailing
        // input notification. Keep the last cause until the next solve so an
        // explicit M4 pulse after an upstream change is still honored.
        public override void ExpireSolution(bool recompute)
        {
            bool outer = expiringBrain;
            expiringBrain = true;
            try { base.ExpireSolution(recompute); }
            finally { expiringBrain = outer; }
        }

        // A Trigger expires the solver alone. Expiring an upstream setting creates
        // new immutable descriptors. Remember even the staged descriptors so the
        // next targeted solve consumes the newest complete edit exactly once.
        bool ObserveInputs(List<object> inputs, List<object> recipes)
        {
            var next = inputs.Select(value => (object)SlimeAntCanvasData.Get<SlimeAntSetupData>(value)
                    ?? SlimeAntCanvasData.Get<RdSetupData>(value))
                .Concat(recipes.Select(value => SlimeAntCanvasData.Get<SlimeAntRecipeData>(value))).ToArray();
            bool changed = observedInputs != null && !next.SequenceEqual(observedInputs);
            bool needsStaging = (changed || observedInputs == null) && next.Skip(inputs.Count)
                .OfType<SlimeAntRecipeData>().Any(recipe => recipe.StageOnChange);
            bool targeted = directExpiration;
            directExpiration = false;
            if (legacyRecipeClock && targeted && changed && !needsStaging)
            {
                // Refreshed setups are upstream edits in both policies. An
                // explicit M4 recipe solve keeps the same owner descriptors.
                // A failed recipe can leave a null slot. Its position does not
                // change the number of setup descriptors in the last solution.
                int oldOwners = observedOwnerCount;
                if (oldOwners == inputs.Count && next.Take(inputs.Count).All(item =>
                    item != null && Array.IndexOf(observedInputs, item, 0, oldOwners) >= 0))
                    changed = false;
            }
            observedOwnerCount = inputs.Count;
            observedInputs = next;
            return changed || needsStaging;
        }

        string LiveMessage()
        {
            if (faulted) return "Reset required";
            string counts = completedSteps + " ticks";
            foreach (var rd in rdSessions.Values.OrderBy(r => r.Setup.Id))
                counts += $" · {rd.Engine.UpdateCount} RD updates · F {rd.Engine.LastFeedSource ?? rd.Setup.Settings.FeedSource}"
                    + $" K {rd.Engine.LastKillSource ?? rd.Setup.Settings.KillSource}";
            return counts + (pendingSeed ? " · Seed pending Reset" : "") + (LastSolutionCause == "Edit staged" ? " · Staged" : "");
        }

        string StructuralChange(IReadOnlyList<BrainSetup> setups)
        {
            if (setups.Count != SimulationCount) return "Simulation count changed.";
            foreach (var next in setups)
            {
                if (next.Particle == null)
                {
                    if (!rdSessions.TryGetValue(next.Id, out var rd) || !rd.Initial.AlignedWith(next.ReactionDiffusion))
                        return "RD identity, dimensions, spacing or boundary changed.";
                    continue;
                }
                if (!sessions.TryGetValue(next.Id, out var session)) return "Particle setup identity changed.";
                var initial = session.Initial;
                var current = next.Particle;
                var reason = ParticleStructureChange(initial, current);
                if (reason != null) return reason;
            }
            return null;
        }

        internal static bool SameParticleStructure(SlimeAntSetupData initial, SlimeAntSetupData current) =>
            ParticleStructureChange(initial, current) == null;

        static string ParticleStructureChange(SlimeAntSetupData initial, SlimeAntSetupData current)
        {
            var a = initial.Voxels;
            var b = current.Voxels;
            if (a?.ResX != b?.ResX || a?.ResY != b?.ResY || a?.ResZ != b?.ResZ || a?.VoxelSize != b?.VoxelSize)
                return "Particle grid or spacing changed.";
            if (initial.Settings.WrapBoundaries != current.Settings.WrapBoundaries
                || initial.Settings.DynamicPopulation != current.Settings.DynamicPopulation
                || initial.Settings.MaximumPopulation != current.Settings.MaximumPopulation)
                return "Boundary or population topology changed.";
            if (initial.Groups.Length != current.Groups.Length) return "Particle group count changed.";
            for (int i = 0; i < current.Groups.Length; i++)
            {
                var previous = initial.Groups[i];
                var group = current.Groups[i];
                if (group.ant != previous.ant || previous.SourceId != group.SourceId || previous.SourceIteration != group.SourceIteration)
                    return $"Group {i + 1} identity or species changed.";
                if (group.RequestedParticleCount != previous.RequestedParticleCount || group.particles.Count != previous.particles.Count)
                    return $"Group {i + 1} population changed.";
            }
            return null;
        }

        bool SeedChanged(IReadOnlyList<BrainSetup> setups)
        {
            foreach (var next in setups)
            {
                if (next.Particle == null)
                {
                    if (rdSessions[next.Id].Initial.Seed.Signature != next.ReactionDiffusion.Seed.Signature) return true;
                    continue;
                }
                var initial = sessions[next.Id].Initial;
                for (int i = 0; i < initial.Groups.Length; i++)
                    if (initial.Groups[i].SpawnSignature != next.Particle.Groups[i].SpawnSignature) return true;
            }
            return false;
        }

        List<Action> PrepareRuntime(IReadOnlyList<BrainSetup> setups)
        {
            var changes = new List<Action>();
            foreach (var next in setups)
            {
                if (next.Particle == null)
                {
                    var rd = rdSessions[next.Id];
                    var setup = next.ReactionDiffusion;
                    if (ReferenceEquals(rd.Setup, setup)) continue;
                    setup.Settings.Prepare(rd.Engine);
                    changes.Add(() =>
                    {
                        rd.Engine.ApplyPreparedRuntime();
                        rd.Setup = setup;
                    });
                    continue;
                }
                var session = sessions[next.Id];
                var current = next.Particle;
                if (ReferenceEquals(current, session.Setup)) continue;
                var groups = current.Groups;
                var runtime = session.Snapshot.ParticleGroups;
                SolverGpuInputSnapshot.CaptureRuntimeGroupSettings(groups, runtime, out var data0, out var data1, out _, out _);
                var colors = SolverGpuInputSnapshot.CaptureGroupColors(groups);
                if (data0.Concat(data1).Any(value => float.IsNaN(value) || float.IsInfinity(value)))
                    throw new ArgumentException("All particle controls must be finite.");
                changes.Add(() =>
                {
                    if (!session.Engine.UpdateGroupSettings(data0, data1, colors))
                        throw new InvalidOperationException("GPU group buffer does not match the setup.");
                    for (int i = 0; i < groups.Length; i++)
                    {
                        var target = runtime[i];
                        var source = groups[i];
                        target.speed = source.speed;
                        target.sensorDistance = source.sensorDistance;
                        target.sensorAngle = source.sensorAngle;
                        target.rotationAngle = source.rotationAngle;
                        target.depositValue = source.depositValue;
                        target.wanderFrequency = source.wanderFrequency;
                        target.baseWanderFrequency = source.baseWanderFrequency;
                        target.color = source.color;
                        SolverGpuInputSnapshot.ApplyV3ParticleGroupMetadata(target, target.particles.Count);
                    }
                    session.Setup = current;
                });
            }
            return changes;
        }
    }
}
