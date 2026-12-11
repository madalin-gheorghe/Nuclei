using System;
using System.Drawing;
using Rhino.Display;
using Rhino.Geometry;

namespace Nuclei4
{
    // Static authored obstacles can be displayed over a live GPU field without
    // synchronizing density or pheromones back to the CPU.
    internal sealed class VoxelObstaclePreview : IDisposable
    {
        const int MaximumSurfaceFaces = 300000;
        static readonly Color ObstacleColor = Color.FromArgb(29, 19, 53);

        Mesh planarMesh;
        DisplayMaterial planarMaterial;
        Mesh volumeMesh;
        DisplayMaterial volumeMaterial;

        internal VoxelObstaclePreview(VoxelGridData data, double planarOffset)
        {
            if (data == null || data.ActiveCount == 0 || !data.MayContainBlockedMaxDensity()) return;

            try
            {
                if (data.ResZ == 1 || data.ResY == 1 || data.ResX == 1)
                    BuildPlanar(data, planarOffset);
                else
                    BuildVolumeSurface(data);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal void Draw(DisplayPipeline display)
        {
            if (display == null) return;
            if (planarMesh != null && planarMesh.Faces.Count > 0)
                display.DrawMeshShaded(planarMesh, planarMaterial);
            if (volumeMesh != null && volumeMesh.Faces.Count > 0)
                display.DrawMeshShaded(volumeMesh, volumeMaterial);
        }

        void BuildPlanar(VoxelGridData data, double offset)
        {
            bool xy = data.ResZ == 1;
            bool xz = !xy && data.ResY == 1;
            int width = xy || xz ? data.ResX : data.ResY;
            int height = xy ? data.ResY : data.ResZ;
            planarMesh = new Mesh();

            for (int v = 0; v < height; v++)
            {
                int runStart = -1;
                for (int u = 0; u <= width; u++)
                {
                    int flatIndex = u == width ? -1 : xy ? data.FlatIndex(u, v, 0)
                        : xz ? data.FlatIndex(u, 0, v) : data.FlatIndex(0, u, v);
                    bool blocked = flatIndex >= 0 && data.IsActive(flatIndex)
                        && VoxelOccupancy.IsBlockedMaxDensity(data.MaximumDensity.Get(flatIndex));
                    if (blocked)
                    {
                        if (runStart < 0) runStart = u;
                        continue;
                    }
                    if (runStart < 0) continue;

                    // Merge adjacent blocked voxels within each row. Only obstacle
                    // faces are emitted, so empty cells cannot cover the live field.
                    int start = planarMesh.Vertices.Count;
                    planarMesh.Vertices.Add(PlanarPoint(runStart, v, data.VoxelSize, offset, xy, xz));
                    planarMesh.Vertices.Add(PlanarPoint(u, v, data.VoxelSize, offset, xy, xz));
                    planarMesh.Vertices.Add(PlanarPoint(u, v + 1, data.VoxelSize, offset, xy, xz));
                    planarMesh.Vertices.Add(PlanarPoint(runStart, v + 1, data.VoxelSize, offset, xy, xz));
                    planarMesh.Faces.AddFace(start, start + 1, start + 2, start + 3);
                    runStart = -1;
                }
            }

            if (planarMesh.Faces.Count == 0) return;
            planarMesh.Normals.ComputeNormals();
            using (var material = new Rhino.DocObjects.Material())
            {
                material.DiffuseColor = ObstacleColor;
                material.DisableLighting = true;
                planarMaterial = new DisplayMaterial(material);
            }
            planarMaterial.IsTwoSided = true;
            planarMaterial.BackDiffuse = ObstacleColor;
        }

        static Point3d PlanarPoint(int u, int v, double size, double offset, bool xy, bool xz)
        {
            if (xy) return new Point3d(u * size, v * size, offset);
            if (xz) return new Point3d(u * size, offset, v * size);
            return new Point3d(offset, u * size, v * size);
        }

        void BuildVolumeSurface(VoxelGridData data)
        {
            volumeMesh = new Mesh();
            double half = data.VoxelSize * 0.5;
            for (int ordinal = 0; ordinal < data.ActiveCount; ordinal++)
            {
                int flatIndex = data.ActiveFlatIndexAt(ordinal);
                if (!VoxelOccupancy.IsBlockedMaxDensity(data.MaximumDensity.Get(flatIndex))) continue;
                Point3d c = data.CenterPoint(flatIndex);
                int voxelX = flatIndex / (data.ResY * data.ResZ);
                int voxelY = (flatIndex / data.ResZ) % data.ResY;
                int voxelZ = flatIndex % data.ResZ;
                for (int axis = 0; axis < 3; axis++)
                    for (int side = -1; side <= 1; side += 2)
                    {
                        if (volumeMesh.Faces.Count >= MaximumSurfaceFaces) break;
                        int x = voxelX + (axis == 0 ? side : 0);
                        int y = voxelY + (axis == 1 ? side : 0);
                        int z = voxelZ + (axis == 2 ? side : 0);
                        if (x >= 0 && x < data.ResX && y >= 0 && y < data.ResY && z >= 0 && z < data.ResZ)
                        {
                            int adjacent = data.FlatIndex(x, y, z);
                            if (data.IsActive(adjacent) && VoxelOccupancy.IsBlockedMaxDensity(data.MaximumDensity.Get(adjacent))) continue;
                        }
                        AddFace(volumeMesh, c, half, axis, side);
                    }
            }
            if (volumeMesh.Faces.Count == 0) return;
            volumeMesh.Normals.ComputeNormals();
            volumeMaterial = new DisplayMaterial(ObstacleColor);
            volumeMaterial.IsTwoSided = true;
        }

        static void AddFace(Mesh mesh, Point3d c, double h, int axis, int side)
        {
            int start = mesh.Vertices.Count;
            for (int i = 0; i < 4; i++)
            {
                double a = (i == 0 || i == 3) ? -h : h;
                double b = i < 2 ? -h : h;
                if (axis == 0) mesh.Vertices.Add(c.X + side * h, c.Y + a, c.Z + b);
                else if (axis == 1) mesh.Vertices.Add(c.X + a, c.Y + side * h, c.Z + b);
                else mesh.Vertices.Add(c.X + a, c.Y + b, c.Z + side * h);
            }
            if ((axis == 1) == (side < 0)) mesh.Faces.AddFace(start, start + 1, start + 2, start + 3);
            else mesh.Faces.AddFace(start + 3, start + 2, start + 1, start);
        }

        public void Dispose()
        {
            planarMesh?.Dispose();
            planarMesh = null;
            planarMaterial?.Dispose();
            planarMaterial = null;
            volumeMesh?.Dispose();
            volumeMesh = null;
            volumeMaterial?.Dispose();
            volumeMaterial = null;
        }
    }
}
