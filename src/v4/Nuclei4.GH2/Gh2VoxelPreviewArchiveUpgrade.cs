using System;
using System.IO;
using Grasshopper2.Parameters;
using GrasshopperIO;
using GrasshopperIO.DataBase;

namespace Nuclei4.GH2
{
    /// <summary>Read all selected Type values in one solve while preserving saved port identity and wires.</summary>
    internal static class Gh2VoxelPreviewArchiveUpgrade
    {
        internal static IReader Prepare(IReader reader)
        {
            var input = reader.FindReader(new Name("Parameters"))?.FindReader(new Name("in"))?
                .FindReader(new Name("i", 1));
            if (input == null) return reader;
            int access = input.TryRead(new Name("Access"), (int)Access.Item);
            if (access == (int)Access.Tree) return reader;
            if (access != (int)Access.Item && access != (int)Access.Twig)
                throw new InvalidOperationException("Unknown Voxel Preview Type access; refusing archive upgrade.");
            string name = input.FindReader(new Name("Nomen"))?.TryRead(new Name("Name"), "") ?? "";
            if (name != "Type")
                throw new InvalidOperationException("Unknown Voxel Preview Type port; refusing archive upgrade.");
            if (reader is not IWriter writer)
                throw new InvalidOperationException("Cannot upgrade the Voxel Preview archive reader.");

            var copy = (Node)IO.ReadNodeFromStream(
                new MemoryStream(IO.WriteNodeToByteArray(writer, "Voxel Preview Type access upgrade")), null);
            var port = copy.FindNode(new Name("Parameters")).FindNode(new Name("in"))
                .FindNode(new Name("i", 1));
            port.RemoveItem(new Name("Access"));
            ((IWriter)port).Integer32(new Name("Access"), (int)Access.Tree);
            return (IReader)copy;
        }
    }
}
