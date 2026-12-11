using Rhino.Geometry;

namespace Nuclei4
{
    /// <summary>Backend-neutral outcome from a GPU or CPU voxel-volume mesher.</summary>
    internal sealed class GpuVolumeMeshResult
    {
        public bool Success;
        public string Error;
        public Mesh Mesh;
        public int ActiveCellCount;
        public int TriangleCount;
        public double Milliseconds;
    }
}
