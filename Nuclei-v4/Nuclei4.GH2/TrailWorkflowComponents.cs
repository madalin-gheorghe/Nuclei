using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Grasshopper2.Components;
using Grasshopper2.Display;
using Grasshopper2.Doc;
using Grasshopper2.Parameters;
using Grasshopper2.UI;
using GrasshopperIO;
using Nuclei4;
using Rhino.Geometry;

namespace Nuclei4.GH2
{
    [IoId("2144bc9a-024c-49d7-a47e-4d1ac6db38ee")]
    public sealed class ParticleTrailSettings : NucleiGh2Component
    {
        public ParticleTrailSettings() : base(new Nomen("Particle Trail Settings", "Particle Trail Settings", "Nuclei", "Particles")) { }
        public ParticleTrailSettings(IReader reader) : base(reader) { }

        protected override void AddInputs(InputAdder adder)
        {
            adder.AddInteger("Trail Size", "trailSize", "Number of stored trail samples.", Gh2Input.Integer(5), Access.Item, Requirement.MayBeMissing);
        }

        protected override void AddOutputs(OutputAdder adder)
        {
            adder.AddText("Trail Settings", "trailSettings", "V4 particle trail settings.", Access.Twig);
        }

        protected override void Process(IDataAccess access)
        {
            access.GetItem(0, out int trailSize);
            access.SetTwig(0, new[] { "TrailSettings " + trailSize + " 1" }, null, null);
        }
    }

    [IoId("4d0e0a86-c904-4736-b303-a008c8e86719")]
    public sealed class ParticleTrailPreview : NucleiGh2Component
    {
        static readonly Color DefaultFreshColor = Color.FromArgb(255, 255, 0, 220);
        static readonly Color DefaultOldColor = Color.FromArgb(255, 0, 180, 255);
        ParticleTrailPreviewDisplayFrame frame;

        public ParticleTrailPreview() : base(new Nomen("Particle Trail Preview", "Particle Trail Preview", "Nuclei", "Preview"))
        {
            Gh2PlanarPreviewLayers.EnsureEnabled();
            DocumentChanged += OnDocumentChanged;
            DisplayChanged += OnDisplayChanged;
        }

        public ParticleTrailPreview(IReader reader) : base(Gh2ComponentNames.MatchPortName(reader, "in", 0, "Particle Group", "Particles"))
        {
            Gh2PlanarPreviewLayers.EnsureEnabled();
            DocumentChanged += OnDocumentChanged;
            DisplayChanged += OnDisplayChanged;
        }

        protected override void AddInputs(InputAdder adder)
        {
            adder.AddGeneric("Particles", "particles", "Particle group with solver trails.", Access.Item, Requirement.MayBeMissing);
            adder.AddNumber("Alpha", "alpha", "Trail opacity multiplier.", Gh2Input.Number(0.35), Access.Item, Requirement.MayBeMissing);
            adder.AddNumber("Depth Focus", "depth", "Camera-depth fading for 3D trail readability.", Gh2Input.Number(0.55), Access.Item, Requirement.MayBeMissing);
        }

        protected override void AddOutputs(OutputAdder adder) { }

        protected override void Process(IDataAccess access)
        {
            access.GetItem(0, out ParticleList particles);
            access.GetItem(1, out double alpha);
            access.GetItem(2, out double depthFocus);
            alpha = Clamp(alpha, 0, 1);
            depthFocus = Clamp(depthFocus, 0, 1);
            if (particles == null || Display == ObjectDisplay.Hidden)
            {
                ClearFrame();
                return;
            }

            GpuParticleTrailPreviewFrame gpu = particles.GetGpuTrailPreviewFrame();
            if (gpu != null && gpu.IsValid)
            {
                Color[] fresh;
                Color[] old;
                BuildPalettes(gpu, particles.Count > 0 ? particles[0].parentParticleGroup : null, out fresh, out old);
                bool planar = IsPlanar(gpu);
                frame = new ParticleTrailPreviewDisplayFrame
                {
                    GpuFrame = gpu,
                    FreshColors = fresh,
                    OldColors = old,
                    FreshColor = fresh.Length > 0 ? fresh[0] : DefaultFreshColor,
                    OldColor = old.Length > 0 ? old[0] : DefaultOldColor,
                    Alpha = alpha,
                    FadePower = 2.0,
                    DepthFocus = planar ? 0 : depthFocus,
                    IsPlanar = planar,
                    PlanarBackgroundPolygon = VoxelPlanarPreviewGeometry.CreateBackgroundPolygon(gpu.ResX, gpu.ResY, gpu.ResZ, gpu.VoxelSize),
                    ClippingBox = gpu.ClippingBox,
                    HasPoint = gpu.ClippingBox.IsValid
                };
                access.AddMessage(Message.Remark(gpu.ValidTrailCount + " samples",
                    "Number of valid GPU trail samples."));
                return;
            }

            frame = BuildCpuFrame(particles, alpha);
            ParticleTrailD3DRenderer.Unregister(InstanceId);
            if (frame?.CpuBatches != null && frame.CpuBatches.Length > 0)
            {
                int segmentCount = 0;
                foreach (CpuParticleTrailPreviewBatch batch in frame.CpuBatches)
                    if (batch?.Lines != null) segmentCount += batch.Lines.Length;
                access.AddMessage(Message.Remark(segmentCount + " CPU segments",
                    "Number of particle trail segments in the CPU preview."));
            }
            else
            {
                access.AddMessage(Message.Remark("No trail", "No valid particle trail segments are available."));
            }
        }

        public override bool DisplayCapable => true;

        public override BoundingBox DisplayBounds() => frame?.ClippingBox ?? BoundingBox.Empty;

        public override void DisplayFaces(Rhino.Display.DisplayPipeline pipeline, Guises guises, ref BoundingBox bounds)
        {
            bounds = DisplayBounds();
            if (HasPlanarFrame) return;
            DrawFrame(pipeline, true);
        }

        internal bool HasPlanarFrame => frame != null && frame.HasPoint && frame.IsPlanar
            && (frame.GpuFrame != null && frame.GpuFrame.IsValid
                || Gh2PlanarPreviewLayers.HasPlanarVoxelBackground(Document));

        internal void DrawFrame(Rhino.Display.DisplayPipeline pipeline, bool allowBackground)
        {
            ParticleTrailPreviewDisplayFrame current = frame;
            if (pipeline == null || current == null || !current.HasPoint || Display == ObjectDisplay.Hidden) return;
            if (current.IsPlanar && allowBackground && current.PlanarBackgroundPolygon?.Length >= 3 && ShouldDrawPlanarBackground())
                pipeline.DrawPolygon(current.PlanarBackgroundPolygon ?? Array.Empty<Point3d>(), Color.Black, true);
            if (ParticleTrailD3DRenderer.TryDraw(InstanceId, pipeline, pipeline.Viewport, current)) return;
            if (current.CpuBatches == null) return;
            foreach (CpuParticleTrailPreviewBatch batch in current.CpuBatches)
                if (batch?.Lines != null && batch.Lines.Length > 0) pipeline.DrawLines(batch.Lines, batch.Color, 1);
        }

        bool ShouldDrawPlanarBackground()
        {
            if (NucleiGpuDisplayManager.HasActivePlanarVoxelDensityPreview()) return false;
            var documents = Document.AllDocuments.Where(d => d.State == DocumentState.Active && d.Display.Enabled);
            var objects = documents.SelectMany(d => d.Objects.PrimaryAndSecondary).ToArray();
            if (objects.OfType<Gh2VoxelPreviewComponent>().Any(v => v.HasVisiblePlanarGpuFrame)) return false;
            ParticleTrailPreview first = objects.OfType<ParticleTrailPreview>().FirstOrDefault(t =>
                t.Display != ObjectDisplay.Hidden && t.frame != null && t.frame.HasPoint && t.frame.IsPlanar);
            return ReferenceEquals(first, this);
        }

        static ParticleTrailPreviewDisplayFrame BuildCpuFrame(ParticleList particles, double alpha)
        {
            if (particles == null) return null;
            ParticleList.EnsureCpuStateCurrent(particles);
            var groups = new Dictionary<int, List<Line>>();
            var colors = new Dictionary<int, Color>();
            BoundingBox bounds = BoundingBox.Empty;
            bool hasPoint = false;
            int segments = 0;
            foreach (Particle particle in particles)
            {
                if (particle?.trails == null || particle.trails.Count < 2) continue;
                Point3d newest = particle.trails[0];
                Point3d previous = particle.trails[1];
                if (!newest.IsValid || !previous.IsValid || newest.DistanceToSquared(previous) <= 1e-18) continue;
                Color source = particle.parentParticleGroup != null && !particle.parentParticleGroup.color.IsEmpty
                    ? particle.parentParticleGroup.color : DefaultFreshColor;
                Color fresh = Color.FromArgb(255, source.R, source.G, source.B);
                int key = fresh.ToArgb();
                if (!groups.TryGetValue(key, out List<Line> lines))
                {
                    lines = new List<Line>();
                    groups.Add(key, lines);
                    colors.Add(key, Color.FromArgb((int)Math.Round(alpha * 255), fresh.R, fresh.G, fresh.B));
                }
                lines.Add(new Line(previous, newest));
                Include(ref bounds, ref hasPoint, previous);
                Include(ref bounds, ref hasPoint, newest);
                segments++;
            }
            if (!hasPoint || segments == 0) return null;
            bool planar = Gh2ParticlePreviewComponent.IsPlanarBounds(bounds);
            bounds.Inflate(Math.Max(Globals.voxelSize, 1.0));
            var batches = new List<CpuParticleTrailPreviewBatch>();
            foreach (KeyValuePair<int, List<Line>> item in groups)
                batches.Add(new CpuParticleTrailPreviewBatch { Lines = item.Value.ToArray(), Color = colors[item.Key] });
            return new ParticleTrailPreviewDisplayFrame
            {
                CpuBatches = batches.ToArray(), ClippingBox = bounds, HasPoint = true, IsPlanar = planar
            };
        }

        static void BuildPalettes(GpuParticleTrailPreviewFrame frame, ParticleGroup group, out Color[] fresh, out Color[] old)
        {
            int count = frame.GroupCount;
            if (count > 0 && frame.GroupColorData != null && frame.GroupColorData.Length >= count * 4)
            {
                fresh = new Color[count];
                old = new Color[count];
                for (int i = 0; i < count; i++)
                {
                    int offset = i * 4;
                    fresh[i] = Color.FromArgb(255, ToByte(frame.GroupColorData[offset]), ToByte(frame.GroupColorData[offset + 1]), ToByte(frame.GroupColorData[offset + 2]));
                    old[i] = RotateOldColor(fresh[i]);
                }
                return;
            }
            Color color = group.color.IsEmpty ? DefaultFreshColor : group.color;
            fresh = new[] { Color.FromArgb(255, color.R, color.G, color.B) };
            old = new[] { RotateOldColor(fresh[0]) };
        }

        static Color RotateOldColor(Color color)
        {
            double hue, saturation, lightness;
            RgbToHsl(color, out hue, out saturation, out lightness);
            if (saturation < 0.04)
            {
                int gray = ClampByte(lightness * 255.0 * 0.42);
                return Color.FromArgb(255, gray, gray, gray);
            }
            double freshHue, freshSaturation, freshLightness;
            double oldHue, oldSaturation, oldLightness;
            RgbToHsl(DefaultFreshColor, out freshHue, out freshSaturation, out freshLightness);
            RgbToHsl(DefaultOldColor, out oldHue, out oldSaturation, out oldLightness);
            double hueOffset = oldHue - freshHue;
            double outputHue = hue + hueOffset;
            outputHue -= Math.Floor(outputHue);
            double outputSaturation = Clamp01(saturation * (Math.Abs(freshSaturation) > 1e-9 ? oldSaturation / freshSaturation : 1.0));
            double outputLightness = Clamp01(lightness + oldLightness - freshLightness);
            return HslToRgb(outputHue, outputSaturation, outputLightness);
        }

        static void RgbToHsl(Color color, out double hue, out double saturation, out double lightness)
        {
            double r = color.R / 255.0, g = color.G / 255.0, b = color.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            double delta = max - min;
            lightness = (max + min) * 0.5;
            if (delta < 1e-9) { hue = 0; saturation = 0; return; }
            saturation = lightness > 0.5 ? delta / (2.0 - max - min) : delta / (max + min);
            if (Math.Abs(max - r) < 1e-9) hue = ((g - b) / delta + (g < b ? 6.0 : 0.0)) / 6.0;
            else if (Math.Abs(max - g) < 1e-9) hue = ((b - r) / delta + 2.0) / 6.0;
            else hue = ((r - g) / delta + 4.0) / 6.0;
        }

        static Color HslToRgb(double hue, double saturation, double lightness)
        {
            double r, g, b;
            if (saturation <= 1e-9) r = g = b = lightness;
            else
            {
                double q = lightness < 0.5 ? lightness * (1.0 + saturation) : lightness + saturation - lightness * saturation;
                double p = 2.0 * lightness - q;
                r = HueToRgb(p, q, hue + 1.0 / 3.0);
                g = HueToRgb(p, q, hue);
                b = HueToRgb(p, q, hue - 1.0 / 3.0);
            }
            return Color.FromArgb(255, ClampByte(r * 255), ClampByte(g * 255), ClampByte(b * 255));
        }

        static double HueToRgb(double p, double q, double t)
        {
            if (t < 0) t += 1;
            if (t > 1) t -= 1;
            if (t < 1.0 / 6.0) return p + (q - p) * 6 * t;
            if (t < 0.5) return q;
            if (t < 2.0 / 3.0) return p + (q - p) * (2.0 / 3.0 - t) * 6;
            return p;
        }

        static double Clamp01(double value) => Math.Max(0, Math.Min(1, value));
        static int ClampByte(double value) => Math.Max(0, Math.Min(255, (int)Math.Round(value)));

        static int ToByte(float value) => Math.Max(0, Math.Min(255, (int)Math.Round(Math.Max(0, Math.Min(1, value)) * 255)));
        static bool IsPlanar(GpuParticleTrailPreviewFrame frame) => frame.ResX <= 1 || frame.ResY <= 1 || frame.ResZ <= 1;
        static double Clamp(double value, double minimum, double maximum) => double.IsNaN(value) || double.IsInfinity(value) ? minimum : Math.Max(minimum, Math.Min(maximum, value));

        static void Include(ref BoundingBox bounds, ref bool hasPoint, Point3d point)
        {
            if (!hasPoint) { bounds = new BoundingBox(point, point); hasPoint = true; }
            else bounds.Union(point);
        }

        void ClearFrame()
        {
            frame = null;
            ParticleTrailD3DRenderer.Unregister(InstanceId);
        }

        void OnDocumentChanged(object sender, EventArgs e)
        {
            ClearFrame();
        }

        void OnDisplayChanged(object sender, EventArgs e)
        {
            if (Display == ObjectDisplay.Hidden)
            {
                ClearFrame();
                return;
            }
            if (Document != null) Document.Solution.DelayedExpire(this);
        }
    }
}
