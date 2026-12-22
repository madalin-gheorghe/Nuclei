using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Concurrent;

using Grasshopper.Kernel;
using GH_IO.Serialization;
using Rhino.Geometry;
using System.Threading.Tasks;
using System.Drawing;
using static Nuclei5.ParticleGroup;

namespace Nuclei5
{
    public class ParticleGroup_Constructor_Slime : GH_Component
    {
        /// <summary>
        /// Initializes a new instance of the ParticleConstructor class.
        /// </summary>
        public ParticleGroup_Constructor_Slime()
          : base("Construct Slime Particles", "Construct Slime Particles",
              "Construct and Define Slime Particle Properties",
              "Nuclei5", " Particles")
        {
        }

        /// <summary>
        /// Registers all the input parameters for this component.
        /// </summary>
        protected override void RegisterInputParams(GH_Component.GH_InputParamManager pManager)
        {
            //0
            pManager.AddGenericParameter("Voxel Field", "voxels", "Voxel field used for internal particle generation", GH_ParamAccess.item);
            //1
            pManager.AddPointParameter("Initial Particle Positions", "particlePos", "Initial Particle Positions", GH_ParamAccess.list);
            pManager[1].Optional = true;
            //2
            pManager.AddIntegerParameter("Particle Count", "count", "Number of particles to generate at random voxel centers when no initial positions are supplied", GH_ParamAccess.item, 0);
            //3
            pManager.AddNumberParameter("Speed", "speed", "Speed of particle movement", GH_ParamAccess.item, 1.3);
            //4
            pManager.AddNumberParameter("Sensor Distance", "sensorDistance", "Maximum distance for sensing surrounding voxel values", GH_ParamAccess.item, 6);
            //5
            pManager.AddNumberParameter("Sensor Angle", "sensorAngle", "Angle of sensing surrounding voxel values", GH_ParamAccess.item, 45);
            //6
            pManager.AddNumberParameter("Rotation Angle", "rotationAngle", "Angle of rotation for the particles", GH_ParamAccess.item, 45);
            //7
            pManager.AddNumberParameter("Deposit", "deposit", "The Amount of Chemoattractants Each Particle Deposits in the Environment", GH_ParamAccess.item, 1);
            //8
            pManager.AddNumberParameter("Wander", "wander", "Frequency of random directions from 0 (off) to 1 (most frequent)", GH_ParamAccess.item, 0);
            //9
            pManager.AddColourParameter("Colour", "colour", "The Display Color of The Particles", GH_ParamAccess.item, Color.FromArgb(125, 220, 255, 0));
            pManager[9].Optional = true;
        }

        /// <summary>
        /// Registers all the output parameters for this component.
        /// </summary>
        protected override void RegisterOutputParams(GH_Component.GH_OutputParamManager pManager)
        {
            //0
            pManager.RegisterParam(new ParticleGroupParameter(), "Output Particle Group", "particles", "OutputParticles");
            pManager[0].DataMapping = GH_DataMapping.Flatten;
        }

        public override GH_Exposure Exposure
        {
            get { return GH_Exposure.primary; }
        }

        public override bool Read(GH_IReader reader)
        {
            bool result = base.Read(reader);
            normalizeWanderParameterMetadata();
            return result;
        }

        /// <summary>
        /// This is the method that actually does the work.
        /// </summary>
        /// <param name="DA">The DA object is used to retrieve from inputs and store in outputs.</param>
        protected override void SolveInstance(IGH_DataAccess DA)
        {
            //get values
            inputVoxelField = null;
            VoxelFieldAccess.TryGet(DA, "Voxel Field", 1.0, out inputVoxelField);

            initialPtList = new List<Point3d>();
            DA.GetDataList(1, initialPtList);

            DA.GetData("Particle Count", ref generatedParticleCount);
            if (generatedParticleCount < 0) generatedParticleCount = 0;

            DA.GetData("Speed", ref particleSpeed);
            DA.GetData("Sensor Distance", ref particleSensorDistance);
            DA.GetData("Sensor Angle", ref particleSensorAngle);
            DA.GetData("Rotation Angle", ref particleRotationAngle);
            DA.GetData("Deposit", ref particleDepositValue);

            // Fixed Grasshopper inputs are serialized by ordinal. Archives created
            // with the retired steering mode may restore "Exploration" metadata,
            // so ordinal lookup preserves the wire and value before Read renames it.
            DA.GetData(8, ref particleWander);

            DA.GetData("Colour", ref colour);

            if (!(particleSpeed >= 0 && particleSpeed <= float.MaxValue
                && particleSensorDistance >= 0 && particleSensorDistance <= float.MaxValue
                && particleSensorAngle >= int.MinValue && particleSensorAngle <= int.MaxValue
                && particleRotationAngle >= int.MinValue && particleRotationAngle <= int.MaxValue
                && Math.Abs(particleDepositValue) <= float.MaxValue
                && Math.Abs(particleWander) <= float.MaxValue))
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Use finite particle controls with nonnegative Speed and Sensor Distance.");
                return;
            }

            ParticleGroup PG = new ParticleGroup(particleSpeed, particleSensorDistance, (int) Math.Floor(particleSensorAngle), (int) Math.Floor(particleRotationAngle), particleDepositValue,
                particleWander, -1, colour);
            PG.ant = false;
            PG.SourceId = InstanceGuid;
            PG.SourceIteration = DA.Iteration;
            outputParticles = spawns.Get(PG, inputVoxelField, initialPtList, generatedParticleCount);

            DA.SetData(0, PG);

            this.Message = "Particles: " + outputParticles.Count;
        }

        //-------------------------------------------------------------------

        //inputs
        List<Point3d> initialPtList;
        int generatedParticleCount;
        VoxelField inputVoxelField;

        double particleSpeed;
        double particleSensorAngle;
        double particleSensorDistance;
        double particleRotationAngle;
        double particleDepositValue;

        double particleWander;

        Color colour;

        //outputs
        List<Particle> outputParticles;

        void normalizeWanderParameterMetadata()
        {
            if (Params.Input.Count <= 8) return;

            IGH_Param parameter = Params.Input[8];
            parameter.Name = "Wander";
            parameter.NickName = "wander";
            parameter.Description = "Frequency of random directions from 0 (off) to 1 (most frequent)";
        }

        //-------------------------------------------------------------------

        readonly ParticleSpawnCache spawns = new ParticleSpawnCache();

        protected override void AfterSolveInstance()
        {
            spawns.EndSolution();
            base.AfterSolveInstance();
        }

        //-------------------------------------------------------------------

        /// <summary>
        /// Provides an Icon for the component.
        /// </summary>
        protected override System.Drawing.Bitmap Icon
        {
            get
            {
                //You can add image files to your project resources and access them like this:
                // return Resources.IconForThisComponent;
                return Nuclei5.Properties.Resources.Particle_Slime;
            }
        }

        /// <summary>
        /// Gets the unique ID for this component. Do not change this ID after release.
        /// </summary>
        public override Guid ComponentGuid
        {
            get { return new Guid("5dbcbb21-8e6a-c3f4-101a-7811d7162381"); }
        }
    }
}
