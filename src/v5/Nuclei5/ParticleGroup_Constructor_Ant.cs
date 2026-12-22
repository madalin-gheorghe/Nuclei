using System;
using GH_IO.Serialization;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Concurrent;

using Grasshopper.Kernel;
using Rhino.Geometry;
using System.Threading.Tasks;
using System.Drawing;
using static Nuclei5.ParticleGroup;

namespace Nuclei5
{
    public class ParticleGroup_Constructor_Ant : GH_Component
    {
        /// <summary>
        /// Initializes a new instance of the ParticleConstructor class.
        /// </summary>
        public ParticleGroup_Constructor_Ant()
          : base("Construct Ant Particles", "Construct Ant Particles",
              "Construct and Define Ant Particle Properties",
              "Nuclei5", " Particles")
        {
        }

        /// <summary>
        /// Registers all the input parameters for this component.
        /// </summary>
        protected override void RegisterInputParams(GH_Component.GH_InputParamManager pManager)
        {
            //0
            pManager.AddGenericParameter("Voxel Field", "voxels", "Voxel field containing the ant nest and starting positions", GH_ParamAccess.item);
            //1
            pManager.AddPointParameter("Initial Particle Positions", "particlePos", "Starting positions in the nest region. Ants are created only at these supplied points.", GH_ParamAccess.list);
            pManager[1].Optional = false;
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
            pManager.AddNumberParameter("Wander", "wander", "The Frequency of Random Directions. VALUES FROM 0 TO 1. The Larger the Value the More Chaotic", GH_ParamAccess.item, 0);
            //9
            pManager.AddColourParameter("Colour", "colour", "The Display Color of The Particles", GH_ParamAccess.item, Color.FromArgb(125, 66, 236, 122));
            pManager[8].Optional = true;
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

        public override bool Read(GH_IReader reader)
        {
            // Read the removed legacy port in its original slot so later port
            // instance IDs, persistent values and wires cannot shift.
            if (!reader.ChunkExists("param_input", 9)) return base.Read(reader);
            var legacyCount = new Grasshopper.Kernel.Parameters.Param_Integer();
            Params.RegisterInputParam(legacyCount, 2);
            try { return base.Read(reader); }
            finally
            {
                Params.UnregisterInputParameter(legacyCount, false);
                Params.Input[1].Optional = false;
                Params.Input[1].Description = "Starting positions in the nest region. Ants are created only at these supplied points.";
                Params.OnParametersChanged();
            }
        }

        public override GH_Exposure Exposure
        {
            get { return GH_Exposure.primary; }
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


            DA.GetData("Speed", ref particleSpeed);
            DA.GetData("Sensor Distance", ref particleSensorDistance);
            DA.GetData("Sensor Angle", ref particleSensorAngle);
            DA.GetData("Rotation Angle", ref particleRotationAngle);
            DA.GetData("Deposit", ref particleDepositValue);

            DA.GetData("Wander", ref baseWanderFrequency);

            DA.GetData("Colour", ref colour);

            if (!(particleSpeed >= 0 && particleSpeed <= float.MaxValue
                && particleSensorDistance >= 0 && particleSensorDistance <= float.MaxValue
                && particleSensorAngle >= int.MinValue && particleSensorAngle <= int.MaxValue
                && particleRotationAngle >= int.MinValue && particleRotationAngle <= int.MaxValue
                && Math.Abs(particleDepositValue) <= float.MaxValue
                && Math.Abs(baseWanderFrequency) <= float.MaxValue))
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Use finite particle controls with nonnegative Speed and Sensor Distance.");
                return;
            }

            ParticleGroup PG = new ParticleGroup(particleSpeed, particleSensorDistance, (int)Math.Floor(particleSensorAngle), (int)Math.Floor(particleRotationAngle), particleDepositValue,
                -1, baseWanderFrequency, colour);
            PG.ant = true;
            PG.SourceId = InstanceGuid;
            PG.SourceIteration = DA.Iteration;
            outputParticles = spawns.Get(PG, inputVoxelField, initialPtList, 0);

            DA.SetData(0, PG);

            this.Message = " Ant Particles: " + outputParticles.Count;
        }

        //-------------------------------------------------------------------

        //inputs
        List<Point3d> initialPtList;
        VoxelField inputVoxelField;

        double particleSpeed;
        double particleSensorAngle;
        double particleSensorDistance;
        double particleRotationAngle;
        double particleDepositValue;

        double baseWanderFrequency;

        Color colour;

        //outputs
        List<Particle> outputParticles;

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
                return Nuclei5.Properties.Resources.Particle_Ant;
            }
        }

        /// <summary>
        /// Gets the unique ID for this component. Do not change this ID after release.
        /// </summary>
        public override Guid ComponentGuid
        {
            get { return new Guid("a192d664-f9c8-50d8-024c-8d0a54c960d1"); }
        }
    }
}
