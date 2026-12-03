using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GrasshopperIO;
using GrasshopperIO.DataBase;

namespace Nuclei4.GH2
{
    /// <summary>Reorders saved parameters by identity, before Component reads them.</summary>
    internal static class Gh2SolverArchiveUpgrade
    {
        internal static IReader Prepare(IReader reader)
        {
            var parameters = reader.FindReader(new Name("Parameters"));
            var inputs = parameters?.FindReader(new Name("in"));
            int count = inputs?.TryRead(new Name("n"), 0) ?? 0;
            if (count == 5)
            {
                string[] names = Enumerable.Range(0, 5).Select(i => inputs.FindReader(new Name("i", i))
                    .FindReader(new Name("Nomen")).TryRead(new Name("Name"), "")).ToArray();
                if (names.SequenceEqual(new[] { "Reset", "Run", "Voxels", "Particles", "Solver Settings" })) return reader;
                if (!names.SequenceEqual(new[] { "Reset", "Voxels", "Particles", "Solver Settings", "Run" }))
                    throw new InvalidOperationException("Unknown five-input Solver GPU schema; refusing positional rewiring.");
                var reordered = CloneAs((Node)reader, reader.Name);
                var savedInputs = reordered.FindNode(new Name("Parameters")).FindNode(new Name("in"));
                Reorder(savedInputs, Enumerable.Range(0, 5).Select(i => savedInputs.FindNode(new Name("i", i))).ToArray(), new[] { 0, 4, 1, 2, 3 });
                return (IReader)reordered;
            }
            if (count != 8) return reader;
            if (reader is not IWriter writer)
                throw new InvalidOperationException("Cannot safely upgrade the old Solver GPU archive reader.");
            // Never mutate the caller's archive or another object's saved data.
            var copy = (Node)IO.ReadNodeFromStream(new MemoryStream(IO.WriteNodeToByteArray(writer, "Solver interface upgrade")), null);
            var p = copy.FindNode(new Name("Parameters"));
            var ins = p.FindNode(new Name("in"));
            var outs = p.FindNode(new Name("out"));
            var oldInputs = Enumerable.Range(0, 8).Select(i => ins.FindNode(new Name("i", i))).ToArray();
            var oldOutputs = Enumerable.Range(0, 4).Select(i => outs.FindNode(new Name("i", i))).ToArray();
            string[] expected = { "Voxel Field", "Particle Groups", "Run", "Step", "Reset", "Maximum Iterations", "Pause", "Solver Settings" };
            for (int i = 0; i < expected.Length; i++)
            {
                string savedName = ((IReader)oldInputs[i].FindNode(new Name("Nomen"))).TryRead(new Name("Name"), "");
                if (savedName != expected[i] && !(i == 1 && savedName == "Particle Group"))
                    throw new InvalidOperationException("Unknown eight-input Solver GPU schema; refusing positional rewiring.");
            }

            var issues = new List<string>();
            bool migrated = reader.TryRead(new Name("Gh1SolutionSemantics"), false);
            bool step = BooleanValue(oldInputs[3]);
            if (HasWires(oldInputs[3], "Inputs") || (step && !migrated))
                issues.Add(Connection(oldInputs[3], "Step", "Inputs"));
            if (HasWires(oldInputs[6], "Inputs") || BooleanValue(oldInputs[6]))
                issues.Add(Connection(oldInputs[6], "Pause", "Inputs"));
            if (HasWires(oldOutputs[2], "Outputs"))
                issues.Add(Connection(oldOutputs[2], "Iteration", "Outputs"));
            ((IWriter)copy).Boolean(new Name("Gh1ExternalSolutions"), migrated && step && !HasWires(oldInputs[3], "Inputs"));
            if (issues.Count > 0)
                ((IWriter)copy).String(new Name("InterfaceUpgradeIssue"), string.Join("; ", issues));

            // A real Solver Iterations component will receive this parameter after
            // document loading. Its original identity, values and Max wires survive.
            if (HasWires(oldInputs[5], "Inputs") || HasPersistentData(oldInputs[5]))
            {
                var maximum = oldInputs[5];
                ins.RemoveNode(maximum.Name);
                Rename(maximum, "Iterations");
                maximum.RemoveItem(new Name("UserName"));
                ((IWriter)maximum).String(new Name("UserName"), "iterations");
                copy.AddNode(CloneAs(maximum, new Name("LegacyMaximum")));
            }
            Rename(oldInputs[0], "Voxels"); Rename(oldInputs[1], "Particles");
            oldInputs[1].RemoveItem(new Name("Access"));
            ((IWriter)oldInputs[1]).Integer32(new Name("Access"), (int)Grasshopper2.Parameters.Access.Tree);
            Rename(oldOutputs[1], "Output Particles"); Rename(oldOutputs[0], "Output Voxels"); Rename(oldOutputs[3], "GPU Status");
            Reorder(ins, oldInputs, new[] { 4, 2, 0, 1, 7 });
            Reorder(outs, oldOutputs, new[] { 1, 0, 3 });
            return (IReader)copy;
        }

        static void Rename(Node port, string name)
        {
            var nomen = port.FindNode(new Name("Nomen"));
            nomen.RemoveItem(new Name("Name"));
            ((IWriter)nomen).String(new Name("Name"), name);
        }
        static void Reorder(Node parent, Node[] old, int[] order)
        {
            foreach (var node in parent.Nodes.ToArray()) parent.RemoveNode(node.Name);
            parent.RemoveItem(new Name("n"));
            ((IWriter)parent).Integer32(new Name("n"), order.Length);
            for (int i = 0; i < order.Length; i++)
            {
                parent.AddNode(CloneAs(old[order[i]], new Name("i", i)));
            }
        }
        static Node CloneAs(Node original, Name name)
        {
            var copy = Node.Create(name);
            foreach (var item in original.Items) copy.AddItem(item);
            foreach (var child in original.Nodes) copy.AddNode(CloneAs(child, child.Name));
            return copy;
        }
        static bool HasPersistentData(Node port) => port.FindNode(new Name("PersistentData"))?.Nodes.Any(n => n.Name.ToString().StartsWith("β")) == true;
        static bool BooleanValue(Node port)
        {
            var branch = port.FindNode(new Name("PersistentData"))?.FindNode(new Name("β", 0));
            return branch?.FindItem(new Name("ι"))?.RawData is bool[] values && values.Length > 0 && values[0];
        }
        static bool HasWires(Node port, string side) => ((IReader)port.FindNode(new Name(side))).TryRead(new Name("Ids"), Array.Empty<Guid>()).Length > 0;
        static string Connection(Node port, string label, string side)
        {
            var ids = ((IReader)port.FindNode(new Name(side))).TryRead(new Name("Ids"), Array.Empty<Guid>());
            return label + " port " + ((IReader)port).TryRead(new Name("id"), Guid.Empty) + " → " + string.Join(", ", ids) + ": review required";
        }
    }
}
