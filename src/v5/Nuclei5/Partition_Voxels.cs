using System;
using System.Collections.Generic;
using System.Drawing;
using Grasshopper;
using Grasshopper.Kernel;
using Rhino.Display;
using Rhino.Geometry;

namespace Nuclei5
{
    public sealed class Partition_Voxels : GH_Component
    {
        internal Line[] ForegroundLines { get; private set; } = Array.Empty<Line>();
        public Partition_Voxels() : base("Partition Voxels", "Partition", "Independent periodic voxel domains; global maps are unchanged. Planar boundaries preview above particles and voxel fields.", "Nuclei5", " Environment") { }
        public override Guid ComponentGuid => new Guid("0d5c3c44-c634-49c3-b9ba-f16015e32813");
        protected override Bitmap Icon => null;
        protected override void RegisterInputParams(GH_InputParamManager p)
        {
            p.AddGenericParameter("Voxels", "V", "Global voxel field", GH_ParamAccess.item);
            foreach (var axis in new[] { "X", "Y", "Z" }) p.AddIntegerParameter(axis, axis, "Division count", GH_ParamAccess.item, 1);
        }
        protected override void RegisterOutputParams(GH_OutputParamManager p)
        {
            p.AddGenericParameter("Voxels", "V", "Partitioned voxel field", GH_ParamAccess.item);
            p.AddGeometryParameter("Boundaries", "B", "Domain bounds", GH_ParamAccess.list);
            p.AddPointParameter("Centers", "C", "Domain centers", GH_ParamAccess.list);
            p.AddIntegerParameter("IDs", "I", "Domain IDs", GH_ParamAccess.list);
        }
        protected override void BeforeSolveInstance()
        {
            ForegroundLines = Array.Empty<Line>();
            PartitionBoundaryConduit.Unregister(this);
            Message = string.Empty;
            base.BeforeSolveInstance();
        }
        protected override void SolveInstance(IGH_DataAccess da)
        {
            if (!VoxelFieldAccess.TryGet(da, 0, Globals.voxelSize, out var v)) return;
            int x = 1, y = 1, z = 1; da.GetData(1, ref x); da.GetData(2, ref y); da.GetData(3, ref z);
            try
            {
                var d = v.Data.WithPartitions(x, y, z); da.SetData(0, v.WithData(d));
                Message = x == 1 && y == 1 && z == 1 ? "1 domain" : "Periodic wrap";
                double sx = v.ResX / (double)x * v.VoxelSize, sy = v.ResY / (double)y * v.VoxelSize, sz = v.ResZ / (double)z * v.VoxelSize;
                if (v.ResZ == 1)
                {
                    // Each divider is emitted once; no duplicate coincident rectangle edges.
                    ForegroundLines = BuildPlanarLines(x, y, sx, sy);
                    PartitionBoundaryConduit.Register(this);
                }
                bool b = Params.Output[1].Recipients.Count > 0, c = Params.Output[2].Recipients.Count > 0, i = Params.Output[3].Recipients.Count > 0;
                if (!b && !c && !i) return;
                var bounds = new List<GeometryBase>(); var centers = new List<Point3d>(); var ids = new List<int>();
                for (int dz = 0; dz < z; dz++) for (int dy = 0; dy < y; dy++) for (int dx = 0; dx < x; dx++)
                {
                    var min = new Point3d(dx * sx, dy * sy, dz * sz); var max = new Point3d(min.X + sx, min.Y + sy, min.Z + sz);
                    if (b) { if (v.ResZ == 1) bounds.Add(new Rectangle3d(Plane.WorldXY, new Point3d(min.X, min.Y, 0), new Point3d(max.X, max.Y, 0)).ToNurbsCurve()); else bounds.Add(new Box(new BoundingBox(min, max)).ToBrep()); }
                    if (c) centers.Add(new Point3d((min.X + max.X) / 2, (min.Y + max.Y) / 2, v.ResZ == 1 ? 0 : (min.Z + max.Z) / 2));
                    if (i) ids.Add(dx + x * (dy + y * dz));
                }
                if (b) da.SetDataList(1, bounds); if (c) da.SetDataList(2, centers); if (i) da.SetDataList(3, ids);
            }
            catch (ArgumentException e) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, e.Message); }
            catch (OverflowException) { AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Partition count overflow."); }
        }
        internal static Line[] BuildPlanarLines(int x, int y, double sx, double sy)
        {
            var lines = new List<Line>(checked(x + y + 2));
            for (int dx = 0; dx <= x; dx++) lines.Add(new Line(dx * sx, 0, 0, dx * sx, y * sy, 0));
            for (int dy = 0; dy <= y; dy++) lines.Add(new Line(0, dy * sy, 0, x * sx, dy * sy, 0));
            return lines.ToArray();
        }
        public override bool IsPreviewCapable => true;
        public override void DrawViewportWires(IGH_PreviewArgs args)
        {
            // Planar dividers are drawn once in foreground, not behind the density composite.
            if (ForegroundLines.Length == 0) base.DrawViewportWires(args);
        }
        public override void RemovedFromDocument(GH_Document document)
        {
            PartitionBoundaryConduit.Unregister(this);
            base.RemovedFromDocument(document);
        }
    }

    internal sealed class PartitionBoundaryConduit : DisplayConduit
    {
        static readonly PartitionBoundaryConduit instance = new PartitionBoundaryConduit();
        readonly Dictionary<Guid, Partition_Voxels> previews = new Dictionary<Guid, Partition_Voxels>();
        internal static void Register(Partition_Voxels component)
        {
            instance.previews[component.InstanceGuid] = component;
            instance.Enabled = true;
        }
        internal static void Unregister(Partition_Voxels component)
        {
            instance.previews.Remove(component.InstanceGuid);
            instance.Enabled = instance.previews.Count > 0;
        }
        protected override void DrawForeground(DrawEventArgs e)
        {
            var doc = Instances.ActiveCanvas?.Document;
            if (doc == null || !doc.Enabled || doc.PreviewMode == GH_PreviewMode.Disabled) return;
            foreach (var component in previews.Values)
            {
                if (component.Hidden || component.Locked || !ReferenceEquals(component.OnPingDocument(), doc)) continue;
                var lines = component.ForegroundLines;
                if (lines.Length == 0) continue;
                e.Display.PushDepthTesting(false);
                try
                {
                    // Subtle light outline keeps thin dark lines readable over either preview.
                    e.Display.DrawLines(lines, Color.White, 3);
                    e.Display.DrawLines(lines, Color.Black, 1);
                }
                finally { e.Display.PopDepthTesting(); }
            }
        }
    }
}


