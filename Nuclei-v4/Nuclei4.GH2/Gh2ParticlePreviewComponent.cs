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
    [IoId("47c50ef6-4d72-4b38-ad43-b961150cca79")]
    [DoNotOptimiseConstructor]
    public sealed class Gh2ParticlePreviewComponent : NucleiGh2Component
    {
        ParticlePreviewDisplayFrame displayFrame;

        public Gh2ParticlePreviewComponent()
            : base(new Nomen("Particle Preview", "Particle Preview", "Nuclei", "Preview"))
        {
            DocumentChanged += OnDocumentChanged;
            DisplayChanged += OnDisplayChanged;
            Parameters.Inputs.First().Inputs.ParameterRemoved += OnParticleSourceRemoved;
        }

        public Gh2ParticlePreviewComponent(IReader reader) : base(reader)
        {
            DocumentChanged += OnDocumentChanged;
            DisplayChanged += OnDisplayChanged;
            Parameters.Inputs.First().Inputs.ParameterRemoved += OnParticleSourceRemoved;
        }

        protected override void AddInputs(InputAdder adder)
        {
            adder.AddGeneric("Particle Group", "Particles", "V4 particle group to preview.", Access.Item, Requirement.MustExist);
            adder.AddNumber("Point Size", "Size", "Particle display size in pixels.", Gh2Input.Number(2), Access.Item, Requirement.MayBeMissing);
        }

        protected override void AddOutputs(OutputAdder adder)
        {
        }

        protected override void Process(IDataAccess access)
        {
            access.GetItem(0, out ParticleList particles);
            access.GetItem(1, out double pointSize);
            if (particles == null || Display == ObjectDisplay.Hidden)
            {
                ClearFrame();
                return;
            }
            displayFrame = CreateDisplayFrame(particles, pointSize);
            if (displayFrame == null)
            {
                ParticlePreviewD3DRenderer.Unregister(InstanceId);
            }
        }

        public override bool DisplayCapable => true;

        public override BoundingBox DisplayBounds()
        {
            return displayFrame != null ? displayFrame.ClippingBox : BoundingBox.Empty;
        }

        public override void DisplayFaces(Rhino.Display.DisplayPipeline pipeline, Guises guises, ref BoundingBox bounds)
        {
            ParticlePreviewDisplayFrame frame = displayFrame;
            if (pipeline == null || Display == ObjectDisplay.Hidden || frame == null || !frame.HasPoint) return;

            bounds = frame.ClippingBox;
            if (ParticlePreviewD3DRenderer.TryDraw(InstanceId, pipeline, pipeline.Viewport, frame)) return;

            if (frame.SlimePointCloud != null && frame.SlimePointCloud.Count > 0)
            {
                pipeline.DrawPointCloud(frame.SlimePointCloud, (float)frame.PointSize);
            }

            if (frame.AntPointCloud1 != null && frame.AntPointCloud1.Count > 0)
            {
                pipeline.DrawPointCloud(frame.AntPointCloud1, (float)frame.PointSize);
            }

            if (frame.AntPointCloud2 != null && frame.AntPointCloud2.Count > 0)
            {
                pipeline.DrawPointCloud(frame.AntPointCloud2, (float)(frame.PointSize * 1.5));
            }
        }

        static ParticlePreviewDisplayFrame CreateDisplayFrame(ParticleList particles, double pointSize)
        {
            GpuParticlePreviewFrame gpuFrame = particles?.GetGpuPreviewFrame();
            if (gpuFrame != null && gpuFrame.IsValid)
            {
                return new ParticlePreviewDisplayFrame
                {
                    GpuFrame = gpuFrame,
                    ClippingBox = gpuFrame.ClippingBox,
                    PointSize = pointSize,
                    HasPoint = true
                };
            }
            if (particles == null || particles.Count == 0) return null;

            PointCloud slimePoints = new PointCloud();
            PointCloud foundFoodPoints = new PointCloud();
            BoundingBox clippingBox = BoundingBox.Empty;
            bool hasPoint = false;
            Dictionary<ParticleGroup, Color> foundFoodColors = new Dictionary<ParticleGroup, Color>();

            for (int i = 0; i < particles.Count; i++)
            {
                Particle particle = particles[i];
                ParticleGroup parentGroup = particle?.parentParticleGroup;
                if (particle == null || parentGroup == null) continue;

                Point3d point = particle.pPlane.Origin;
                if (!hasPoint)
                {
                    clippingBox = new BoundingBox(point, point);
                    hasPoint = true;
                }
                else
                {
                    clippingBox.Union(point);
                }

                if (!parentGroup.ant || !particle.foundFood)
                {
                    slimePoints.Add(point, parentGroup.color);
                    continue;
                }

                if (!foundFoodColors.TryGetValue(parentGroup, out Color foundFoodColor))
                {
                    foundFoodColor = Color.FromArgb(
                        175,
                        Math.Min(255, (int)(parentGroup.color.R * 1.75)),
                        Math.Min(255, (int)(parentGroup.color.G * 1.75)),
                        Math.Min(255, (int)(parentGroup.color.B * 1.75)));
                    foundFoodColors[parentGroup] = foundFoodColor;
                }

                foundFoodPoints.Add(point, foundFoodColor);
            }

            if (!hasPoint) return null;
            clippingBox.Inflate(Math.Max(Globals.voxelSize, 1.0));

            return new ParticlePreviewDisplayFrame
            {
                SlimePointCloud = slimePoints,
                AntPointCloud2 = foundFoodPoints,
                ClippingBox = clippingBox,
                PointSize = pointSize,
                HasPoint = true
            };
        }

        void ClearFrame()
        {
            displayFrame = null;
            ParticlePreviewD3DRenderer.Unregister(InstanceId);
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

        void OnParticleSourceRemoved(object sender, ConnectionEventArgs e)
        {
            if (Parameters.Inputs.First().Inputs.Count == 0) ClearFrame();
        }
    }
}
