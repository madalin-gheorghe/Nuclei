using Grasshopper.Kernel;
using Grasshopper.Kernel.Special;

namespace Nuclei5
{
    internal static class SolverIterationLimit
    {
        internal static void PauseDedicatedTimers(GH_Component solver)
        {
            foreach (var timer in RunningDedicatedTimers(solver)) timer.Locked = true;
        }

        internal static bool HasFastDedicatedTimer(GH_Component solver, int milliseconds)
        {
            foreach (var timer in RunningDedicatedTimers(solver))
                if (timer.Interval <= milliseconds) return true;
            return false;
        }

        internal static GH_Timer FindFastStartTrigger(GH_Component solver)
        {
            var document = solver.OnPingDocument();
            if (document == null) return null;

            GH_Timer dedicated = null;
            foreach (var item in document.Objects)
            {
                if (!(item is GH_Timer timer) || timer.Manual) continue;
                if (timer.Interval <= 20 && !timer.LockTargets && TargetsOnly(timer, solver, document))
                {
                    if (dedicated != null) return null;
                    dedicated = timer;
                }
                else if (!timer.Locked)
                {
                    // A first pulse starts a document solution. Leave shared timelines
                    // to Grasshopper if any other automatic Trigger is running.
                    return null;
                }
            }
            return dedicated;
        }

        static System.Collections.Generic.IEnumerable<GH_Timer> RunningDedicatedTimers(GH_Component solver)
        {
            var document = solver.OnPingDocument();
            if (document == null) yield break;

            foreach (var item in document.Objects)
            {
                if (!(item is GH_Timer timer) || timer.Locked || timer.Manual) continue;
                if (TargetsOnly(timer, solver, document)) yield return timer;
            }
        }

        static bool TargetsOnly(GH_Timer timer, GH_Component solver, GH_Document document)
        {
            bool targetsSolver = false;
            foreach (var id in timer.Targets)
            {
                var target = document.FindObject(id, true);
                if (target == null) continue;
                if (!ReferenceEquals(target, solver)) return false;
                targetsSolver = true;
            }
            return targetsSolver;
        }
    }
}
