using System.Diagnostics;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text.Json;
using Rhino;
using Rhino.Display;
using Rhino.DocObjects;
using Rhino.Geometry;
using Rhino.Runtime.InProcess;
using Vortice.Direct3D11;
using Vortice.DXGI;

// An isolated, unsaved Rhino document. This does not register a component or change a renderer.
public static partial class MixedResolutionRenderProbe
{
    public static int Run(string[] args, string assemblyPath)
    {
        if (Program.Option(args, "--preview", "") != "density-volume")
            throw new ArgumentException("Mixed-resolution checks require --preview density-volume.");
        string fixtureName = Program.Option(args, "--volume-fixture", "filaments");
        if (fixtureName is not ("filaments" or "ant-pheromones") && !AdaptiveFixtureNames.Contains(fixtureName))
            throw new ArgumentException("Unknown built-in volume fixture: " + fixtureName);
        if (args.Contains("--fixture-frame") && (fixtureName != "detail-bridge" || args.Contains("--volume-metadata")))
            throw new ArgumentException("--fixture-frame requires the built-in detail-bridge fixture.");
        string name = Program.Option(args, "--case", "parallel-native");
        string[] parts = name.Split('-');
        if (parts.Length != 2 || !new[] { "parallel", "perspective" }.Contains(parts[0]))
            throw new ArgumentException("Use --case parallel-native, perspective-native, or projection-WIDTHxHEIGHT.");
        string rendererMode = Program.Option(args, "--renderer-mode", "baseline");
        if (!new[] { "baseline", "new", "toggle", "no-skip", "quality-reference", "flat", "adaptive",
            "hierarchy", "adaptive-hierarchy", "distance", "adaptive-distance", "host-adaptive", "host-fallback",
            "host-missing-gradient", "host-unsupported-raster" }.Contains(rendererMode))
            throw new ArgumentException("Unknown --renderer-mode: " + rendererMode);
        var referenceSettings = ReferenceSettings.FromArguments(args, rendererMode);
        var adaptiveSettings = AdaptiveSettings.FromArguments(args, rendererMode);
        bool reportHierarchy = args.Contains("--report-hierarchy");
        bool reportDistance = args.Contains("--report-distance");
        bool cacheCheck = args.Contains("--adaptive-cache-check");
        bool extendedState = args.Contains("--state-sentinels");
        if (reportHierarchy && rendererMode is not ("hierarchy" or "adaptive-hierarchy"))
            throw new ArgumentException("--report-hierarchy requires a hierarchy renderer mode.");
        if (reportDistance && rendererMode is not ("distance" or "adaptive-distance"))
            throw new ArgumentException("--report-distance requires a distance renderer mode.");
        bool expectIdentical = args.Contains("--expect-identical");
        bool benchmarkAbba = args.Contains("--benchmark-abba");
        int abbaCycles = benchmarkAbba ? ReadBounded(args, "--abba-cycles", 2, 1, 4) : 0;
        if (benchmarkAbba && (args.Contains("--renderer-mode") || args.Contains("--interactive-timing")))
            throw new ArgumentException("--benchmark-abba selects both renderers in one capture; do not combine it with --renderer-mode or --interactive-timing.");
        string label = Program.Option(args, "--label", benchmarkAbba ? "abba" : rendererMode);
        if (label.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new ArgumentException("The experiment label must be a filename component.");
        string output = Path.GetFullPath(Program.Option(args, "--output", "development/renderer-probes/scratch/mixed-resolution-render"));
        Directory.CreateDirectory(output);
        string prefix = Path.Combine(output, "volume-" + name + "-" + label);
        foreach (string suffix in new[] { ".png", ".json", ".rgba32f" })
            if (File.Exists(prefix + suffix)) throw new IOException("Refusing to replace experiment evidence: " + prefix + suffix);

        VolumeFixture fixture = VolumeFixture.Load(args, out PreviewStyle style);
        int warmup = ReadBounded(args, "--warmup-draws", benchmarkAbba ? 8 : 4, benchmarkAbba ? 8 : 0, 64);
        int count = ReadBounded(args, "--timing-draws", benchmarkAbba ? 24 : 12, benchmarkAbba ? 1 : 0, 100);
        int samples = style.VolumeSampleCount;
        if (referenceSettings.SampleIds && samples is < 1 or > 96)
            throw new ArgumentException("--sample-ids requires an explicit ray sample budget no greater than 96.");
        int valueIndex = style.ValueIndex;
        bool publishesGradient = style.VolumeRendererVersion == 2 && HasDynamicGradient(valueIndex)
            && rendererMode != "host-missing-gradient";
        bool refresh = !args.Contains("--static-version");
        bool captureBatch = !args.Contains("--interactive-timing");
        if (cacheCheck && (adaptiveSettings == null || refresh || !captureBatch || warmup != 0 || count != 0))
            throw new ArgumentException("Adaptive cache checks require adaptive capture, --static-version, and zero timed/warmup draws.");
        VolumeFixture[] sequence = null;
        if (args.Contains("--sequence-cache-check"))
        {
            if (fixtureName != "detail-bridge" || args.Contains("--volume-metadata") || args.Contains("--fixture-frame")
                || !referenceSettings.ExportLinear || rendererMode is not ("no-skip" or "flat" or "hierarchy" or "distance")
                || !captureBatch || warmup != 0 || count != 0 || !refresh)
                throw new ArgumentException("Sequence cache check requires the built-in bridge, no-skip or flat, linear capture, and zero timed/warmup draws.");
            sequence = Enumerable.Range(0, 4).Select(index => VolumeFixture.Adaptive(fixtureName, index)).ToArray();
            fixture = sequence[0];
        }
        Assembly assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(assemblyPath);
        Console.WriteLine("Starting isolated Rhino volume fixture: " + fixture.Metadata.TestName);
        using var core = new RhinoCore(new[] { "/nosplash", "/notemplate" }, WindowStyle.Hidden);
        using RhinoDoc document = RhinoDoc.Create(null);
        RhinoView view = document.Views.Add("Isolated mixed-resolution volume test", DefinedViewportProjection.Perspective,
            new Rectangle(0, 0, 960, 640), false) ?? throw new InvalidOperationException("Could not create isolated viewport.");
        RhinoViewport viewport = view.ActiveViewport;
        viewport.DisplayMode = DisplayModeDescription.FindByName("Wireframe");
        viewport.ConstructionGridVisible = false;
        viewport.ConstructionAxesVisible = false;
        using var conduit = new VolumeConduit(assembly, fixture, samples, valueIndex, refresh, rendererMode,
            captureBatch, warmup, count, abbaCycles, style, referenceSettings,
            referenceSettings.ExportLinear ? prefix + ".rgba32f" : null, sequence, adaptiveSettings, reportHierarchy,
            reportDistance, cacheCheck, extendedState) { Enabled = true };
        BoundingBox bounds = fixture.Bounds;
        Point3d target = bounds.Center;
        double extent = Math.Max(bounds.Diagonal.X, Math.Max(bounds.Diagonal.Y, bounds.Diagonal.Z));
        if (!double.TryParse(Program.Option(args, "--azimuth", "0"), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out double azimuth) || !double.IsFinite(azimuth))
            throw new ArgumentException("--azimuth expects a finite angle in degrees.");
        bool axisView = args.Contains("--axis-view");
        bool reverseView = args.Contains("--reverse-view");
        var eyeOffset = axisView ? new Vector3d(0.0, -3.0 * extent, 0.0)
            : new Vector3d(1.25 * extent, -2.6 * extent, 1.3 * extent);
        eyeOffset.Rotate(azimuth * Math.PI / 180.0, Vector3d.ZAxis);
        if (reverseView) eyeOffset = -eyeOffset;
        viewport.SetProjection(DefinedViewportProjection.Perspective, "Volume A/B", false);
        viewport.SetCameraLocations(target, target + eyeOffset);
        if (parts[0] == "parallel") viewport.ChangeToParallelProjection(true);
        viewport.ZoomBoundingBox(bounds);
        viewport.Magnify(0.8, false);
        bool cameraInside = args.Contains("--camera-inside");
        if (cameraInside)
        {
            if (parts[0] != "perspective") throw new ArgumentException("--camera-inside requires perspective.");
            viewport.SetCameraLocations(target - 0.15 * eyeOffset, target);
        }

        if (!captureBatch)
        {
            for (int i = 0; i < warmup; i++) { view.Redraw(); core.DoEvents(); }
            conduit.Phase = "interactive-measured";
            for (int i = 0; i < count; i++) { view.Redraw(); core.DoEvents(); }
        }
        conduit.Phase = "capture";
        Size size = viewport.Size;
        if (parts[1] != "native")
        {
            string[] dimensions = parts[1].Split('x');
            if (dimensions.Length != 2) throw new ArgumentException("Capture size must be native or WIDTHxHEIGHT.");
            size = new Size(int.Parse(dimensions[0]), int.Parse(dimensions[1]));
            if (size.Width < 100 || size.Height < 100 || size.Width > 8192 || size.Height > 8192)
                throw new ArgumentException("Capture dimensions must be 100 through 8192.");
        }
        int rasterGrid = referenceSettings.RasterGrid;
        var rasterSize = new Size(checked(size.Width * rasterGrid), checked(size.Height * rasterGrid));
        if (rasterSize.Width > 8192 || rasterSize.Height > 8192)
            throw new ArgumentException("The supersampled raster must fit within 8192 by 8192.");
        var capture = new ViewCapture { Width = rasterSize.Width, Height = rasterSize.Height, DrawAxes = false,
            DrawGrid = false, DrawGridAxes = false, ScaleScreenItems = false, TransparentBackground = false };
        int before = conduit.SuccessfulDraws;
        using Bitmap image = capture.CaptureToBitmap(view) ?? throw new InvalidOperationException("Capture returned null.");
        bool captureDrawSucceeded = conduit.SuccessfulDraws > before;
        image.Save(prefix + ".png", ImageFormat.Png);
        bool neutralFoodFixture = args.Contains("--food-shapes");
        int visiblePixels = CountVisiblePixels(image, neutralFoodFixture);
        GpuSample[] gpuSamples = conduit.ResolveTimings();
        string measuredPhase = captureBatch ? "controlled-capture-measured" : "interactive-measured";
        GpuSample[] measured = gpuSamples.Where(s => s.Phase == measuredPhase && s.Valid).ToArray();
        GpuSample[] allMeasured = gpuSamples.Where(s => s.Phase == measuredPhase).ToArray();
        int expectedMeasured = benchmarkAbba ? checked(abbaCycles * 4 * count) : count;
        object[] batchSummaries = benchmarkAbba ? Enumerable.Range(0, abbaCycles * 4).Select(batch =>
        {
            GpuSample[] batchSamples = allMeasured.Where(s => s.Batch == batch).ToArray();
            double[] values = batchSamples.Where(s => s.Valid).Select(s => s.Milliseconds).ToArray();
            return (object)new { batch, cycle = batch / 4, mode = batch % 4 == 0 || batch % 4 == 3 ? "original" : "new",
                expected = count, totalSamples = batchSamples.Length, validSamples = values.Length,
                medianGpuMilliseconds = Median(values), p95GpuMilliseconds = Percentile95(values) };
        }).ToArray() : Array.Empty<object>();
        string[] timingModes = referenceSettings.Grid > 0 || adaptiveSettings != null || rendererMode.StartsWith("host-", StringComparison.Ordinal)
            ? new[] { rendererMode } : new[] { "original", "new" };
        object[] modeSummaries = timingModes.Select(mode =>
        {
            GpuSample[] modeSamples = allMeasured.Where(s => s.RendererMode == mode).ToArray();
            double[] values = modeSamples.Where(s => s.Valid).Select(s => s.Milliseconds).ToArray();
            return (object)new { mode, totalSamples = modeSamples.Length, validSamples = values.Length,
                medianGpuMilliseconds = Median(values), p95GpuMilliseconds = Percentile95(values) };
        }).ToArray();
        object[] cycleComparisons = benchmarkAbba ? Enumerable.Range(0, abbaCycles).Select(cycle =>
        {
            double? original = Median(measured.Where(s => s.Batch / 4 == cycle && !s.UseNewRenderer).Select(s => s.Milliseconds));
            double? newTime = Median(measured.Where(s => s.Batch / 4 == cycle && s.UseNewRenderer).Select(s => s.Milliseconds));
            return (object)new { cycle, originalMedianGpuMilliseconds = original, newMedianGpuMilliseconds = newTime,
                speedup = newTime > 0 ? original / newTime : null,
                timeReductionPercent = original > 0 ? 100.0 * (1.0 - newTime / original) : null };
        }).ToArray() : Array.Empty<object>();
        string reference = Program.Option(args, "--reference", "");
        ImageDifference comparison = null;
        if (reference.Length > 0)
        {
            reference = Path.GetFullPath(reference);
            using var previous = new Bitmap(reference);
            comparison = Compare(previous, image);
        }
        bool visualPassed = captureDrawSucceeded && (visiblePixels > 50 || args.Contains("--allow-empty"))
            && (!referenceSettings.ExportLinear || File.Exists(prefix + ".rgba32f"))
            && (adaptiveSettings?.ReportTiles != true || conduit.AdaptiveTiles != null)
            && (!reportHierarchy || conduit.Hierarchy != null) && (!reportDistance || conduit.Distance != null)
            && (!cacheCheck || conduit.CacheCheckPassed) && conduit.Errors.Count == 0
            && (comparison == null || !expectIdentical || comparison.Identical);
        bool timingRequested = count > 0;
        bool timingPassed = !timingRequested || (benchmarkAbba
            ? allMeasured.Length == expectedMeasured && measured.Length == expectedMeasured
                && Enumerable.Range(0, abbaCycles * 4).All(batch => measured.Count(s => s.Batch == batch) == count)
            : measured.Length >= count);
        bool passed = visualPassed && timingPassed;
        Assembly loadedAbstractions = AppDomain.CurrentDomain.GetAssemblies()
            .Single(a => a.GetName().Name == "Nuclei4.Display.Abstractions");
        var report = new
        {
            fixture = fixture.Metadata, fixture.Source, densitySha256 = Convert.ToHexString(SHA256.HashData(fixture.Density)),
            gradientSha256 = Convert.ToHexString(SHA256.HashData(fixture.Gradient)),
            assemblyPath, rendererMode, expectIdentical, rendererSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(assemblyPath))),
            shaderSourceSha256 = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(
                (string)assembly.GetType("Nuclei4.GpuDensityFieldD3DRenderer", true)
                    .GetField("ShaderSource", BindingFlags.Static | BindingFlags.NonPublic).GetRawConstantValue()))),
            baselinePixelShaderSha256 = ResourceHash(assembly, "Nuclei4.GpuShaders.DensityPreviewPS.cso"),
            referencePixelShaderSha256 = referenceSettings.Grid > 0
                ? ResourceHash(assembly, rendererMode is "flat" or "hierarchy" or "distance"
                    ? "Nuclei4.GpuShaders.DensityPreviewFlat.cso" : "Nuclei4.GpuShaders.DensityPreviewReference.cso") : null,
            cellOccupancyShaderSha256 = rendererMode is "flat" or "hierarchy" or "distance" || adaptiveSettings != null
                ? ResourceHash(assembly, "Nuclei4.GpuShaders.DensityPreviewCellOccupancy.cso") : null,
            referenceSettings,
            adaptiveSettings,
            adaptiveTiles = conduit.AdaptiveTiles,
            hierarchy = conduit.Hierarchy,
            distance = conduit.Distance,
            adaptiveCache = conduit.AdaptiveCache,
            extendedState,
            hierarchyShaderSha256 = rendererMode is "hierarchy" or "adaptive-hierarchy"
                ? ResourceHash(assembly, "Nuclei4.GpuShaders.DensityPreviewHierarchy.cso") : null,
            distanceShaderSha256 = rendererMode is "distance" or "adaptive-distance"
                ? ResourceHash(assembly, "Nuclei4.GpuShaders.DensityPreviewDistancePass.cso") : null,
            adaptiveCompositeShaderSha256 = adaptiveSettings == null
                ? null : ResourceHash(assembly, "Nuclei4.GpuShaders.DensityPreviewAdaptiveComposite.cso"),
            sequence = conduit.SequenceEvents.ToArray(),
            loadedAbstractionsPath = loadedAbstractions.Location,
            loadedAbstractionsSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(loadedAbstractions.Location))),
            rhino = RhinoApp.Version.ToString(), adapter = conduit.Adapter, name, label, passed, visualPassed,
            timingRequested, timingPassed, captureBatch, benchmarkAbba, abbaCycles, measuredPhase, captureDrawSucceeded, visiblePixels, neutralFoodFixture,
            captureSize = new { size.Width, size.Height },
            rasterSize = new { rasterSize.Width, rasterSize.Height },
            camera = new { azimuth, cameraInside, axisView, reverseView, displayMode = viewport.DisplayMode.EnglishName, projection = parts[0],
                eye = new[] { viewport.CameraLocation.X, viewport.CameraLocation.Y, viewport.CameraLocation.Z },
                target = new[] { viewport.CameraTarget.X, viewport.CameraTarget.Y, viewport.CameraTarget.Z },
                up = new[] { viewport.CameraUp.X, viewport.CameraUp.Y, viewport.CameraUp.Z } },
            samples, valueIndex, opacity = style.VolumeOpacity, contrast = style.VolumeContrast,
            style, volumeRendererVersion = style.VolumeRendererVersion, publishesGradient,
            fancy = false, refreshVolumeVersionEachDraw = refresh, requestedWarmupDraws = warmup, requestedMeasuredDraws = count,
            expectedMeasuredDraws = expectedMeasured, batchSummaries, modeSummaries, cycleComparisons,
            benchmarkOrder = benchmarkAbba ? string.Concat(Enumerable.Repeat("ABBA", abbaCycles)) : rendererMode,
            benchmarkModeKey = "A=original full-resolution renderer; B=new half-XY renderer",
            timingScope = captureBatch
                ? "Controlled repeated draws of one frozen field within one actual Rhino capture callback, at the recorded capture raster size. Field provenance and hashes are recorded separately; exported fields are not synthetic substitutes. Hardware timestamps surround each complete TryDraw, including occupancy updates for new versions and new-renderer offscreen draw plus reconstruction. Background copies and batch-completion waits are outside timed intervals. Excludes solver, atlas/gradient generation, presentation and capture/readback. This GPU-timeline interval may include submission gaps; it is not live simulation frame time. Per-batch warmups and final image draws are excluded from the medians."
                : "Synthetic diagnostic only. Hardware timestamps surround actual TryDraw on Rhino's draw context, including occupancy for new versions. Excludes solver, atlas/gradient preparation and presentation; not end-to-end FPS. Hidden Rhino may issue no interactive callbacks, which fails requested timing rather than inventing samples.",
            validMeasuredDraws = measured.Length, medianGpuMilliseconds = benchmarkAbba ? null : Median(measured.Select(s => s.Milliseconds)),
            minimumGpuMilliseconds = measured.Length > 0 ? measured.Min(s => s.Milliseconds) : (double?)null,
            maximumGpuMilliseconds = measured.Length > 0 ? measured.Max(s => s.Milliseconds) : (double?)null,
            reference, comparison, gpuSamples, events = conduit.Events.ToArray(), errors = conduit.Errors.ToArray()
        };
        File.WriteAllText(prefix + ".json", JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine(JsonSerializer.Serialize(new { passed, visualPassed, timingRequested, timingPassed,
            captureDrawSucceeded, validMeasuredDraws = measured.Length,
            medianGpuMilliseconds = benchmarkAbba ? null : Median(measured.Select(s => s.Milliseconds)),
            benchmarkAbba, batchSummaries, modeSummaries, cycleComparisons, comparison, image = prefix + ".png", report = prefix + ".json" }));
        Program.ExitImmediately(passed ? 0 : 1);
        return 3;
    }

    static bool HasDynamicGradient(int valueIndex) => valueIndex >= 7 && valueIndex <= 13;

    sealed record ReferenceSettings(int Grid, float VoxelSpacing, bool ExportLinear, bool SampleIds = false)
    {
        public int RasterGrid => Math.Clamp(Grid, 1, 8);

        public static ReferenceSettings FromArguments(string[] args, string mode)
        {
            bool exportLinear = args.Contains("--linear-rgba");
            bool sampleIds = args.Contains("--sample-ids");
            if (sampleIds && (!exportLinear || mode is not ("no-skip" or "flat" or "hierarchy" or "distance")))
                throw new ArgumentException("--sample-ids requires --linear-rgba and a fixed-lattice renderer mode.");
            if (exportLinear && args.Contains("--interactive-timing"))
                throw new ArgumentException("--linear-rgba requires a controlled capture.");
            if (mode == "quality-reference")
            {
                int grid = ReadBounded(args, "--reference-grid", 2, 2, 32);
                string text = Program.Option(args, "--reference-voxel-fraction", "0.5");
                if (grid is not (2 or 4 or 8 or 16 or 32)
                    || !float.TryParse(text, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out float spacing)
                    || !(spacing >= 0.0625f && spacing <= 0.5f))
                    throw new ArgumentException("Expected grid 2, 4, 8, 16, or 32 and reference voxel fraction in [0.0625, 0.5].");
                if (grid > 8 && !exportLinear)
                    throw new ArgumentException("Reference grids above 8 require --linear-rgba to resolve the subpixel passes.");
                return new(grid, spacing, exportLinear);
            }
            if (args.Contains("--reference-grid") || args.Contains("--reference-voxel-fraction"))
                throw new ArgumentException("Reference grid and voxel fraction require quality-reference mode.");
            if (exportLinear && mode is not ("new" or "no-skip" or "flat" or "adaptive" or "hierarchy" or "adaptive-hierarchy"
                or "distance" or "adaptive-distance" or "host-adaptive" or "host-fallback" or "host-missing-gradient"))
                throw new ArgumentException("--linear-rgba requires a premultiplied experimental mode.");
            return new(mode is "no-skip" or "flat" or "hierarchy" or "distance" ? 1 : 0, 0, exportLinear, sampleIds);
        }
    }

    sealed record AdaptiveSettings(int Grid, float VoxelSpacing, float VariationTolerance, bool AllBricks,
        bool ReportTiles, int RasterX, int RasterY, bool ForceNative)
    {
        public static AdaptiveSettings FromArguments(string[] args, string mode)
        {
            bool report = args.Contains("--adaptive-tiles");
            if (mode is not ("adaptive" or "adaptive-hierarchy" or "adaptive-distance")) return null;
            int x = ReadBounded(args, "--raster-offset-x", 0, 0, 256);
            int y = ReadBounded(args, "--raster-offset-y", 0, 0, 256);
            if ((x != 0 || y != 0) && (!report || args.Contains("--linear-rgba")))
                throw new ArgumentException("Offset-raster checks require tile reporting and no linear RGBA export.");
            float Number(string flag, float maximum) =>
                float.TryParse(Program.Option(args, flag, "0"), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float value) && value >= 0.0f && value <= maximum
                    ? value : throw new ArgumentException("Invalid range for " + flag);
            float spacing = Number("--adaptive-spacing", 0.5f);
            if (spacing > 0.0f && spacing < 0.0625f)
                throw new ArgumentException("Adaptive spacing must be zero or at least one sixteenth of a voxel.");
            return new(ReadBounded(args, "--adaptive-grid", 1, 1, 2), spacing,
                Number("--adaptive-variation", 1.0f), !args.Contains("--adaptive-detail"), report, x, y,
                args.Contains("--adaptive-native-pass"));
        }
    }

    static int ReadBounded(string[] args, string name, int fallback, int min, int max)
    {
        int value = int.Parse(Program.Option(args, name, fallback.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        return value >= min && value <= max ? value : throw new ArgumentException(name + " is outside its allowed range.");
    }

    static string ResourceHash(Assembly assembly, string name)
    {
        using Stream stream = assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException("Missing embedded shader: " + name);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    static double? Median(IEnumerable<double> values)
    {
        double[] sorted = values.OrderBy(v => v).ToArray();
        return sorted.Length == 0 ? null : (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2;
    }

    static double? Percentile95(IEnumerable<double> values)
    {
        double[] sorted = values.OrderBy(v => v).ToArray();
        return sorted.Length == 0 ? null : sorted[Math.Max(0, (int)Math.Ceiling(sorted.Length * 0.95) - 1)];
    }

    public sealed class PreviewStyle
    {
        public int ValueIndex { get; set; } = -1;
        public float VolumeOpacity { get; set; } = 0.8f;
        public float VolumeContrast { get; set; } = 1.5f;
        public float PreviewScale { get; set; } = 1.5f;
        public float MinimumThreshold { get; set; } = 0;
        public float MaximumThreshold { get; set; } = float.MaxValue;
        public int VolumeSampleCount { get; set; } = 128;
        public int VolumeRendererVersion { get; set; }
        public bool UseCustomColor { get; set; }
        public float ColorR { get; set; }
        public float ColorG { get; set; }
        public float ColorB { get; set; }
        public float ColorA { get; set; } = 1f;

        public static PreviewStyle Load(string[] args, int defaultValueIndex)
        {
            PreviewStyle style = args.Contains("--style-json")
                ? JsonSerializer.Deserialize<PreviewStyle>(File.ReadAllText(Path.GetFullPath(Program.Option(args, "--style-json", ""))),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                    ?? throw new ArgumentException("Style JSON was null.")
                : new PreviewStyle();
            if (style.ValueIndex < 0) style.ValueIndex = defaultValueIndex;
            style.ValueIndex = ReadBounded(args, "--value-index", style.ValueIndex, 0, 13);
            // The component normalizes the legacy slime-v2 choice before publishing a frame.
            if (style.ValueIndex == 12) style.ValueIndex = 7;
            style.VolumeSampleCount = ReadBounded(args, "--samples", style.VolumeSampleCount, 0, 256);
            if (style.VolumeSampleCount > 0 && style.VolumeSampleCount < 8)
                throw new ArgumentException("A positive ray sample count must be at least 8.");
            style.VolumeRendererVersion = ReadBounded(args, "--volume-renderer-version",
                style.VolumeRendererVersion > 0 ? style.VolumeRendererVersion : HasDynamicGradient(style.ValueIndex) ? 2 : 1, 1, 2);
            float Number(string name, float fallback) => args.Contains(name)
                ? float.Parse(Program.Option(args, name, ""), System.Globalization.CultureInfo.InvariantCulture) : fallback;
            style.VolumeOpacity = Number("--opacity", style.VolumeOpacity);
            style.VolumeContrast = Number("--contrast", style.VolumeContrast);
            style.PreviewScale = Number("--preview-scale", style.PreviewScale);
            style.MinimumThreshold = Number("--minimum-threshold", style.MinimumThreshold);
            style.MaximumThreshold = Number("--maximum-threshold", style.MaximumThreshold);
            if (args.Contains("--color"))
            {
                float[] rgba = Program.Option(args, "--color", "").Split(',')
                    .Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                if (rgba.Length != 3 && rgba.Length != 4) throw new ArgumentException("--color requires R,G,B or R,G,B,A in 0..1.");
                style.UseCustomColor = true;
                style.ColorR = rgba[0]; style.ColorG = rgba[1]; style.ColorB = rgba[2];
                if (rgba.Length == 4) style.ColorA = rgba[3];
            }
            if (args.Contains("--use-custom-color")) style.UseCustomColor = bool.Parse(Program.Option(args, "--use-custom-color", ""));
            float[] numbers = { style.VolumeOpacity, style.VolumeContrast, style.PreviewScale, style.MinimumThreshold,
                style.MaximumThreshold, style.ColorR, style.ColorG, style.ColorB, style.ColorA };
            if (numbers.Any(v => !float.IsFinite(v)) || style.VolumeOpacity < 0 || style.VolumeContrast < 0 || style.PreviewScale < 0
                || style.MinimumThreshold > style.MaximumThreshold
                || new[] { style.ColorR, style.ColorG, style.ColorB, style.ColorA }.Any(v => v < 0 || v > 1))
                throw new ArgumentException("Preview style contains invalid numeric settings.");
            return style;
        }
    }

    public sealed record ImageDifference(bool Identical, int DifferentPixels, int MaximumChannelDifference, double MeanAbsoluteChannelDifference);
    static unsafe int CountVisiblePixels(Bitmap image, bool neutralFoodFixture)
    {
        BitmapData data = image.LockBits(new Rectangle(0, 0, image.Width, image.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        int count = 0;
        try
        {
            for (int y = 0; y < image.Height; y++)
            {
                byte* row = (byte*)data.Scan0 + y * data.Stride;
                for (int x = 0; x < image.Width; x++)
                {
                    byte* p = row + x * 4;
                    int maximum = Math.Max(p[0], Math.Max(p[1], p[2]));
                    int minimum = Math.Min(p[0], Math.Min(p[1], p[2]));
                    if (neutralFoodFixture ? maximum > 12 : maximum - minimum > 12) count++;
                }
            }
        }
        finally { image.UnlockBits(data); }
        return count;
    }

    static unsafe ImageDifference Compare(Bitmap first, Bitmap second)
    {
        if (first.Size != second.Size) throw new ArgumentException("Reference and candidate capture dimensions differ.");
        Rectangle area = new(0, 0, first.Width, first.Height);
        BitmapData a = first.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        BitmapData b = second.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        int different = 0, maximum = 0;
        long total = 0;
        try
        {
            for (int y = 0; y < first.Height; y++)
            {
                byte* ar = (byte*)a.Scan0 + y * a.Stride, br = (byte*)b.Scan0 + y * b.Stride;
                for (int x = 0; x < first.Width; x++)
                {
                    bool unequal = false;
                    for (int c = 0; c < 4; c++)
                    {
                        int delta = Math.Abs(ar[x * 4 + c] - br[x * 4 + c]);
                        total += delta; maximum = Math.Max(maximum, delta); unequal |= delta != 0;
                    }
                    if (unequal) different++;
                }
            }
        }
        finally { first.UnlockBits(a); second.UnlockBits(b); }
        return new(different == 0, different, maximum, total / (4.0 * first.Width * first.Height));
    }

    public sealed class VolumeMetadata
    {
        public string TestName { get; set; } = "filaments";
        public string Pattern { get; set; } = "filaments";
        public string Format { get; set; } = "R32G32B32A32_Float";
        public int Channels { get; set; } = 4;
        public int ResX { get; set; }
        public int ResY { get; set; }
        public int ResZ { get; set; }
        public int SourceResX { get; set; }
        public int SourceResY { get; set; }
        public int SourceResZ { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public int AtlasColumns { get; set; }
        public int AtlasRows { get; set; }
        public float VoxelSize { get; set; } = 1;
        public int[][] BridgeGridPoints { get; set; }
        public int? SequenceFrame { get; set; }
    }

    sealed partial record VolumeFixture(VolumeMetadata Metadata, byte[] Density, byte[] Gradient, string Source)
    {
        public BoundingBox Bounds => new(new Point3d(0, 0, 0), new Point3d(
            (Metadata.SourceResX > 0 ? Metadata.SourceResX : Metadata.ResX) * Metadata.VoxelSize,
            (Metadata.SourceResY > 0 ? Metadata.SourceResY : Metadata.ResY) * Metadata.VoxelSize,
            (Metadata.SourceResZ > 0 ? Metadata.SourceResZ : Metadata.ResZ) * Metadata.VoxelSize));

        public static VolumeFixture Load(string[] args, out PreviewStyle style)
        {
            if (!args.Contains("--volume-metadata"))
            {
                string fixtureName = Program.Option(args, "--volume-fixture", "filaments");
                bool ants = fixtureName == "ant-pheromones";
                style = PreviewStyle.Load(args, ants ? 10 : 7);
                if (AdaptiveFixtureNames.Contains(fixtureName))
                {
                    if (fixtureName == "detail-threshold")
                    {
                        if (!args.Contains("--minimum-threshold")) style.MinimumThreshold = 0.48f;
                        if (!args.Contains("--maximum-threshold")) style.MaximumThreshold = 0.52f;
                    }
                    return Adaptive(fixtureName, ReadBounded(args, "--fixture-frame", 1, 0, 3));
                }
                return ants ? AntPheromones(style.ValueIndex, args.Contains("--food-shapes"), args.Contains("--food-overlap")) : Filaments();
            }
            string metadataPath = Path.GetFullPath(Program.Option(args, "--volume-metadata", ""));
            VolumeMetadata metadata = JsonSerializer.Deserialize<VolumeMetadata>(File.ReadAllText(metadataPath),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (metadata == null || metadata.ResX <= 1 || metadata.ResY <= 1 || metadata.ResZ <= 1
                || metadata.Width < metadata.ResX * metadata.AtlasColumns || metadata.Height < metadata.ResY * metadata.AtlasRows
                || metadata.AtlasColumns <= 0 || metadata.AtlasRows <= 0 || (long)metadata.AtlasColumns * metadata.AtlasRows < metadata.ResZ
                || !float.IsFinite(metadata.VoxelSize) || metadata.VoxelSize <= 0 || (metadata.Channels != 1 && metadata.Channels != 4))
                throw new ArgumentException("Invalid volume metadata.");
            string expectedFormat = metadata.Channels == 4 ? "R32G32B32A32_Float" : "R32_Float";
            if (!metadata.Format.Equals(expectedFormat, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Density format and Channels disagree.");
            string directory = Path.GetDirectoryName(metadataPath);
            string densityPath = Path.GetFullPath(Program.Option(args, "--volume-atlas", Path.Combine(directory, "density.raw")));
            string gradientPath = Path.GetFullPath(Program.Option(args, "--volume-gradient", Path.Combine(directory, "gradient.raw")));
            byte[] density = File.ReadAllBytes(densityPath), gradient = File.ReadAllBytes(gradientPath);
            if (density.LongLength != checked((long)metadata.Width * metadata.Height * metadata.Channels * 4)
                || gradient.LongLength != checked((long)metadata.Width * metadata.Height * 8))
                throw new ArgumentException("Raw data must contain tightly packed full atlas rows, without headers.");
            style = PreviewStyle.Load(args, metadata.Channels == 4 ? 7 : 0);
            return new(metadata, density, gradient, "GPU export: " + metadataPath + " | " + densityPath + " | " + gradientPath);
        }

        static VolumeFixture AntPheromones(int valueIndex, bool foodShapes = false, bool foodOverlap = false)
        {
            if ((valueIndex < 8 || valueIndex > 11) && valueIndex != 13)
                throw new ArgumentException("The ant-pheromones fixture requires --value-index 8, 9, 10, or 11.");
            const int n = 96, columns = 12, rows = 8;
            var metadata = new VolumeMetadata { TestName = "synthetic-96-ant-pheromones", Pattern = "ant-pheromones",
                ResX = n, ResY = n, ResZ = n, Width = n * columns, Height = n * rows,
                AtlasColumns = columns, AtlasRows = rows };
            var density = new float[metadata.Width * metadata.Height * 4];
            var scalar = new float[n * n * n];
            int Index(int x, int y, int z) => (x * n + y) * n + z;
            int Pixel(int x, int y, int z) => ((z / columns * n + y) * metadata.Width + z % columns * n + x) * 4;
            for (int x = 0; x < n; x++) for (int y = 0; y < n; y++) for (int z = 0; z < n; z++)
            {
                double dx = x / (double)(n - 1), dy = y / (double)(n - 1), dz = z / (double)(n - 1);
                double envelope = Math.Pow(Math.Max(0, Math.Sin(Math.PI * dx) * Math.Sin(Math.PI * dy) * Math.Sin(Math.PI * dz)), 0.25);
                double food = 0, home = 0;
                // Food trails run along X; base trails run along Y. Their distinct paths
                // include crossings so channel selection, color mixing and lighting are visible.
                for (int tube = 0; tube < 3; tube++)
                {
                    double foodY = 0.25 + tube * 0.23 + 0.08 * Math.Sin(dx * 7 + tube);
                    double foodZ = 0.32 + tube * 0.17 + 0.10 * Math.Sin(dx * 6 + tube * 1.7);
                    double baseX = 0.27 + tube * 0.23 + 0.07 * Math.Sin(dy * 6 + tube);
                    double baseZ = 0.36 + tube * 0.14 + 0.11 * Math.Cos(dy * 7 + tube * 1.7);
                    double sigma = (1.5 + tube * 0.6) / n;
                    food += Math.Exp(-((dy - foodY) * (dy - foodY) + (dz - foodZ) * (dz - foodZ)) / (2 * sigma * sigma)) * (0.65 + tube * 0.12);
                    home += Math.Exp(-((dx - baseX) * (dx - baseX) + (dz - baseZ) * (dz - baseZ)) / (2 * sigma * sigma)) * (0.65 + tube * 0.12);
                }
                int pixel = Pixel(x, y, z);
                density[pixel + 1] = foodShapes ? 0 : (float)(food * envelope);
                density[pixel + 2] = foodShapes ? 0 : (float)(home * envelope);
                if (foodShapes)
                {
                    // Thin slab, L-shaped patch, and isolated small block: food
                    // geometry that must not become shaded spherical blobs.
                    bool slab = x >= 18 && x < 42 && y >= 20 && y < 40 && z >= 28 && z < 31;
                    bool elbow = x >= 52 && x < 76 && y >= 50 && y < 74 && z >= 46 && z < 52
                        && (x < 58 || y < 56);
                    bool block = x >= 27 && x < 33 && y >= 62 && y < 68 && z >= 61 && z < 67;
                    density[pixel + 3] = slab ? 1f : elbow ? 3f : block ? .25f : 0f;
                    if (foodOverlap && density[pixel + 3] > 0)
                    {
                        density[pixel + 1] = 1f;
                        density[pixel + 2] = .8f;
                    }
                }
                // Match the selected visible scalar in the production gradient pass.
                scalar[Index(x, y, z)] = valueIndex == 13 ? density[pixel + 3]
                    : valueIndex == 8 ? Math.Max(density[pixel + 3], density[pixel + 1])
                    : valueIndex == 9 ? Math.Max(density[pixel + 3], density[pixel + 2])
                    : Math.Max(density[pixel + 3], Math.Max(valueIndex == 11 ? density[pixel] : 0,
                        Math.Max(density[pixel + 1], density[pixel + 2])));
            }
            var gradient = new Half[metadata.Width * metadata.Height * 4];
            float Sample(int x, int y, int z) => scalar[Index(Math.Clamp(x, 0, n - 1), Math.Clamp(y, 0, n - 1), Math.Clamp(z, 0, n - 1))];
            for (int z = 0; z < n; z++) for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                int pixel = Pixel(x, y, z);
                float xn = 0.5f * (Sample(x + 1, y, z) - Sample(x - 1, y, z));
                float yn = 0.5f * (Sample(x, y + 1, z) - Sample(x, y - 1, z));
                float zn = 0.5f * (Sample(x, y, z + 1) - Sample(x, y, z - 1));
                float xf = 0.25f * (Sample(x + 2, y, z) - Sample(x - 2, y, z));
                float yf = 0.25f * (Sample(x, y + 2, z) - Sample(x, y - 2, z));
                float zf = 0.25f * (Sample(x, y, z + 2) - Sample(x, y, z - 2));
                float gx = xn + 0.68f * (xf - xn), gy = yn + 0.68f * (yf - yn), gz = zn + 0.68f * (zf - zn);
                float magnitude = MathF.Sqrt(gx * gx + gy * gy + gz * gz);
                gradient[pixel] = (Half)(magnitude > 0.000001f ? gx / magnitude : 0);
                gradient[pixel + 1] = (Half)(magnitude > 0.000001f ? gy / magnitude : 0);
                gradient[pixel + 2] = (Half)(magnitude > 0.000001f ? gz / magnitude : 0);
                gradient[pixel + 3] = (Half)magnitude;
            }
            return new(metadata, MemoryMarshal.AsBytes(density.AsSpan()).ToArray(),
                MemoryMarshal.AsBytes(gradient.AsSpan()).ToArray(),
                "Deterministic synthetic ant food/base trails; CPU diagnostic gradient for value index " + valueIndex
                    + "; production palette/material. Not proof of GPU gradient parity.");
        }

        static VolumeFixture Filaments()
        {
            const int n = 96, columns = 12, rows = 8;
            var metadata = new VolumeMetadata { TestName = "synthetic-96-filaments", ResX = n, ResY = n, ResZ = n,
                Width = n * columns, Height = n * rows, AtlasColumns = columns, AtlasRows = rows };
            var scalar = new float[n * n * n];
            int Index(int x, int y, int z) => (x * n + y) * n + z;
            for (int x = 0; x < n; x++) for (int y = 0; y < n; y++) for (int z = 0; z < n; z++)
            {
                double dx = x / (double)(n - 1), dy = y / (double)(n - 1), dz = z / (double)(n - 1);
                double envelope = Math.Sin(Math.PI * dx) * Math.Sin(Math.PI * dy) * Math.Sin(Math.PI * dz);
                double value = 0;
                // Curved, crossing tubes at several widths, plus dim broad density for lighting.
                for (int tube = 0; tube < 6; tube++)
                {
                    double cy = 0.17 + tube * 0.125 + 0.09 * Math.Sin(dx * 8 + tube * 1.7);
                    double cz = 0.5 + 0.28 * Math.Cos(dx * 7 + tube * 1.2);
                    double sigma = (tube % 3 + 0.7) / n;
                    double distance = (dy - cy) * (dy - cy) + (dz - cz) * (dz - cz);
                    value += Math.Exp(-distance / (2 * sigma * sigma)) * (0.3 + tube * 0.1);
                }
                scalar[Index(x, y, z)] = (float)(value * Math.Pow(Math.Max(envelope, 0), 0.25) + 0.005 * envelope);
            }
            var density = new float[metadata.Width * metadata.Height * 4];
            var gradient = new Half[metadata.Width * metadata.Height * 4];
            float Sample(int x, int y, int z) => Math.Max(0, scalar[Index(Math.Clamp(x, 0, n - 1), Math.Clamp(y, 0, n - 1), Math.Clamp(z, 0, n - 1))]);
            for (int z = 0; z < n; z++) for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                int pixel = ((z / columns * n + y) * metadata.Width + z % columns * n + x) * 4;
                density[pixel] = scalar[Index(x, y, z)];
                float xn = 0.5f * (Sample(x + 1, y, z) - Sample(x - 1, y, z));
                float yn = 0.5f * (Sample(x, y + 1, z) - Sample(x, y - 1, z));
                float zn = 0.5f * (Sample(x, y, z + 1) - Sample(x, y, z - 1));
                float xf = 0.25f * (Sample(x + 2, y, z) - Sample(x - 2, y, z));
                float yf = 0.25f * (Sample(x, y + 2, z) - Sample(x, y - 2, z));
                float zf = 0.25f * (Sample(x, y, z + 2) - Sample(x, y, z - 2));
                float gx = xn + 0.68f * (xf - xn), gy = yn + 0.68f * (yf - yn), gz = zn + 0.68f * (zf - zn);
                float magnitude = MathF.Sqrt(gx * gx + gy * gy + gz * gz);
                gradient[pixel] = (Half)(magnitude > 0.000001f ? gx / magnitude : 0);
                gradient[pixel + 1] = (Half)(magnitude > 0.000001f ? gy / magnitude : 0);
                gradient[pixel + 2] = (Half)(magnitude > 0.000001f ? gz / magnitude : 0);
                gradient[pixel + 3] = (Half)magnitude;
            }
            // This CPU-generated fallback is a visual fixture, not proof of GPU gradient parity.
            return new(metadata, MemoryMarshal.AsBytes(density.AsSpan()).ToArray(),
                MemoryMarshal.AsBytes(gradient.AsSpan()).ToArray(), "Deterministic synthetic thin filaments; CPU diagnostic gradient, production material.");
        }
    }

    public sealed record GpuSample(string Phase, int Draw, bool InCapture, bool UseNewRenderer, bool Valid, double Milliseconds,
        string Error, int Batch = -1, int BatchDraw = -1, string ReferenceMode = null)
    {
        public string RendererMode => ReferenceMode ?? (UseNewRenderer ? "new" : "original");
    }
    sealed class VolumeConduit : DisplayConduit, IDisposable
    {
        readonly VolumeFixture fixture;
        readonly MethodInfo draw, drawReference, drawAdaptive, getAdaptiveTexture, getHierarchyTextures, getDistanceTextures, getD3D, unregister;
        readonly MethodInfo drawOnViewport, getCacheStamp;
        readonly MethodInfo getProbeRoutes;
        readonly Type frameType, rendererType;
        readonly Guid id = Guid.NewGuid();
        readonly int samples, valueIndex;
        readonly bool refresh;
        readonly string rendererMode;
        readonly bool captureBatch;
        readonly int warmupCount, measuredCount;
        readonly int abbaCycles;
        readonly PreviewStyle style;
        readonly ReferenceSettings referenceSettings;
        readonly string linearOutput;
        readonly VolumeFixture[] sequence;
        readonly AdaptiveSettings adaptive;
        readonly int acceleration;
        readonly bool extendedState;
        int activeBatch = -1, activeBatchDraw = -1;
        bool? rendererOverride;
        bool abbaCaptureExecuted;
        readonly FieldInfo newRendererField;
        readonly List<PendingTiming> timings = new();
        ID3D11Texture2D density, gradient;
        ID3D11Buffer sliceChallengeBuffer;
        ID3D11Texture2D sentinelTexture;
        ID3D11UnorderedAccessView sentinelUav;
        ID3D11ShaderResourceView sentinelSrv;
        ID3D11Device fixtureDevice;
        ID3D11DeviceContext1 context;
        object frame;
        long version;
        public string Phase = "warmup";
        public string Adapter;
        public int SuccessfulDraws;
        public readonly List<string> Errors = new();
        public readonly List<object> Events = new();
        public readonly List<object> SequenceEvents = new();
        public object AdaptiveTiles { get; private set; }
        public object Hierarchy { get; private set; }
        public object Distance { get; private set; }
        public object AdaptiveCache { get; private set; }
        public bool CacheCheckPassed { get; private set; }

        public VolumeConduit(Assembly assembly, VolumeFixture fixture, int samples, int valueIndex, bool refresh, string rendererMode,
            bool captureBatch, int warmupCount, int measuredCount, int abbaCycles, PreviewStyle style,
            ReferenceSettings referenceSettings, string linearOutput, VolumeFixture[] sequence, AdaptiveSettings adaptive,
            bool reportHierarchy, bool reportDistance, bool cacheCheck, bool extendedState)
        {
            this.fixture = fixture; this.samples = samples; this.valueIndex = valueIndex; this.refresh = refresh;
            this.rendererMode = rendererMode;
            this.captureBatch = captureBatch; this.warmupCount = warmupCount; this.measuredCount = measuredCount;
            this.abbaCycles = abbaCycles; this.style = style;
            this.referenceSettings = referenceSettings;
            this.linearOutput = linearOutput;
            this.sequence = sequence;
            this.adaptive = adaptive;
            this.extendedState = extendedState;
            acceleration = rendererMode is "hierarchy" or "adaptive-hierarchy" ? 1
                : rendererMode is "distance" or "adaptive-distance" ? 2 : 0;
            Type renderer = assembly.GetType("Nuclei4.GpuDensityFieldD3DRenderer", true);
            rendererType = renderer;
            frameType = Assembly.Load("Nuclei4.Display.Abstractions").GetType("Nuclei4.GpuDensityFieldPreviewFrame", true);
            draw = renderer.GetMethod("TryDraw", new[] { typeof(Guid), typeof(DrawEventArgs), frameType })
                ?? throw new MissingMethodException(renderer.FullName, "TryDraw(Guid, DrawEventArgs, GpuDensityFieldPreviewFrame)");
            unregister = renderer.GetMethod("Unregister");
            getD3D = assembly.GetType("Nuclei4.RhinoWipD3DPreviewProbe", true).GetMethod("TryGetRhinoD3D");
            if (referenceSettings.Grid > 0)
            {
                drawReference = renderer.GetMethod("TryDrawReference", BindingFlags.Static | BindingFlags.NonPublic)
                    ?? throw new MissingMethodException(renderer.FullName, "TryDrawReference");
            }
            if (adaptive != null)
            {
                drawAdaptive = renderer.GetMethod("TryDrawAdaptive", BindingFlags.Static | BindingFlags.NonPublic)
                    ?? throw new MissingMethodException(renderer.FullName, "TryDrawAdaptive");
                getAdaptiveTexture = renderer.GetMethod("GetAdaptiveTileTexture", BindingFlags.Static | BindingFlags.NonPublic)
                    ?? throw new MissingMethodException(renderer.FullName, "GetAdaptiveTileTexture");
            }
            if (reportHierarchy)
                getHierarchyTextures = renderer.GetMethod("GetHierarchyTextures", BindingFlags.Static | BindingFlags.NonPublic)
                    ?? throw new MissingMethodException(renderer.FullName, "GetHierarchyTextures");
            if (reportDistance)
                getDistanceTextures = renderer.GetMethod("GetDistanceTextures", BindingFlags.Static | BindingFlags.NonPublic)
                    ?? throw new MissingMethodException(renderer.FullName, "GetDistanceTextures");
            if (cacheCheck)
            {
                drawOnViewport = renderer.GetMethod("TryDrawAdaptiveViewport", BindingFlags.Static | BindingFlags.NonPublic)
                    ?? throw new MissingMethodException(renderer.FullName, "TryDrawAdaptiveViewport");
                getCacheStamp = renderer.GetMethod("GetAdaptiveCacheStamp", BindingFlags.Static | BindingFlags.NonPublic)
                    ?? throw new MissingMethodException(renderer.FullName, "GetAdaptiveCacheStamp");
            }
            if (rendererMode.StartsWith("host-", StringComparison.Ordinal))
            {
                var configure = renderer.GetMethod("ConfigureAdaptiveProbe", BindingFlags.Static | BindingFlags.NonPublic)
                    ?? throw new MissingMethodException(renderer.FullName, "ConfigureAdaptiveProbe");
                getProbeRoutes = renderer.GetMethod("GetAdaptiveProbeRoutes", BindingFlags.Static | BindingFlags.NonPublic)
                    ?? throw new MissingMethodException(renderer.FullName, "GetAdaptiveProbeRoutes");
                configure.Invoke(null, new object[] { 0, rendererMode == "host-fallback" });
            }
            newRendererField = frameType.GetField("UseNewRenderer");
            if ((rendererMode is "new" or "toggle" || abbaCycles > 0) && newRendererField == null)
                throw new InvalidOperationException("Requested new renderer, but this assembly has no UseNewRenderer field.");
        }

        protected override void CalculateBoundingBox(CalculateBoundingBoxEventArgs e) => e.IncludeBoundingBox(fixture.Bounds);
        protected override void PostDrawObjects(DrawEventArgs e)
        {
            try
            {
                object[] pointers = { e.Display, e.Viewport, IntPtr.Zero, IntPtr.Zero };
                if (!(bool)getD3D.Invoke(null, pointers)) throw new InvalidOperationException("Rhino D3D context unavailable.");
                if (frame == null) CreateFrame((IntPtr)pointers[2], (IntPtr)pointers[3]);
                if (context.NativePointer != (IntPtr)pointers[3])
                    throw new InvalidOperationException("Rhino changed D3D contexts during this fixture; refusing cross-context timing.");
                if (captureBatch && e.Display.IsInViewCapture) DrawCaptureBatch(e);
                else DrawOnce(e);
            }
            catch (Exception error) { Errors.Add(error.ToString()); }
        }

        void DrawCaptureBatch(DrawEventArgs e)
        {
            if (abbaCycles > 0)
            {
                if (abbaCaptureExecuted)
                    throw new InvalidOperationException("ABBA requires one untiled capture callback; refusing to merge multiple callbacks into one benchmark.");
                abbaCaptureExecuted = true;
                MethodInfo tilingMethod = e.Display.GetType().GetMethod("IsInTiledDraw");
                object[] tiling = { Size.Empty, Rectangle.Empty };
                if (tilingMethod == null || (bool)tilingMethod.Invoke(e.Display, tiling))
                    throw new InvalidOperationException("ABBA requires a verified untiled capture.");
            }
            var renderTargets = new ID3D11RenderTargetView[8];
            context.OMGetRenderTargets(renderTargets.Length, renderTargets, out ID3D11DepthStencilView depth);
            try
            {
                if (renderTargets[0] == null) throw new InvalidOperationException("Capture has no color target.");
                using ID3D11Resource resource = renderTargets[0].Resource;
                using ID3D11Texture2D output = resource.QueryInterface<ID3D11Texture2D>();
                ID3D11Device device = fixtureDevice;
                Texture2DDescription description = output.Description;
                // Rhino may supply an MSAA target; D3D11 requires render-target
                // binding on an MSAA copy texture even when we only copy into it.
                description.BindFlags = BindFlags.RenderTarget;
                description.Usage = ResourceUsage.Default;
                description.CPUAccessFlags = CpuAccessFlags.None;
                description.MiscFlags = ResourceOptionFlags.None;
                using ID3D11Texture2D background = device.CreateTexture2D(description);
                context.CopyResource(background, output);
                if (sequence != null)
                {
                    for (int index = 0; index < sequence.Length; index++)
                    {
                        VolumeFixture next = sequence[index];
                        context.UpdateSubresource(next.Density, density, 0, next.Metadata.Width * 16);
                        context.UpdateSubresource(next.Gradient, gradient, 0, next.Metadata.Width * 8);
                        Set("Version", ++version);
                        context.CopyResource(output, background);
                        Phase = "sequence-frame";
                        DrawOnce(e);
                        string path = index == sequence.Length - 1 ? linearOutput
                            : Path.ChangeExtension(linearOutput, $"frame{index}.rgba32f");
                        CaptureLinear(e, renderTargets, depth, path);
                        SequenceEvents.Add(new { index, version, path,
                            densitySha256 = Convert.ToHexString(SHA256.HashData(next.Density)),
                            gradientSha256 = Convert.ToHexString(SHA256.HashData(next.Gradient)) });
                    }
                }
                else if (abbaCycles > 0)
                {
                    for (int batch = 0; batch < abbaCycles * 4; batch++)
                    {
                        activeBatch = batch;
                        rendererOverride = batch % 4 == 1 || batch % 4 == 2;
                        Console.WriteLine("ABBA batch " + (batch + 1) + "/" + (abbaCycles * 4)
                            + ": " + (rendererOverride.Value ? "new" : "original"));
                        for (int iteration = 0; iteration < warmupCount + measuredCount; iteration++)
                        {
                            activeBatchDraw = iteration;
                            context.CopyResource(output, background);
                            Phase = iteration < warmupCount ? "controlled-capture-warmup" : "controlled-capture-measured";
                            DrawOnce(e);
                        }
                        WaitForBatchCompletion();
                    }
                    activeBatch = -1;
                    activeBatchDraw = -1;
                    rendererOverride = false;
                    Phase = "capture-final-image";
                    context.CopyResource(output, background);
                    DrawOnce(e);
                }
                else
                {
                    for (int iteration = 0; iteration < warmupCount + measuredCount + 1; iteration++)
                    {
                        // Preserve the original framebuffer rather than accumulating translucent
                        // copies of the test volume. This GPU copy precedes the start timestamp.
                        context.CopyResource(output, background);
                        Phase = iteration < warmupCount ? "controlled-capture-warmup"
                            : iteration < warmupCount + measuredCount ? "controlled-capture-measured" : "capture-final-image";
                        DrawOnce(e);
                    }
                }
                if (sequence == null && linearOutput != null) CaptureLinear(e, renderTargets, depth, linearOutput);
                if (drawOnViewport != null) CheckAdaptiveCache(e, output, description);
            }
            finally
            {
                foreach (var target in renderTargets) target?.Dispose();
                depth?.Dispose();
            }
        }

        void CheckAdaptiveCache(DrawEventArgs e, ID3D11Texture2D output, Texture2DDescription description)
        {
            RhinoViewport second = RhinoDoc.ActiveDoc.Views.GetViewList(ViewTypeFilter.Model)
                .Select(view => view.ActiveViewport).FirstOrDefault(viewport => viewport.Id != e.Viewport.Id);
            if (second == null) throw new InvalidOperationException("The cache check requires a second Rhino viewport.");
            Guid otherSource = Guid.NewGuid();
            FieldInfo valueField = frameType.GetField("ValueIndex");
            FieldInfo thresholdField = frameType.GetField("MaximumThreshold");
            int previousValue = (int)valueField.GetValue(frame);
            float previousThreshold = (float)thresholdField.GetValue(frame);
            using var finalImage = fixtureDevice.CreateTexture2D(description);
            context.CopyResource(finalImage, output);

            long[] DrawAndRead(Guid source, RhinoViewport viewport)
            {
                string state = DrawState(context);
                if (!(bool)drawOnViewport.Invoke(null, new object[] { source, e.Display, viewport, frame,
                    adaptive.Grid, adaptive.VoxelSpacing, adaptive.VariationTolerance, adaptive.AllBricks, false, acceleration }))
                    throw new InvalidOperationException("The adaptive cache diagnostic draw failed.");
                if (DrawState(context) != state) throw new InvalidOperationException("The adaptive cache draw changed host bindings.");
                return (long[])getCacheStamp.Invoke(null, new object[] { source, viewport.Id })
                    ?? throw new InvalidOperationException("Missing adaptive cache stamp.");
            }

            try
            {
                long[] original = DrawAndRead(id, e.Viewport);
                long[] repeat = DrawAndRead(id, e.Viewport);
                long[] secondSource = DrawAndRead(otherSource, e.Viewport);
                long[] secondViewport = DrawAndRead(id, second);
                valueField.SetValue(frame, previousValue == 7 ? 8 : 7);
                long[] switchedField = DrawAndRead(id, e.Viewport);
                thresholdField.SetValue(frame, previousThreshold == 0.75f ? 0.8f : 0.75f);
                long[] switchedThreshold = DrawAndRead(id, e.Viewport);
                long[] unaffectedSource = (long[])getCacheStamp.Invoke(null, new object[] { otherSource, e.Viewport.Id });
                bool reusedPaused = original.SequenceEqual(repeat);
                bool isolatedSource = secondSource[2] != original[2] && secondSource.SequenceEqual(unaffectedSource);
                bool isolatedViewport = secondViewport[2] != original[2] && secondViewport[0] == original[0];
                bool fieldInvalidated = switchedField[0] > original[0] && switchedField[1] > original[1];
                bool thresholdInvalidated = switchedThreshold[0] == switchedField[0] && switchedThreshold[1] > switchedField[1];
                bool resized = true, released = true;
                if (extendedState)
                {
                    var rasters = context.RSGetViewports<Vortice.Mathematics.Viewport>();
                    var full = rasters.Single();
                    var oldDescriptor = ((ID3D11Texture2D)getAdaptiveTexture.Invoke(null, new object[] { id, e.Viewport.Id })).Description;
                    try
                    {
                        context.RSSetViewport(new Vortice.Mathematics.Viewport(full.X, full.Y,
                            full.Width - 17, full.Height - 17, full.MinDepth, full.MaxDepth));
                        DrawAndRead(id, e.Viewport);
                        var descriptor = ((ID3D11Texture2D)getAdaptiveTexture.Invoke(null, new object[] { id, e.Viewport.Id })).Description;
                        resized = descriptor.Width == (int)Math.Ceiling((full.Width - 17) / 16.0)
                            && descriptor.Height == (int)Math.Ceiling((full.Height - 17) / 16.0)
                            && descriptor.Width < oldDescriptor.Width && descriptor.Height < oldDescriptor.Height;
                    }
                    finally { context.RSSetViewports(rasters); }
                    unregister.Invoke(null, new object[] { id });
                    released = getCacheStamp.Invoke(null, new object[] { id, e.Viewport.Id }) == null;
                }
                CacheCheckPassed = reusedPaused && isolatedSource && isolatedViewport && fieldInvalidated && thresholdInvalidated
                    && resized && released;
                AdaptiveCache = new { reusedPaused, isolatedSource, isolatedViewport, fieldInvalidated, thresholdInvalidated,
                    firstViewport = e.Viewport.Id, secondViewport = second.Id, original, repeat, secondSource,
                    viewStamp = secondViewport, switchedField, switchedThreshold, unaffectedSource, resized, released };
            }
            finally
            {
                valueField.SetValue(frame, previousValue);
                thresholdField.SetValue(frame, previousThreshold);
                unregister.Invoke(null, new object[] { otherSource });
                context.CopyResource(output, finalImage);
            }
        }

        void CaptureLinear(DrawEventArgs e, ID3D11RenderTargetView[] hostTargets, ID3D11DepthStencilView depth, string outputPath)
        {
            MethodInfo tiling = e.Display.GetType().GetMethod("IsInTiledDraw");
            var rasters = context.RSGetViewports<Vortice.Mathematics.Viewport>();
            if (tiling == null || (bool)tiling.Invoke(e.Display, new object[] { Size.Empty, Rectangle.Empty })
                || rasters.Length != 1 || rasters[0].X != 0 || rasters[0].Y != 0)
                throw new InvalidOperationException("Linear capture requires an untiled, origin-aligned raster.");
            int width = checked((int)rasters[0].Width), height = checked((int)rasters[0].Height);
            int grid = referenceSettings.RasterGrid;
            if (width % grid != 0 || height % grid != 0)
                throw new InvalidOperationException("The actual raster dimensions do not match the reference grid.");
            using var target = fixtureDevice.CreateTexture2D(new Texture2DDescription(
                Format.R32G32B32A32_Float, width, height, 1, 1, BindFlags.RenderTarget));
            using var view = fixtureDevice.CreateRenderTargetView(target);
            using var staging = fixtureDevice.CreateTexture2D(new Texture2DDescription(
                Format.R32G32B32A32_Float, width, height, 1, 1, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
            Phase = "linear-reference";
            int passesPerAxis = Math.Max(1, referenceSettings.Grid / grid);
            int resolvedWidth = width / grid;
            float[] resolved = new float[checked(resolvedWidth * (height / grid) * 4)];
            float[] row = new float[width * 4];
            float weight = 1.0f / (grid * grid * passesPerAxis * passesPerAxis);
            try
            {
                context.OMSetRenderTargets(view, null);
                for (int subY = 0; subY < passesPerAxis; subY++)
                    for (int subX = 0; subX < passesPerAxis; subX++)
                    {
                        float offsetX = (subX + 0.5f) / passesPerAxis - 0.5f;
                        float offsetY = (subY + 0.5f) / passesPerAxis - 0.5f;
                        context.ClearRenderTargetView(view, new Vortice.Mathematics.Color4(0, 0, 0, 0));
                        DrawOnce(e, offsetX, offsetY);

                        context.OMSetRenderTargets(hostTargets, depth);
                        context.CopyResource(staging, target);
                        var mapped = context.Map(staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
                        try
                        {
                            for (int y = 0; y < height; y++)
                            {
                                Marshal.Copy(mapped.DataPointer + y * mapped.RowPitch, row, 0, row.Length);
                                int outputRow = y / grid * resolvedWidth;
                                for (int x = 0; x < width; x++)
                                    for (int channel = 0; channel < 4; channel++)
                                        resolved[(outputRow + x / grid) * 4 + channel] += row[x * 4 + channel] * weight;
                            }
                        }
                        finally { context.Unmap(staging, 0); }
                        context.OMSetRenderTargets(view, null);
                    }
            }
            finally { context.OMSetRenderTargets(hostTargets, depth); }

            using var output = new FileStream(outputPath, FileMode.CreateNew);
            output.Write(MemoryMarshal.AsBytes(resolved.AsSpan()));
        }

        void WaitForBatchCompletion()
        {
            using ID3D11Query completed = fixtureDevice.CreateQuery(new QueryDescription(QueryType.Event, QueryFlags.None));
            context.End(completed);
            context.Flush();
            var wait = Stopwatch.StartNew();
            while (wait.ElapsedMilliseconds < 30000)
            {
                if (context.GetData(completed, out int finished) && finished != 0) return;
                Thread.Yield();
            }
            throw new TimeoutException("ABBA batch did not complete on the GPU within 30 seconds.");
        }

        void DrawOnce(DrawEventArgs e, float offsetX = 0.0f, float offsetY = 0.0f)
        {
            if (rendererMode == "host-unsupported-raster")
            {
                var previous = context.RSGetViewports<Vortice.Mathematics.Viewport>();
                if (previous.Length != 1) throw new InvalidOperationException("The raster challenge requires one initial viewport.");
                var original = previous[0];
                var second = new Vortice.Mathematics.Viewport(original.X + original.Width / 2.0f, original.Y,
                    original.Width / 2.0f, original.Height, original.MinDepth, original.MaxDepth);
                try
                {
                    context.RSSetViewports(new[] { original, second });
                    DrawAtRaster(e, offsetX, offsetY);
                }
                finally { context.RSSetViewports(previous); }
                return;
            }
            if (adaptive == null || (adaptive.RasterX == 0 && adaptive.RasterY == 0))
            {
                DrawAtRaster(e, offsetX, offsetY);
                return;
            }

            var rasters = context.RSGetViewports<Vortice.Mathematics.Viewport>();
            if (rasters.Length != 1 || rasters[0].Width <= adaptive.RasterX || rasters[0].Height <= adaptive.RasterY)
                throw new InvalidOperationException("The raster offset must lie in the sole capture viewport.");
            var full = rasters[0];
            try
            {
                context.RSSetViewport(new Vortice.Mathematics.Viewport(full.X + adaptive.RasterX, full.Y + adaptive.RasterY,
                    full.Width - adaptive.RasterX, full.Height - adaptive.RasterY, full.MinDepth, full.MaxDepth));
                DrawAtRaster(e, offsetX, offsetY);
            }
            finally { context.RSSetViewports(rasters); }
        }

        void DrawAtRaster(DrawEventArgs e, float offsetX, float offsetY)
        {
                using var sliceChallenge = new ConstantBufferSliceChallenge(context, sliceChallengeBuffer, extendedState);
                using var resourceChallenge = extendedState ? new ResourceChallenge(context, sentinelSrv, sentinelUav) : null;
                if (refresh && sequence == null) Set("Version", ++version);
                ID3D11Device device = fixtureDevice;
                bool useNewRenderer = rendererOverride ?? (rendererMode == "new" || getProbeRoutes != null
                    || rendererMode == "toggle" && (timings.Count % 2 == 1));
                newRendererField?.SetValue(frame, useNewRenderer);
                long newSequenceBefore = useNewRenderer ? NewRendererUseSequence() : 0;
                string stateBefore = DrawState(context);
                var pending = new PendingTiming(device, Phase, timings.Count, e.Display.IsInViewCapture, useNewRenderer,
                    activeBatch, activeBatchDraw);
                timings.Add(pending);
                context.Begin(pending.Disjoint); context.End(pending.Start);
                try
                {
                    bool drawn;
                    if (drawAdaptive != null)
                        drawn = (bool)drawAdaptive.Invoke(null, new object[]
                            { id, e, frame, adaptive.Grid, adaptive.VoxelSpacing, adaptive.VariationTolerance,
                                adaptive.AllBricks, adaptive.ForceNative, acceleration });
                    else if (drawReference != null)
                        drawn = (bool)drawReference.Invoke(null, new object[]
                            { id, e, frame, referenceSettings.VoxelSpacing, offsetX, offsetY,
                                rendererMode is "flat" or "hierarchy" or "distance", referenceSettings.SampleIds, acceleration });
                    else
                        drawn = (bool)draw.Invoke(null, new[] { (object)id, e, frame });
                    if (drawn) SuccessfulDraws++;
                    else throw new InvalidOperationException("Requested volume renderer returned false.");
                }
                finally { context.End(pending.End); context.End(pending.Disjoint); }
                long newSequenceAfter = useNewRenderer ? NewRendererUseSequence() : 0;
                bool newRendererActive = useNewRenderer && newSequenceAfter > newSequenceBefore;
                string actualRoute = drawReference != null || drawAdaptive != null ? rendererMode : newRendererActive ? "new" : "baseline";
                if (getProbeRoutes != null)
                {
                    var routes = (Dictionary<Guid, string>)getProbeRoutes.Invoke(null, null);
                    routes.TryGetValue(id, out actualRoute);
                    string expected = rendererMode == "host-adaptive" ? "adaptive"
                        : rendererMode == "host-missing-gradient" ? "existing" : "existing-fallback";
                    bool expectFast = rendererMode is "host-missing-gradient" or "host-fallback";
                    if (actualRoute != expected || newRendererActive != expectFast)
                        Errors.Add("Unexpected staged host route: " + actualRoute);
                }
                else if (useNewRenderer && !newRendererActive)
                    Errors.Add("New renderer requested, but no successful reduced-target use occurred; fallback is not a pass.");
                string stateAfter = DrawState(context);
                if (stateBefore != stateAfter)
                    Errors.Add("D3D state changed across TryDraw: before=" + stateBefore + " after=" + stateAfter);
                MethodInfo tilingMethod = e.Display.GetType().GetMethod("IsInTiledDraw");
                object[] tiling = { Size.Empty, Rectangle.Empty };
                bool? tiled = tilingMethod == null ? null : (bool)tilingMethod.Invoke(e.Display, tiling);
                Events.Add(new { phase = Phase, batch = activeBatch, batchDraw = activeBatchDraw, useNewRenderer,
                    subpixelOffset = drawReference != null ? new[] { offsetX, offsetY } : null,
                    actualRoute,
                    newRendererActive, stateRestored = stateBefore == stateAfter, viewportWidth = e.Viewport.Size.Width, viewportHeight = e.Viewport.Size.Height,
                    e.Display.IsInViewCapture, e.Display.IsPrinting,
                    raster = context.RSGetViewports<Vortice.Mathematics.Viewport>().Select(v => new { v.Width, v.Height, v.X, v.Y }).ToArray(),
                    projection = e.Display.GetOpenGLWorldToClip(true), tiled, fullSize = tiling[0], tile = tiling[1] });
                if (adaptive?.ReportTiles == true && Phase == "capture-final-image")
                    AdaptiveTiles = ReadAdaptiveTiles(e);
                if (getHierarchyTextures != null && Phase == "capture-final-image")
                    Hierarchy = ReadHierarchy();
                if (getDistanceTextures != null && Phase == "capture-final-image")
                    Distance = ReadDistance();
        }

        object ReadHierarchy()
        {
            var textures = (ID3D11Texture2D[])getHierarchyTextures.Invoke(null, new object[] { id });
            if (textures == null || textures.Length != 2)
                throw new InvalidOperationException("The selected renderer did not expose both occupancy levels.");
            VolumeMetadata m = fixture.Metadata;
            int x = (m.ResX + 2) / 4, y = (m.ResY + 2) / 4, z = (m.ResZ + 2) / 4;
            return new { leaves = ReadFloatMetadata(textures[0], x, y, z, m.AtlasColumns),
                parents = ReadFloatMetadata(textures[1], (x + 3) / 4, (y + 3) / 4, (z + 3) / 4, m.AtlasColumns) };
        }

        object ReadDistance()
        {
            var textures = (ID3D11Texture2D[])getDistanceTextures.Invoke(null, new object[] { id });
            if (textures == null || textures.Length != 2)
                throw new InvalidOperationException("The selected renderer did not expose the leaf and distance grids.");
            VolumeMetadata m = fixture.Metadata;
            int x = (m.ResX + 2) / 4, y = (m.ResY + 2) / 4, z = (m.ResZ + 2) / 4;
            var description = textures[1].Description;
            return new { leaves = ReadFloatMetadata(textures[0], x, y, z, m.AtlasColumns),
                distances = ReadFloatMetadata(textures[1], x, y, z, m.AtlasColumns),
                initializationPasses = 1, propagationPasses = 8, maxDistance = 8,
                pingPongBytes = 2 * description.Width * description.Height * sizeof(float) };
        }

        object ReadFloatMetadata(ID3D11Texture2D texture, int xSize, int ySize, int zSize, int columns)
        {
            var description = texture.Description;
            int width = description.Width, height = description.Height;
            if (description.Format != Format.R32_Float) throw new InvalidOperationException("Unexpected brick metadata format.");
            using var staging = fixtureDevice.CreateTexture2D(new Texture2DDescription(
                Format.R32_Float, width, height, 1, 1, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
            context.CopyResource(staging, texture);
            var mapped = context.Map(staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
            float[] atlas = new float[width * height];
            try
            {
                for (int y = 0; y < height; y++) Marshal.Copy(mapped.DataPointer + y * mapped.RowPitch, atlas, y * width, width);
            }
            finally { context.Unmap(staging, 0); }
            float[] values = new float[checked(xSize * ySize * zSize)];
            for (int z = 0; z < zSize; z++)
                for (int y = 0; y < ySize; y++)
                    Array.Copy(atlas, (z / columns * ySize + y) * width + (z % columns) * xSize,
                        values, (z * ySize + y) * xSize, xSize);
            return new { xSize, ySize, zSize, values };
        }

        object ReadAdaptiveTiles(DrawEventArgs e)
        {
            var texture = (ID3D11Texture2D)getAdaptiveTexture.Invoke(null, new object[] { id, e.Viewport.Id });
            if (texture == null) throw new InvalidOperationException("Adaptive draw did not produce its tile texture.");
            var description = texture.Description;
            var raster = context.RSGetViewports<Vortice.Mathematics.Viewport>().Single();
            int width = description.Width, height = description.Height;
            using var staging = fixtureDevice.CreateTexture2D(new Texture2DDescription(
                Format.R32_UInt, width, height, 1, 1, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
            context.CopyResource(staging, texture);
            var mapped = context.Map(staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
            int[] mask = new int[width * height];
            try
            {
                for (int y = 0; y < height; y++) Marshal.Copy(mapped.DataPointer + y * mapped.RowPitch, mask, y * width, width);
            }
            finally { context.Unmap(staging, 0); }
            int flagged = mask.Count(value => value != 0);
            int pixels = 0;
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    if (mask[y * width + x] != 0)
                        pixels += Math.Min(16, (int)raster.Width - x * 16) * Math.Min(16, (int)raster.Height - y * 16);
            Transform matrix = e.Viewport.GetTransform(CoordinateSystem.World, CoordinateSystem.Screen);
            return new { width, height, mask, flagged, flaggedFraction = flagged / (double)mask.Length,
                extraRays = pixels * adaptive.Grid * adaptive.Grid,
                coarseRays = mask.All(value => value == 16 || value == 32)
                    ? 0 : (int)Math.Ceiling(raster.Width / 2) * (int)Math.Ceiling(raster.Height / 2),
                worldToScreen = new[] { matrix.M00, matrix.M01, matrix.M02, matrix.M03,
                    matrix.M10, matrix.M11, matrix.M12, matrix.M13,
                    matrix.M20, matrix.M21, matrix.M22, matrix.M23,
                    matrix.M30, matrix.M31, matrix.M32, matrix.M33 } };
        }

        long NewRendererUseSequence()
        {
            const BindingFlags privateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
            object singleton = rendererType.GetField("instance", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null);
            if (singleton == null) return 0;
            var views = rendererType.GetField("sharedTextureViews", privateInstance)?.GetValue(singleton) as System.Collections.IDictionary;
            object view = views?[id];
            if (view == null) return 0;
            object helper = view.GetType().GetField("newRenderer", privateInstance)?.GetValue(view);
            return helper == null ? 0 : (long)(helper.GetType().GetField("useSequence", privateInstance)?.GetValue(helper) ?? 0L);
        }

        sealed class ConstantBufferSliceChallenge : IDisposable
        {
            readonly ID3D11DeviceContext1 context;
            readonly ID3D11Buffer[] original, vertex, compute;
            readonly int[] first, count, vsFirst, vsCount, csFirst, csCount;
            readonly int firstSlot;
            public ConstantBufferSliceChallenge(ID3D11DeviceContext1 context, ID3D11Buffer challenge, bool extended)
            {
                this.context = context;
                firstSlot = extended ? 0 : 1;
                int size = extended ? 2 : 1;
                original = new ID3D11Buffer[size];
                first = new int[size]; count = new int[size];
                context.PSGetConstantBuffers1(firstSlot, size, original, first, count);
                if (!extended)
                {
                    context.PSSetConstantBuffers1(1, new[] { challenge }, new[] { 16 }, new[] { 16 });
                    return;
                }
                vertex = new ID3D11Buffer[1]; vsFirst = new int[1]; vsCount = new int[1];
                compute = new ID3D11Buffer[2]; csFirst = new int[2]; csCount = new int[2];
                context.VSGetConstantBuffers1(0, 1, vertex, vsFirst, vsCount);
                context.CSGetConstantBuffers1(0, 2, compute, csFirst, csCount);
                context.VSSetConstantBuffers1(0, new[] { challenge }, new[] { 16 }, new[] { 16 });
                context.PSSetConstantBuffers1(0, new[] { challenge, challenge }, new[] { 32, 16 }, new[] { 16, 16 });
                context.CSSetConstantBuffers1(0, new[] { challenge, challenge }, new[] { 16, 32 }, new[] { 16, 16 });
            }
            public void Dispose()
            {
                context.PSSetConstantBuffers1(firstSlot, original, first, count);
                foreach (var buffer in original) buffer?.Dispose();
                if (vertex == null) return;
                context.VSSetConstantBuffers1(0, vertex, vsFirst, vsCount);
                context.CSSetConstantBuffers1(0, compute, csFirst, csCount);
                foreach (var buffer in vertex) buffer?.Dispose();
                foreach (var buffer in compute) buffer?.Dispose();
            }
        }

        sealed class ResourceChallenge : IDisposable
        {
            readonly ID3D11DeviceContext1 context;
            readonly ID3D11ShaderResourceView[] pixel = new ID3D11ShaderResourceView[2];
            readonly ID3D11ShaderResourceView[] compute = new ID3D11ShaderResourceView[4];
            readonly ID3D11UnorderedAccessView[] uav = new ID3D11UnorderedAccessView[1];

            public ResourceChallenge(ID3D11DeviceContext1 context, ID3D11ShaderResourceView srv, ID3D11UnorderedAccessView output)
            {
                this.context = context;
                context.PSGetShaderResources(6, pixel);
                context.CSGetShaderResources(0, compute);
                context.CSGetUnorderedAccessViews(0, 1, uav);
                context.PSSetShaderResource(6, srv);
                context.PSSetShaderResource(7, srv);
                context.CSSetShaderResource(0, srv);
                context.CSSetShaderResource(3, srv);
                context.CSSetUnorderedAccessView(0, output, -1);
            }

            public void Dispose()
            {
                context.PSSetShaderResources(6, pixel);
                context.CSSetShaderResources(0, compute);
                context.CSSetUnorderedAccessView(0, uav[0], -1);
                foreach (var view in pixel) view?.Dispose();
                foreach (var view in compute) view?.Dispose();
                uav[0]?.Dispose();
            }
        }

        // Read back touched bindings before and after the draw. COM getters add references;
        // release those immediately and keep only stable native identities for comparison.
        static string DrawState(ID3D11DeviceContext1 context)
        {
            var targets = new ID3D11RenderTargetView[8];
            context.OMGetRenderTargets(targets.Length, targets, out ID3D11DepthStencilView depth);
            var buffers = new ID3D11Buffer[2];
            var firstConstant = new int[2];
            var constantCount = new int[2];
            context.PSGetConstantBuffers1(0, 2, buffers, firstConstant, constantCount);
            var vertexBuffers = new ID3D11Buffer[1];
            var vertexFirst = new int[1]; var vertexCount = new int[1];
            context.VSGetConstantBuffers1(0, 1, vertexBuffers, vertexFirst, vertexCount);
            var computeBuffers = new ID3D11Buffer[2];
            var computeFirst = new int[2]; var computeCount = new int[2];
            context.CSGetConstantBuffers1(0, 2, computeBuffers, computeFirst, computeCount);
            var computeResources = new ID3D11ShaderResourceView[4];
            context.CSGetShaderResources(0, computeResources);
            var computeOutputs = new ID3D11UnorderedAccessView[1];
            context.CSGetUnorderedAccessViews(0, 1, computeOutputs);
            int classCount = 0;
            context.CSGetShader(out var computeShader, null, ref classCount);
            var resources = new ID3D11ShaderResourceView[8];
            context.PSGetShaderResources(0, resources);
            var samplers = new ID3D11SamplerState[2];
            context.PSGetSamplers(0, samplers);
            using var blend = context.OMGetBlendState();
            using var rasterizer = context.RSGetState();
            using var pixelShader = context.PSGetShader();
            using var vertexShader = context.VSGetShader();
            try
            {
                return JsonSerializer.Serialize(new
                {
                    targets = targets.Select(v => v?.NativePointer.ToInt64() ?? 0).ToArray(),
                    depth = depth?.NativePointer.ToInt64() ?? 0,
                    buffers = buffers.Select(v => v?.NativePointer.ToInt64() ?? 0).ToArray(),
                    firstConstant, constantCount,
                    vertexBuffers = vertexBuffers.Select(v => v?.NativePointer.ToInt64() ?? 0).ToArray(),
                    vertexFirst, vertexCount,
                    computeBuffers = computeBuffers.Select(v => v?.NativePointer.ToInt64() ?? 0).ToArray(),
                    computeFirst, computeCount,
                    computeResources = computeResources.Select(v => v?.NativePointer.ToInt64() ?? 0).ToArray(),
                    computeOutputs = computeOutputs.Select(v => v?.NativePointer.ToInt64() ?? 0).ToArray(),
                    computeShader = computeShader?.NativePointer.ToInt64() ?? 0,
                    resources = resources.Select(v => v?.NativePointer.ToInt64() ?? 0).ToArray(),
                    samplers = samplers.Select(v => v?.NativePointer.ToInt64() ?? 0).ToArray(),
                    blend = blend?.NativePointer.ToInt64() ?? 0,
                    rasterizer = rasterizer?.NativePointer.ToInt64() ?? 0,
                    pixelShader = pixelShader?.NativePointer.ToInt64() ?? 0,
                    vertexShader = vertexShader?.NativePointer.ToInt64() ?? 0,
                    viewports = context.RSGetViewports<Vortice.Mathematics.Viewport>()
                        .Select(v => new { v.X, v.Y, v.Width, v.Height, v.MinDepth, v.MaxDepth }).ToArray()
                });
            }
            finally
            {
                foreach (var target in targets) target?.Dispose();
                depth?.Dispose();
                foreach (var buffer in buffers) buffer?.Dispose();
                foreach (var buffer in vertexBuffers) buffer?.Dispose();
                foreach (var buffer in computeBuffers) buffer?.Dispose();
                foreach (var view in computeResources) view?.Dispose();
                foreach (var view in computeOutputs) view?.Dispose();
                computeShader?.Dispose();
                foreach (var resource in resources) resource?.Dispose();
                foreach (var sampler in samplers) sampler?.Dispose();
            }
        }

        void Set(string name, object value) => frameType.GetField(name).SetValue(frame, value);
        unsafe void CreateFrame(IntPtr devicePointer, IntPtr contextPointer)
        {
            Marshal.AddRef(devicePointer); Marshal.AddRef(contextPointer);
            fixtureDevice = new ID3D11Device(devicePointer);
            ID3D11Device device = fixtureDevice;
            context = new ID3D11DeviceContext1(contextPointer);
            sliceChallengeBuffer = device.CreateBuffer(1024, BindFlags.ConstantBuffer,
                ResourceUsage.Default, CpuAccessFlags.None, ResourceOptionFlags.None, 0);
            using (var dxgiDevice = device.QueryInterface<IDXGIDevice>())
            using (var adapter = dxgiDevice.GetAdapter()) Adapter = adapter.Description.Description;
            VolumeMetadata m = fixture.Metadata;
            ID3D11Texture2D Texture(byte[] bytes, Format format, int bytesPerPixel)
            {
                var desc = new Texture2DDescription(format, m.Width, m.Height, 1, 1, BindFlags.ShaderResource,
                    ResourceUsage.Default, CpuAccessFlags.None, 1, 0, ResourceOptionFlags.Shared);
                fixed (byte* pointer = bytes)
                    return device.CreateTexture2D(desc, new[] { new SubresourceData((IntPtr)pointer, m.Width * bytesPerPixel, 0) });
            }
            density = Texture(fixture.Density, m.Channels == 4 ? Format.R32G32B32A32_Float : Format.R32_Float, m.Channels * 4);
            gradient = Texture(fixture.Gradient, Format.R16G16B16A16_Float, 8);
            if (extendedState)
            {
                sentinelSrv = device.CreateShaderResourceView(gradient);
                sentinelTexture = device.CreateTexture2D(new Texture2DDescription(Format.R32_UInt, 1, 1, 1, 1,
                    BindFlags.UnorderedAccess));
                sentinelUav = device.CreateUnorderedAccessView(sentinelTexture);
            }
            using var densityResource = density.QueryInterface<IDXGIResource>();
            using var gradientResource = gradient.QueryInterface<IDXGIResource>();
            frame = Activator.CreateInstance(frameType);
            Set("SharedHandle", densityResource.SharedHandle);
            Set("GradientSharedHandle", HasDynamicGradient(valueIndex) && style.VolumeRendererVersion == 2
                && rendererMode != "host-missing-gradient" ? gradientResource.SharedHandle : IntPtr.Zero);
            Set("Width", m.Width); Set("Height", m.Height); Set("ResX", m.ResX); Set("ResY", m.ResY); Set("ResZ", m.ResZ);
            Set("SourceResX", m.SourceResX > 0 ? m.SourceResX : m.ResX);
            Set("SourceResY", m.SourceResY > 0 ? m.SourceResY : m.ResY);
            Set("SourceResZ", m.SourceResZ > 0 ? m.SourceResZ : m.ResZ);
            Set("VoxelSize", m.VoxelSize); Set("AxisMode", 3); Set("AtlasColumns", m.AtlasColumns); Set("AtlasRows", m.AtlasRows);
            Set("ValueIndex", valueIndex); Set("UseCustomColor", style.UseCustomColor);
            Set("ColorR", style.ColorR); Set("ColorG", style.ColorG); Set("ColorB", style.ColorB); Set("ColorA", style.ColorA);
            Set("VolumeOpacity", style.VolumeOpacity); Set("VolumeContrast", style.VolumeContrast); Set("PreviewScale", style.PreviewScale);
            Set("MinimumThreshold", style.MinimumThreshold); Set("MaximumThreshold", style.MaximumThreshold);
            Set("VolumeSampleCount", samples); Set("VolumeRendererVersion", style.VolumeRendererVersion); Set("FancyRender", false);
            context.Flush();
        }

        public GpuSample[] ResolveTimings()
        {
            if (context == null) return Array.Empty<GpuSample>();
            context.Flush();
            var result = new List<GpuSample>();
            foreach (PendingTiming pending in timings)
            {
                var wait = Stopwatch.StartNew();
                ulong start = 0, end = 0;
                QueryDataTimestampDisjoint disjoint = default;
                bool ready = false;
                while (wait.ElapsedMilliseconds < 10000)
                {
                    ready = context.GetData(pending.Disjoint, out disjoint) && context.GetData(pending.Start, out start)
                        && context.GetData(pending.End, out end);
                    if (ready) break;
                    Thread.Yield();
                }
                bool valid = ready && !disjoint.Disjoint && disjoint.Frequency > 0 && end >= start;
                result.Add(new(pending.Phase, pending.Draw, pending.InCapture, pending.UseNewRenderer, valid,
                    valid ? (end - start) * 1000.0 / disjoint.Frequency : 0,
                    valid ? null : ready ? "Disjoint or invalid hardware timestamp interval" : "Timestamp completion timeout",
                    pending.Batch, pending.BatchDraw, drawReference == null && drawAdaptive == null && getProbeRoutes == null
                        ? null : rendererMode));
                if (!ready) break;
            }
            return result.ToArray();
        }

        public void Dispose()
        {
            Enabled = false; unregister?.Invoke(null, new object[] { id });
            foreach (PendingTiming pending in timings) pending.Dispose();
            sentinelUav?.Dispose(); sentinelTexture?.Dispose(); sentinelSrv?.Dispose();
            density?.Dispose(); gradient?.Dispose(); sliceChallengeBuffer?.Dispose(); context?.Dispose(); fixtureDevice?.Dispose();
        }

        sealed class PendingTiming : IDisposable
        {
            public readonly ID3D11Query Start, End, Disjoint;
            public readonly string Phase;
            public readonly int Draw;
            public readonly bool InCapture;
            public readonly bool UseNewRenderer;
            public readonly int Batch, BatchDraw;
            public PendingTiming(ID3D11Device device, string phase, int draw, bool capture, bool useNewRenderer,
                int batch = -1, int batchDraw = -1)
            {
                Phase = phase; Draw = draw; InCapture = capture; UseNewRenderer = useNewRenderer;
                Batch = batch; BatchDraw = batchDraw;
                Start = device.CreateQuery(new QueryDescription(QueryType.Timestamp, QueryFlags.None));
                End = device.CreateQuery(new QueryDescription(QueryType.Timestamp, QueryFlags.None));
                Disjoint = device.CreateQuery(new QueryDescription(QueryType.TimestampDisjoint, QueryFlags.None));
            }
            public void Dispose() { Start.Dispose(); End.Dispose(); Disjoint.Dispose(); }
        }
    }
}

