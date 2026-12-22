using System.Runtime.InteropServices;
using System.Text;
using System.Security.Cryptography;

using SharpGen.Runtime;
using Vortice.D3DCompiler;
using Vortice.Direct3D;

if (args.Length != 3 && args.Length != 4)
{
    Console.Error.WriteLine("Usage: Nuclei.ShaderCompiler <GpuFullSlimeSolverEngine.cs> <GpuDensityFieldD3DRenderer.cs> <output-directory> [GpuRdSession.hlsl]");
    return 2;
}

string solverSourcePath = Path.GetFullPath(args[0]);
string rendererSourcePath = Path.GetFullPath(args[1]);
string outputDirectory = Path.GetFullPath(args[2]);
string solverShaderSource = ExtractVerbatimString(solverSourcePath, "FullSolverShaderSource");
string[] entryPoints =
{
    "ApplyBoundaryModeTransition",
    "ClaimParticleOwners",
    "CullParticleOwnerConflicts",
    "MoveParticlesAndDeposit",
    "MoveAntParticlesAndDeposit",
    "MoveSlimeParticlesAndDeposit",
    "ApplyDeposits",
    "AddSlimeDensityToRemainingFood",
    "RemapAntBaseToSlimeSpeed",
    "ProjectFoodSources",
    "ClearParticleCounts",
    "CountParticles",
    "AdvanceParticleAges",
    "SeedNeighbourCounts",
    "SumNeighbourAxis",
    "ApplyParticleDeath",
    "ApplyParticleDivision",
    "DiffuseAxis",
    "DiffuseAxisPlanarTiled",
    "DiffuseAxisXTiled",
    "DiffuseAxisYTiled",
    "DiffuseAxisZTiled",
    "DiffuseAntPairAxis",
    "DiffuseAntPairAxisPlanarTiled",
    "DiffuseAntPairAxisXTiled",
    "DiffuseAntPairAxisYTiled",
    "DiffuseAntPairAxisZTiled",
    "ApplyAntPairDecay",
    "ApplyDecay",
    "BuildDensityPreview",
    "BuildCombinedDensityPreview",
    "BuildDensityPreviewVolumeTiled",
    "BuildCombinedDensityPreviewVolumeTiled",
    "BuildDensityGradientPreview",
    "BuildParticlePreview",
    "BuildParticleTrailPreview",
    "SmoothVolumeForMesh",
    "ClassifyVolumeCells",
    "EmitVolumeTriangles"
};

Directory.CreateDirectory(outputDirectory);
foreach (string entryPoint in entryPoints)
{
    CompileToFile(solverShaderSource, entryPoint, "cs_5_0", Path.Combine(outputDirectory, entryPoint + ".cso"));
}

int rdShaderCount = 0;
if (args.Length == 4)
{
    string rdSource = File.ReadAllText(args[3]);
    string[] rdEntryPoints = { "GrayScottStep", "GatherRdCells", "BuildRdPreview" };
    foreach (string entryPoint in rdEntryPoints)
        CompileToFile(rdSource, entryPoint, "cs_5_0", Path.Combine(outputDirectory, entryPoint + ".cso"));
    string spatialPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[3]))!, "RdSpatialStep.hlsl");
    CompileToFile(rdSource + "\n" + File.ReadAllText(spatialPath), "GrayScottSpatialStep", "cs_5_0",
        Path.Combine(outputDirectory, "GrayScottSpatialStep.cso"));
    string motionSource = File.ReadAllText(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[3]))!, "ParticleMotion.hlsl"));
    string[] motionEntries = { "SnapshotParticleMotion", "BinParticleMotion", "ResolveParticleMotion" };
    foreach (string entryPoint in motionEntries)
        CompileToFile(motionSource, entryPoint, "cs_5_0", Path.Combine(outputDirectory, entryPoint + ".cso"));
    rdShaderCount = rdEntryPoints.Length + 1 + motionEntries.Length;
}

string rendererShaderSource = ExtractVerbatimString(rendererSourcePath, "ShaderSource");
CompileToFile(rendererShaderSource, "VSMain", "vs_4_0", Path.Combine(outputDirectory, "DensityPreviewVS.cso"));
CompileToFile(rendererShaderSource, "PSMain", "ps_5_0", Path.Combine(outputDirectory, "DensityPreviewPS.cso"));
CompileToFile("#define NUCLEI_HIGH_VOLUME_V2\n" + rendererShaderSource,
    "PSMain", "ps_5_0", Path.Combine(outputDirectory, "DensityPreviewHighVolumeV2.cso"));
CompileToFile("#define NUCLEI_VOLUME_REFERENCE\n" + rendererShaderSource,
    "PSReference", "ps_5_0", Path.Combine(outputDirectory, "DensityPreviewReference.cso"));
CompileToFile("#define NUCLEI_VOLUME_REFERENCE\n#define NUCLEI_VOLUME_FLAT\n" + rendererShaderSource,
    "PSReference", "ps_5_0", Path.Combine(outputDirectory, "DensityPreviewFlat.cso"));
CompileToFile("#define NUCLEI_VOLUME_CELL_OCCUPANCY\n" + rendererShaderSource,
    "CSBuildCellOccupancy", "cs_5_0", Path.Combine(outputDirectory, "DensityPreviewCellOccupancy.cso"));
CompileToFile("#define NUCLEI_VOLUME_HIERARCHY\n" + rendererShaderSource,
    "CSBuildCellHierarchy", "cs_5_0", Path.Combine(outputDirectory, "DensityPreviewHierarchy.cso"));
string distanceShaderSource = "#define NUCLEI_VOLUME_DISTANCE\n" + rendererShaderSource;
CompileToFile(distanceShaderSource, "CSInitializeCellDistance", "cs_5_0", Path.Combine(outputDirectory, "DensityPreviewDistanceInit.cso"));
CompileToFile(distanceShaderSource, "CSPropagateCellDistance", "cs_5_0", Path.Combine(outputDirectory, "DensityPreviewDistancePass.cso"));
string adaptiveShaderSource = "#define NUCLEI_VOLUME_REFERENCE\n#define NUCLEI_VOLUME_FLAT\n#define NUCLEI_VOLUME_ADAPTIVE\n" + rendererShaderSource;
CompileToFile(adaptiveShaderSource, "PSAdaptiveRay", "ps_5_0", Path.Combine(outputDirectory, "DensityPreviewAdaptiveRay.cso"));
CompileToFile(adaptiveShaderSource, "PSAdaptiveComposite", "ps_5_0", Path.Combine(outputDirectory, "DensityPreviewAdaptiveComposite.cso"));
CompileToFile(adaptiveShaderSource, "CSProjectTiles", "cs_5_0", Path.Combine(outputDirectory, "DensityPreviewProjectTiles.cso"));
CompileToFile(rendererShaderSource, "CSBuildOccupancy", "cs_5_0", Path.Combine(outputDirectory, "DensityPreviewOccupancy.cso"));
CompileToFile(rendererShaderSource, "CSBuildShadow", "cs_5_0", Path.Combine(outputDirectory, "DensityPreviewShadow.cso"));
CompileToFile(rendererShaderSource, "PSComposite", "ps_5_0", Path.Combine(outputDirectory, "DensityPreviewComposite.cso"));
CompileToFile(rendererShaderSource, "PSNewRenderer", "ps_5_0", Path.Combine(outputDirectory, "DensityPreviewNewRay.cso"));
CompileToFile("#define NUCLEI_STRICT_FAST_SAMPLES\n#define NUCLEI_HIGH_VOLUME_V2\n" + rendererShaderSource,
    "PSNewRenderer", "ps_5_0", Path.Combine(outputDirectory, "DensityPreviewFastVolumeV2.cso"));
CompileToFile(rendererShaderSource, "PSNewComposite", "ps_5_0", Path.Combine(outputDirectory, "DensityPreviewNewComposite.cso"));

File.WriteAllText(Path.Combine(outputDirectory, "shaders.complete"), DateTime.UtcNow.ToString("O"));
Console.WriteLine("Compiled " + (entryPoints.Length + 18 + rdShaderCount) + " Nuclei GPU shaders.");
return 0;

static void CompileToFile(string source, string entryPoint, string profile, string outputPath)
{
    // C# dispatch changes do not alter extracted HLSL. Reuse only a matching
    // source/options fingerprint and verified bytecode, including renderer shaders.
    string fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
        typeof(Compiler).Assembly.FullName + "\0" + Environment.OSVersion.VersionString + "\0"
        + entryPoint + "\0" + profile + "\0" + ShaderFlags.OptimizationLevel3 + "\0" + source)));
    string cachePath = outputPath + ".sha256";
    if (File.Exists(outputPath) && File.Exists(cachePath)
        && File.ReadAllText(cachePath) == fingerprint + ":" + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(outputPath))))
        return;
    Blob? shaderBytecode = null;
    Blob? errorBlob = null;
    Result result = Compiler.Compile(
        source,
        null!,
        null!,
        entryPoint,
        "NucleiGpuFullSlimeSolver",
        profile,
        ShaderFlags.OptimizationLevel3,
        EffectFlags.None,
        out shaderBytecode,
        out errorBlob);

    try
    {
        if (result.Failure || shaderBytecode == null)
        {
            throw new InvalidOperationException(entryPoint + " failed: " + BlobToString(errorBlob));
        }

        byte[] bytes = new byte[(int)shaderBytecode.BufferSize];
        Marshal.Copy(shaderBytecode.BufferPointer, bytes, 0, bytes.Length);
        File.WriteAllBytes(outputPath, bytes);
        File.WriteAllText(cachePath, fingerprint + ":" + Convert.ToHexString(SHA256.HashData(bytes)));
    }
    finally
    {
        shaderBytecode?.Dispose();
        errorBlob?.Dispose();
    }
}

static string ExtractVerbatimString(string path, string fieldName)
{
    string text = File.ReadAllText(path);
    int fieldIndex = text.IndexOf(fieldName, StringComparison.Ordinal);
    int start = fieldIndex >= 0 ? text.IndexOf("@\"", fieldIndex, StringComparison.Ordinal) : -1;
    if (start < 0)
    {
        throw new InvalidOperationException("Could not find " + fieldName + " in " + path);
    }

    start += 2;
    StringBuilder builder = new StringBuilder();
    for (int i = start; i < text.Length; i++)
    {
        char character = text[i];
        if (character == '"')
        {
            if (i + 1 < text.Length && text[i + 1] == '"')
            {
                builder.Append('"');
                i++;
                continue;
            }

            return builder.ToString();
        }

        builder.Append(character);
    }

    throw new InvalidOperationException("Unterminated shader source in " + path);
}

static string BlobToString(Blob? blob)
{
    if (blob == null || blob.BufferPointer == IntPtr.Zero || blob.BufferSize <= 0)
    {
        return string.Empty;
    }

    byte[] bytes = new byte[(int)blob.BufferSize];
    Marshal.Copy(blob.BufferPointer, bytes, 0, bytes.Length);
    return Encoding.ASCII.GetString(bytes).Trim('\0', '\r', '\n', ' ');
}
