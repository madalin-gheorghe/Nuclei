using System;
using System.Reflection;
using Grasshopper;
using Grasshopper.GUI;
using Grasshopper.GUI.Ribbon;
using Grasshopper.Kernel;
using Rhino;

namespace Nuclei5.Properties
{
    public class Nuclei2Icon : GH_AssemblyPriority
    {
        private const long StartupLimitMs = 60000;
        private const long StableRibbonMs = 5000;
        private static long startedAt;
        private static long stableSince;
        private static int previousTabCount;
        private static int consecutiveChecks;

        public override GH_LoadingInstruction PriorityLoad()
        {
            if (RhinoApp.ExeVersion < 9)
            {
                RhinoApp.WriteLine("Nuclei5 requires Rhino 9 or newer.");
                return GH_LoadingInstruction.Abort;
            }

            Instances.ComponentServer.AddCategoryIcon("Nuclei5", Resources.Nuclei2);
            Instances.ComponentServer.AddCategoryShortName("Nuclei5", "N5");
            Instances.ComponentServer.AddCategorySymbolName("Nuclei5", 'N');
            startedAt = Environment.TickCount64;
            previousTabCount = -1;
            consecutiveChecks = 0;
            RhinoApp.Idle -= PlaceNuclei5Tab;
            RhinoApp.Idle += PlaceNuclei5Tab;
            return GH_LoadingInstruction.Proceed;
        }

        private static void PlaceNuclei5Tab(object sender, EventArgs e)
        {
            // Other plug-ins can insert a category after the first idle callback.
            // Observe startup only. Never delay the UI thread or retain an editor.
            long now = Environment.TickCount64;
            if (now - startedAt >= StartupLimitMs) RhinoApp.Idle -= PlaceNuclei5Tab;
            var editor = Instances.DocumentEditor;
            if (editor == null || editor.IsDisposed) return;

            // GH1 keeps the editor's ribbon accessor internal.
            const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            var ribbon = typeof(GH_DocumentEditor).GetProperty("Ribbon", members)?.GetValue(editor) as GH_Ribbon;
            if (ribbon == null) return;

            int current = ribbon.Tabs.FindIndex(tab => tab.NameFull == "Nuclei5");
            if (current < 0) return;
            int after = ribbon.Tabs.FindIndex(tab => tab.NameFull == "Nuclei4");
            if (after < 0)
            {
                previousTabCount = -1;
                return;
            }

            if (!editor.Visible || previousTabCount != ribbon.Tabs.Count || current != after + 1)
            {
                previousTabCount = ribbon.Tabs.Count;
                stableSince = now;
                consecutiveChecks = 0;
            }
            if (current == after + 1)
            {
                if (++consecutiveChecks >= 3 && now - stableSince >= StableRibbonMs)
                    RhinoApp.Idle -= PlaceNuclei5Tab;
                return;
            }

            var active = ribbon.ActiveTabName;
            var tabToMove = ribbon.Tabs[current];
            int target = current < after ? after : after + 1;
            ribbon.Tabs.RemoveAt(current);
            ribbon.Tabs.Insert(target, tabToMove);
            try
            {
                ribbon.ActiveTabName = active;
                ribbon.LayoutRibbon();
                ribbon.Invalidate();
            }
            catch (InvalidOperationException error)
            {
                RhinoApp.Idle -= PlaceNuclei5Tab;
                ribbon.Tabs.RemoveAt(target);
                ribbon.Tabs.Insert(current, tabToMove);
                ribbon.ActiveTabName = active;
                RhinoApp.WriteLine($"Nuclei5 ribbon layout could not be updated: {error.Message}");
            }
        }
    }
}
