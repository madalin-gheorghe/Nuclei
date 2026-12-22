// Check the additional renderer passes and optionally save matching bytecode.
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Vortice.D3DCompiler;

if (args.Length is < 1 or > 2) throw new ArgumentException("Supply the preview source directory and optional shader output directory.");
string root = Path.GetFullPath(args[0]);
string Read(string path) => File.ReadAllText(Path.Combine(root, path));
string Hlsl(string path) => Read("shaders/" + path + ".hlsl");
string Light(string pass) => Hlsl(pass + "/light").Replace("Texture3D<float4> LightingVolume : register(t9);", "");
var hashes = File.ReadAllLines(Path.Combine(root, "renderer-shaders.sha256"))
    .Select(line => line.Split("  ")).ToDictionary(parts => parts[1], parts => parts[0]);
var field = Regex.Match(Read("renderer/GpuDensityFieldD3DRenderer.cs"), "const string ShaderSource = @\"((?:[^\"]|\"\")*)\";");
if (!field.Success) throw new InvalidDataException("Renderer field source missing.");
var original = field.Groups[1].Value.Replace("\"\"", "\"");
int errors = 0;
void Check(string name, string src, string entry, string profile = "ps_5_0")
{
    using var shader = Compiler.Compile(src, entry, "Nuclei5", null, null, profile,
        ShaderFlags.OptimizationLevel3, EffectFlags.None);
    var bytes = shader.AsBytes();
    var digest = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    bool ok = digest == hashes[name + ".cso"];
    Console.WriteLine($"{name} {(ok ? "MATCH" : "MISMATCH")} {digest}");
    if (!ok) ++errors;
    if (ok && args.Length == 2)
    {
        using var output = new FileStream(Path.Combine(args[1], name + ".cso"), FileMode.CreateNew);
        output.Write(bytes);
    }
}

const string high = "#define NUCLEI_HIGH_VOLUME_V2\n";
const string ray = high + "#define EXP9_BUDGET 66\n#define EXP9_STEP 1.55\n#define EXP9_REFINE 1\n#define EXP9_NORMAL 0\n#define EXP9_FIELD 0\n#define EXP9_AO 2\n#define EXP9_DIRECTIONS 4\n#define EXP9_STEPS 3\n#define EXP9_GOLD 0\n#define EXP9_CLAY 1\n";
Check("DensityPreviewOpaqueRay", ray + original + "\n" + Hlsl("ray/surface"), "Experiment9Surface");

const string common = high + "#define EXP9_STEP 1.28\n#define EXP9_BUDGET 88\n#define EXP9_REFINE 2\n#define EXP9_NORMAL 1\n#define EXP9_AO 2\n#define EXP9_DIRECTIONS 8\n#define EXP9_STEPS 3\n#define EXP10_MODE 1\n";
const string contact = common + "#define EXP10_SKY 1\n#define EXP11_LIGHT 1\n#define EXP11_FEATURE 0\n#define EXP11_CALIBRATED 0\n#define EXP10_MAT 0\n#define EXP10_FLOOR 0\n#define EXP11_PROJECTED 1\n";
Check("DensityPreviewOpaqueContact", contact + original + "\n" + Hlsl("contact/calibrated") + "\n" + Hlsl("contact/surface") + "\n" + Light("contact"), "Experiment9Contact");
string projection = common + original + "\n" + Hlsl("projection/surface") + "\n" + Light("projection") + "\n" + Hlsl("projection/ground");
foreach (string entry in new[] { "GroundProject", "GroundFilterX", "GroundFilterY" })
    Check(entry, projection, entry, "cs_5_0");

const string studio = common + "#define EXP11_LIGHT 1\n#define EXP11_PROJECTED 1\n#define EXP12_CACHE_FREE 1\n#define EXP13_DEPTH_BUFFER 1\n#define EXP13_MODE 7\n#define STUDIO_CONTRAST 3\n";
var viewport = studio + Hlsl("viewport/field").Replace("float4 VolumeDepthAxis;", "float4 VolumeDepthAxis;\nfloat4 GroundDepthRow;\nfloat4 GroundWRow;\nfloat4 OpaqueOutputOptions;") + "\n" + Hlsl("viewport/surface") + "\n" + Light("viewport") + "\n";
Check("DensityPreviewOpaqueComposite", viewport + Hlsl("viewport/ground"), "Experiment9Composite");
Check("GroundReceiver", viewport + Hlsl("viewport/ground"), "GroundReceiver");
Check("GroundPreviewOnly", viewport + Hlsl("floor/GroundPreviewOnly"), "GroundReceiver");
Check("DensityPreviewLuminousHoney128", Hlsl("translucent/DensityPreviewLuminousHoney128"), "PSNewRenderer");
return errors == 0 ? 0 : 1;
