using System;
using System.IO;
using System.Linq;
using Eto.Forms;
using GrasshopperIO;
using GrasshopperIO.DataBase;

namespace Nuclei4.GH2
{
    internal static class Gh2ModeMenu
    {
        internal static readonly Name UpgradeIssueKey = new Name("ModeUpgradeIssue");

        internal static void Append(ContextMenu menu, int selected, int[] values, Action<int> select)
        {
            string[] labels = { "Minimum", "Maximum", "Average" };
            for (int i = 0; i < labels.Length; i++)
            {
                int value = values[i];
                var command = new CheckCommand { MenuText = labels[i], Checked = selected == value };
                command.Executed += (sender, args) => select(value);
                menu.Items.Add(command.CreateMenuItem());
            }
        }

        /// <summary>Move the old final scalar mode input into saved menu state.</summary>
        internal static IReader Upgrade(IReader reader, string portName, Name key, int fallback)
        {
            var inputs = reader.FindReader(new Name("Parameters"))?.FindReader(new Name("in"));
            int count = inputs?.TryRead(new Name("n"), 0) ?? 0;
            if (count == 0) return reader;
            var last = inputs.FindReader(new Name("i", count - 1));
            if (last?.FindReader(new Name("Nomen"))?.TryRead(new Name("Name"), "") != portName) return reader;
            if (reader is not IWriter writer)
                throw new InvalidOperationException("Cannot safely upgrade the saved " + portName + " input.");

            using (var stream = new MemoryStream(IO.WriteNodeToByteArray(writer, "Mode menu upgrade")))
            {
                var copy = (Node)IO.ReadNodeFromStream(stream, null);
                var savedInputs = copy.FindNode(new Name("Parameters")).FindNode(new Name("in"));
                var oldMode = savedInputs.FindNode(new Name("i", count - 1));
                var values = oldMode.FindNode(new Name("PersistentData"))?.Nodes
                    .Where(n => n.Name.ToString().StartsWith("β"))
                    .SelectMany(n => n.FindItem(new Name("ι"))?.RawData as int[] ?? Array.Empty<int>()).ToArray()
                    ?? Array.Empty<int>();
                int mode = values.Length > 0 ? values[0] : fallback;
                var ids = ((IReader)oldMode.FindNode(new Name("Inputs"))).TryRead(new Name("Ids"), Array.Empty<Guid>());
                string expression = ((IReader)oldMode).TryRead(new Name("Expression"), "");
                if (ids.Length > 0 || values.Length > 1 || !string.IsNullOrWhiteSpace(expression) || oldMode.HasNode(new Name("Expression")))
                {
                    string issue = portName + " input " + ((IReader)oldMode).TryRead(new Name("id"), Guid.Empty)
                        + " cannot be represented by one saved menu choice. Sources: " + string.Join(", ", ids)
                        + ". Select a fixed mode from the component menu to acknowledge this change.";
                    copy.RemoveItem(UpgradeIssueKey);
                    ((IWriter)copy).String(UpgradeIssueKey, issue);
                }
                copy.RemoveItem(key);
                ((IWriter)copy).Integer32(key, mode);
                savedInputs.RemoveNode(oldMode.Name);
                savedInputs.RemoveItem(new Name("n"));
                ((IWriter)savedInputs).Integer32(new Name("n"), count - 1);
                return (IReader)copy;
            }
        }
    }
}
