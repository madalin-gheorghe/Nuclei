using System;
using Grasshopper2.Components;
using Grasshopper2.Doc;
using Grasshopper2.Parameters;
using Grasshopper2.UI;
using GrasshopperIO;
using Nuclei4;
using Rhino.Geometry;

namespace Nuclei4.GH2
{
    [IoId("deb55383-1cb3-4b17-8d01-cc05d1b9c635")]
    public sealed class Gh2ExtractVoxelPositions : NucleiGh2Component
    {
        Point3d[] positions = Array.Empty<Point3d>();

        public Gh2ExtractVoxelPositions()
            : base(new Nomen("Extract Voxel Positions", "Extract Voxel Positions", "Nuclei", "Environment")) { }
        public Gh2ExtractVoxelPositions(IReader reader) : base(reader) { }

        protected override void AddInputs(InputAdder adder)
        {
            adder.AddGeneric("Voxels", "voxels", "Input voxel field.", Access.Item);
        }

        protected override void AddOutputs(OutputAdder adder)
        {
            adder.AddPoint("Voxel Positions", "voxelPosition", "Centers of active voxels.", Access.Twig);
        }

        protected override void Process(IDataAccess access)
        {
            VoxelField field = Gh2DataAccess.GetVoxelField(access, 0, Globals.voxelSize);
            if (field == null) return;

            VoxelGridData data = field.Data;
            if (positions.Length != data.ActiveCount) positions = new Point3d[data.ActiveCount];
            for (int ordinal = 0; ordinal < positions.Length; ordinal++)
                positions[ordinal] = data.CenterPoint(data.ActiveFlatIndexAt(ordinal));
            access.SetTwig(0, positions, null, null);
        }
    }

    [IoId("f02270d9-89f0-4465-93ac-750061478aed")]
    public sealed class Gh2ExtractVoxelBoundingBox : NucleiGh2Component
    {
        public Gh2ExtractVoxelBoundingBox()
            : base(new Nomen("Extract Voxel Bounding Box", "Extract Voxel Bounding Box", "Nuclei", "Environment")) { }
        public Gh2ExtractVoxelBoundingBox(IReader reader) : base(reader) { }

        protected override void AddInputs(InputAdder adder)
        {
            adder.AddGeneric("Voxels", "voxels", "Input voxel field.", Access.Item);
        }

        protected override void AddOutputs(OutputAdder adder)
        {
            adder.AddBox("Voxel Box", "BBox", "Voxel design-space bounding box.", Access.Item);
        }

        protected override void Process(IDataAccess access)
        {
            VoxelField field = Gh2DataAccess.GetVoxelField(access, 0, Globals.voxelSize);
            if (field == null) return;

            Box bounds = new Box(
                Plane.WorldXY,
                new Interval(0, field.ResX * field.VoxelSize),
                new Interval(0, field.ResY * field.VoxelSize),
                new Interval(0, field.ResZ * field.VoxelSize));
            access.SetItem(0, bounds);
        }
    }
}
