using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Grasshopper2.Components;
using Grasshopper2.Parameters;
using Grasshopper2.UI;
using GrasshopperIO;
using Nuclei5;
using Rhino.Geometry;

namespace Nuclei5.GH2
{
    /// <summary>Authors the V4 vector field and frequency map on a voxel field.</summary>
    [IoId("b7f23ad2-b578-c28a-ed0f-d706fac19610")]
    public sealed class Gh2DefineVoxelVectors : NucleiGh2Component
    {
        public Gh2DefineVoxelVectors()
            : base(new Nomen("Define Voxel Vectors", "Define Voxel Vectors", "N5", "Environment")) { }
        public Gh2DefineVoxelVectors(IReader reader) : base(reader) { }

        protected override void AddInputs(InputAdder adder)
        {
            adder.AddGeneric("Voxels", "voxels", "Connects to Voxel Constructor.", Access.Item);
            var vectors = adder.AddVector("Voxel Vector", "vector", "Vector assigned to voxels.", Access.Twig, Requirement.MustExist);
            vectors.Modifiers = vectors.Modifiers.WithFlatten();
            var frequencies = adder.AddInteger("Frequency", "frequency", "Smaller values increase the vector field impact on simulation.", Gh2Input.Integer(1), Access.Twig, Requirement.MustExist);
            frequencies.Modifiers = frequencies.Modifiers.WithFlatten();
        }

        protected override void AddOutputs(OutputAdder adder)
        {
            adder.AddGeneric("Output Voxels", "voxels", "Voxel field with authored vectors.", Access.Item);
        }

        protected override void Process(IDataAccess access)
        {
            VoxelField field = Gh2DataAccess.GetVoxelField(access, 0, Globals.voxelSize);
            Vector3d[] vectors = Gh2DataAccess.GetTwigItems<Vector3d>(access, 1);
            int[] frequencies = Gh2DataAccess.GetTwigItems<int>(access, 2);
            if (field == null)
            {
                access.AddWarning("A valid voxel field is required.", "Connect a Voxel Field to the Voxels input.");
                return;
            }

            var vectorList = new List<Vector3d>(vectors ?? Array.Empty<Vector3d>());
            var frequencyList = new List<int>(frequencies ?? Array.Empty<int>());
            VoxelField output = field.WithData(field.Data.WithVectorValues(vectorList, frequencyList));
            access.SetItem(0, output);
        }
    }

    /// <summary>Extracts vectors from active voxels in V4 flat-index order.</summary>
    [IoId("9aaa15a4-b763-64ab-3d8c-b8f505771c94")]
    public sealed class Gh2ExtractVoxelVectors : NucleiGh2Component
    {
        public Gh2ExtractVoxelVectors()
            : base(new Nomen("Extract Voxel Vector", "Extract Voxel Vector", "N5", "Environment")) { }
        public Gh2ExtractVoxelVectors(IReader reader) : base(reader) { }

        protected override void AddInputs(InputAdder adder)
        {
            adder.AddGeneric("Voxels", "voxels", "Connects to Voxel Constructor.", Access.Item);
        }

        protected override void AddOutputs(OutputAdder adder)
        {
            adder.AddVector("Voxel Vectors", "voxelVector", "Vectors for active voxels in V4 order.", Access.Twig);
        }

        protected override void Process(IDataAccess access)
        {
            VoxelField field = Gh2DataAccess.GetVoxelField(access, 0, Globals.voxelSize);
            if (field == null) return;

            VoxelGridData data = field.Data;
            var vectors = new Vector3d[data.ActiveCount];
            for (int i = 0; i < vectors.Length; i++)
                vectors[i] = data.GetVectorValue(data.ActiveFlatIndexAt(i));
            access.SetTwig(0, vectors, null, null);
        }
    }

    /// <summary>Blends active V4 voxel vectors with their active neighbors.</summary>
    [IoId("59186bda-efa5-5de4-c7f8-6caf7a85f628")]
    public sealed class Gh2VoxelVectorsBlend : NucleiGh2Component
    {
        public Gh2VoxelVectorsBlend()
            : base(new Nomen("Voxel Vectors Blend", "Voxel Vectors Blend", "N5", "Environment")) { }
        public Gh2VoxelVectorsBlend(IReader reader) : base(reader) { }

        protected override void AddInputs(InputAdder adder)
        {
            adder.AddGeneric("Voxels", "voxels", "Input voxel field.", Access.Item);
            adder.AddNumber("Blend Strength", "blendStrength", "Strength of blend.", Gh2Input.Number(0.25), Access.Item, Requirement.MayBeMissing);
            adder.AddInteger("Blend Range", "range", "Range of neighboring vectors to blend.", Gh2Input.Integer(1), Access.Item, Requirement.MayBeMissing);
            adder.AddInteger("Blend Iterations", "iterations", "Number of blend iterations.", Gh2Input.Integer(1), Access.Item, Requirement.MayBeMissing);
            var wrap = adder.AddBoolean("Wrap Blend", "wrap", "Wrap blend at field boundaries.", Access.Item, Requirement.MayBeMissing);
            wrap.Set(new[] { false });
        }

        protected override void AddOutputs(OutputAdder adder)
        {
            adder.AddGeneric("Output Voxels", "voxels", "Voxel field with blended vectors.", Access.Item);
        }

        protected override void Process(IDataAccess access)
        {
            VoxelField field = Gh2DataAccess.GetVoxelField(access, 0, Globals.voxelSize);
            access.GetItem(1, out double strength);
            access.GetItem(2, out int range);
            access.GetItem(3, out int iterations);
            access.GetItem(4, out bool wrap);
            if (field == null) return;
            access.SetItem(0, field.WithData(Blend(field.Data, strength, range, iterations, wrap)));
        }

        internal static VoxelGridData Blend(VoxelGridData data, double blendDiffuse, int blendRange, int blendIterations, bool wrapBlend)
        {
            if (data.ActiveCount == 0)
                data = VoxelGridData.CreateFullDomain(data.ResX, data.ResY, data.ResZ, data.VoxelSize);

            float[] current = data.VectorData != null ? Copy(data.VectorData) : new float[checked(data.Count * 3)];
            float[] next = new float[checked(data.Count * 3)];
            bool planarXY = data.ResZ == 1;
            bool planarXZ = data.ResY == 1 && data.ResZ != 1;
            bool planarYZ = data.ResX == 1 && data.ResY != 1 && data.ResZ != 1;

            for (int iteration = 0; iteration < blendIterations; iteration++)
            {
                float[] source = current;
                float[] destination = next;
                Parallel.For(0, data.ActiveCount, ordinal =>
                {
                    int flatIndex = data.ActiveFlatIndexAt(ordinal);
                    data.CoordinatesFromFlatIndex(flatIndex, out int x, out int y, out int z);
                    Vector3d neighbourSum = Vector3d.Zero;
                    for (int u = -blendRange; u <= blendRange; u++)
                    for (int v = -blendRange; v <= blendRange; v++)
                    for (int w = -blendRange; w <= blendRange; w++)
                    {
                        int nx = x + u;
                        int ny = y + v;
                        int nz = z + w;
                        if (wrapBlend)
                        {
                            if (nx < 0) nx += data.ResX;
                            if (nx >= data.ResX) nx -= data.ResX;
                            if (ny < 0) ny += data.ResY;
                            if (ny >= data.ResY) ny -= data.ResY;
                            if (nz < 0) nz += data.ResZ;
                            if (nz >= data.ResZ) nz -= data.ResZ;
                        }
                        if (nx < 0 || nx >= data.ResX || ny < 0 || ny >= data.ResY || nz < 0 || nz >= data.ResZ)
                            continue;

                        int neighbourIndex = data.FlatIndex(nx, ny, nz);
                        if (!data.IsActive(neighbourIndex)) continue;
                        Vector3d neighbour = ReadVector(source, neighbourIndex);
                        neighbour.Unitize();
                        neighbourSum += neighbour;
                    }

                    neighbourSum.Unitize();
                    Vector3d currentVector = ReadVector(source, flatIndex);
                    currentVector.Unitize();
                    Vector3d result = (1.0 - blendDiffuse) * currentVector + blendDiffuse * neighbourSum;
                    result.Unitize();
                    if (planarXY) result = new Vector3d(result.X, result.Y, 0);
                    else if (planarXZ) result = new Vector3d(result.X, 0, result.Z);
                    else if (planarYZ) result = new Vector3d(0, result.Y, result.Z);
                    result.Unitize();
                    int offset = flatIndex * 3;
                    destination[offset] = (float)result.X;
                    destination[offset + 1] = (float)result.Y;
                    destination[offset + 2] = (float)result.Z;
                });

                float[] swap = current;
                current = next;
                next = swap;
            }
            return data.WithPackedVectorMapValues(current);
        }

        static float[] Copy(float[] source)
        {
            float[] result = new float[source.Length];
            Array.Copy(source, result, source.Length);
            return result;
        }

        static Vector3d ReadVector(float[] source, int flatIndex)
        {
            int offset = flatIndex * 3;
            return new Vector3d(source[offset], source[offset + 1], source[offset + 2]);
        }
    }

    /// <summary>Formats the V4 discrete-vector solver setting.</summary>
    [IoId("86b0ef45-4dec-a1c0-08ea-ce430283e93e")]
    public sealed class Gh2DefineDiscreteVectors : NucleiGh2Component
    {
        public Gh2DefineDiscreteVectors()
            : base(new Nomen("Define Discrete Vectors", "Define Discrete Vectors", "N5", "Environment")) { }
        public Gh2DefineDiscreteVectors(IReader reader) : base(reader) { }

        protected override void AddInputs(InputAdder adder)
        {
            var vectors = adder.AddVector("Voxel Discrete Vectors", "discreteVectors", "Vectors used by discrete vector settings.", Access.Twig, Requirement.MustExist);
            vectors.Modifiers = vectors.Modifiers.WithFlatten();
        }

        protected override void AddOutputs(OutputAdder adder)
        {
            adder.AddText("Discrete Vector Settings", "discreteSettings", "Settings string for discrete vectors.", Access.Twig);
        }

        protected override void Process(IDataAccess access)
        {
            Vector3d[] vectors = Gh2DataAccess.GetTwigItems<Vector3d>(access, 0);
            access.SetTwig(0, new[] { Format(vectors) }, null, null);
        }

        internal static string Format(Vector3d[] vectors)
        {
            string settings = "DiscreteVectors";
            if (vectors != null)
            {
                foreach (Vector3d vectorValue in vectors)
                {
                    Vector3d vector = vectorValue;
                    vector.Unitize();
                    settings += " " + vector.X.ToString() + "," + vector.Y.ToString() + "," + vector.Z.ToString();
                }
            }
            return settings;
        }
    }
}
