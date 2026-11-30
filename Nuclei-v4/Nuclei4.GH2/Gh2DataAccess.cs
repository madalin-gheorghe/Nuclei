using System;
using System.Collections.Generic;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Nuclei4;

namespace Nuclei4.GH2
{
    internal static class Gh2DataAccess
    {
        internal static VoxelField GetVoxelField(IDataAccess access, int inputIndex, double fallbackVoxelSize)
        {
            if (access == null) return null;
            access.GetItem(inputIndex, out object value);
            return TryResolveVoxelField(value, fallbackVoxelSize);
        }

        internal static VoxelField TryResolveVoxelField(object value, double fallbackVoxelSize)
            => VoxelFieldAccess.TryResolveShared(value, fallbackVoxelSize, out VoxelField field) ? field : null;

        internal static T[] GetTwigItems<T>(IDataAccess access, int inputIndex)
        {
            access.GetPears(inputIndex, out Pear<T>[] pears);
            if (pears == null || pears.Length == 0) return Array.Empty<T>();

            var items = new List<T>(pears.Length);
            foreach (Pear<T> pear in pears)
                if (pear != null) items.Add(pear.Item);
            return items.ToArray();
        }

        internal static T[] GetTreeItems<T>(ITree tree)
        {
            if (tree == null || tree.ItemCount == 0) return Array.Empty<T>();

            var items = new List<T>(tree.ItemCount);
            foreach (IPear pear in tree.NonNullPears)
                if (pear != null && pear.Item is T item) items.Add(item);
            return items.ToArray();
        }

        internal static T[] GetTreeItems<T>(IDataAccess access, int inputIndex)
        {
            access.GetITree(inputIndex, out ITree tree);
            return GetTreeItems<T>(tree);
        }

    }
}
