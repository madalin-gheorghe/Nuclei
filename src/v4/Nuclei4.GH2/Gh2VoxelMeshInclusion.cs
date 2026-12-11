using System;
using System.Collections.Generic;
using System.Linq;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Grasshopper2.Parameters;
using Grasshopper2.UI;
using GrasshopperIO;
using Nuclei4;
using Rhino.Geometry;

namespace Nuclei4.GH2
{
    /// <summary>Selects active voxel cells whose centers lie inside input meshes.</summary>
    [IoId("74684ab4-cbf5-4cc1-a75a-4253eb83599b")]
    public sealed class Gh2VoxelMeshInclusion : NucleiGh2Component
    {
        public Gh2VoxelMeshInclusion()
            : base(new Nomen("Voxel Inclusion in Mesh", "Voxel Inclusion in Mesh", "Nuclei", "Environment")) { }
        public Gh2VoxelMeshInclusion(IReader reader) : base(reader) { }

        protected override void AddInputs(InputAdder adder)
        {
            adder.AddGeneric("Voxels", "voxels", "Input voxel field.", Access.Item);
            var meshes = adder.AddMesh("Inclusion Meshes", "inclusionMeshes", "Flattened meshes used for point-in-mesh tests.", Access.Twig, Requirement.MustExist);
            meshes.Modifiers = meshes.Modifiers.WithFlatten();
            var invertSelection = adder.AddBoolean("Invert Voxel Selection", "invertSelection", "Invert the selected voxel mask.", Access.Item, Requirement.MayBeMissing);
            invertSelection.Set(new[] { false });
        }

        protected override void AddOutputs(OutputAdder adder)
        {
            adder.AddGeneric("Output Voxels", "voxels", "Voxel field selected by mesh inclusion.", Access.Item);
            adder.AddPoint("Output Voxel Positions", "voxelPosition", "Selected voxel centers grouped by first containing mesh.", Access.Tree);
            adder.AddInteger("Output Voxel Indices", "voxelIndex", "Selected output ordinals, grouped by mesh.", Access.Tree);
        }

        protected override void Process(IDataAccess access)
        {
            VoxelField field = Gh2DataAccess.GetVoxelField(access, 0, Globals.voxelSize);
            Mesh[] inputMeshes = Gh2DataAccess.GetTwigItems<Mesh>(access, 1);
            access.GetItem(2, out bool invert);
            if (field == null)
            {
                access.AddWarning("A valid voxel field is required.", "Connect a Voxel Field to the Voxels input.");
                return;
            }

            VoxelGridData data = field.Data;
            bool positionsDemanded = Parameters.Outputs.ElementAt(1).Outputs.Count > 0;
            bool indicesDemanded = Parameters.Outputs.ElementAt(2).Outputs.Count > 0;
            Mesh[] meshes = inputMeshes;
            var bounds = new BoundingBox[meshes.Length];
            for (int meshIndex = 0; meshIndex < meshes.Length; meshIndex++)
            {
                bounds[meshIndex] = meshes[meshIndex]?.GetBoundingBox(true) ?? BoundingBox.Unset;
                if (bounds[meshIndex].IsValid) bounds[meshIndex].Inflate(data.VoxelSize / 2);
            }

            int[] owners = (positionsDemanded || indicesDemanded) && !invert
                ? new int[data.ActiveCount]
                : null;
            var selected = new VoxelSelectionBuilder(data.Count);
            for (int ordinal = 0; ordinal < data.ActiveCount; ordinal++)
            {
                int flatIndex = data.ActiveFlatIndexAt(ordinal);
                Point3d center = data.CenterPoint(flatIndex);
                int owner = -1;
                for (int meshIndex = 0; meshIndex < meshes.Length; meshIndex++)
                {
                    Mesh mesh = meshes[meshIndex];
                    if (mesh != null
                        && (!bounds[meshIndex].IsValid || bounds[meshIndex].Contains(center))
                        && mesh.IsPointInside(center, data.VoxelSize * 1e-6, true))
                    {
                        owner = meshIndex;
                        break;
                    }
                }
                if (owners != null) owners[ordinal] = owner;
                if ((owner >= 0) != invert) selected.Set(flatIndex);
            }

            VoxelField output = field.WithData(selected.ApplyTo(data));
            access.SetItem(0, output);
            if (!positionsDemanded && !indicesDemanded) return;

            int branchCount = invert ? 1 : meshes.Length;
            var positions = positionsDemanded
                ? Gh2VoxelAttractorPoint.CreateBranches<Point3d>(branchCount)
                : null;
            var indices = indicesDemanded
                ? Gh2VoxelAttractorPoint.CreateBranches<int>(branchCount)
                : null;
            VoxelGridData result = output.Data;
            for (int ordinal = 0; ordinal < result.ActiveCount; ordinal++)
            {
                int flatIndex = result.ActiveFlatIndexAt(ordinal);
                int owner = invert ? 0 : owners[data.ActiveOrdinalFromFlatIndex(flatIndex)];
                if (owner < 0 || owner >= branchCount) continue;
                if (positionsDemanded) positions[owner].Add(result.CenterPoint(flatIndex));
                if (indicesDemanded) indices[owner].Add(ordinal);
            }
            if (positionsDemanded)
                access.SetTree(1, positions.Any(branch => branch.Count > 0)
                    ? Gh2VoxelAttractorPoint.BuildTree(positions)
                    : Garden.TreeEmpty<Point3d>());
            if (indicesDemanded)
                access.SetTree(2, indices.Any(branch => branch.Count > 0)
                    ? Gh2VoxelAttractorPoint.BuildTree(indices)
                    : Garden.TreeEmpty<int>());
        }
    }
}

