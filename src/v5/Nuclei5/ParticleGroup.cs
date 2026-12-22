using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using Grasshopper.Kernel;
using Grasshopper.Kernel.Types;
using Rhino.Geometry;
using Grasshopper;
using Rhino;
using System.Diagnostics.Eventing.Reader;
using static System.Windows.Forms.VisualStyles.VisualStyleElement;
using static Nuclei5.ParticleGroup;
using System.Drawing;

namespace Nuclei5
{
    public class ParticleGroup
    {
        #region fields

        public List<Particle> particles = new List<Particle>();

        // Preserve the user's count before generation caps it to walkable cells.
        internal int RequestedParticleCount;
        internal Guid SourceId;
        internal int SourceIteration;
        internal long SpawnSignature;

        public double speed, sensorDistance, depositValue = 0;
        public double wanderFrequency, baseWanderFrequency = 0;
        public int sensorAngle, rotationAngle = 0;
        public Color color;

        public bool ant = false;
        #endregion

        //-------------------------------------------------------------------

        #region constructors

        public ParticleGroup(double _speed, double _sensorDistance, int _sensorAngle, int _rotationAngle, double _depositValue,
            double _wanderFrequency, double _baseWanderFrequency, Color _color)
        {
            speed = _speed;
            sensorDistance = _sensorDistance;
            sensorAngle = _sensorAngle;
            rotationAngle = _rotationAngle;
            depositValue = _depositValue;
            wanderFrequency = _wanderFrequency;
            baseWanderFrequency = _baseWanderFrequency;
            color = _color;
        }

        #region Goo Addition
        public ParticleGroup ()
        {
            speed = 1.3;
            sensorDistance = 6;
            sensorAngle = 45;
            rotationAngle = 45;
            depositValue = 1;
            wanderFrequency = 0;
            baseWanderFrequency = 0;
        }

        public ParticleGroup Duplicate()
        {
            ParticleGroup dup = new ParticleGroup(speed,sensorDistance,sensorAngle,rotationAngle,depositValue,wanderFrequency,baseWanderFrequency,color);
            dup.RequestedParticleCount = RequestedParticleCount;
            dup.SourceId = SourceId;
            dup.SourceIteration = SourceIteration;
            dup.SpawnSignature = SpawnSignature;
            dup.ant = ant;
            return dup;
        }
        #endregion

        #endregion

        //-------------------------------------------------------------------

        #region Goo Properties

        public bool IsValid
        {
            get
            {
                return true;
            }
        }

 

        #endregion

        //-------------------------------------------------------------------

        #region methods

        public void updateWanderFrequency()
        {
            if (wanderFrequency <= 0)
            {
                wanderFrequency = 0;
                return;
            }

            if (wanderFrequency > 1) wanderFrequency = 1;
            wanderFrequency = 1 - wanderFrequency;

            wanderFrequency = Math.Floor(Math.Pow(wanderFrequency, 3) * particles.Count / 10);
            if (wanderFrequency < 1) wanderFrequency = 1;
        }

        public void updateBaseWanderFrequency()
        {
            if (baseWanderFrequency < 0) baseWanderFrequency = 0;
            if (baseWanderFrequency > 1) baseWanderFrequency = 1;

            baseWanderFrequency = (int)Math.Floor(baseWanderFrequency * particles.Count / 40);
            if (baseWanderFrequency < 1) baseWanderFrequency = 1;
        }

        #endregion


        /// <summary>
        /// Particle Goo wrapper class, makes sure Particle can be used in Grasshopper.
        /// </summary>

        public class ParticleGroupGoo : GH_Goo<ParticleGroup>
        {
            #region constructors

            public ParticleGroupGoo()
            {
                this.Value = new ParticleGroup();
            }

            public ParticleGroupGoo(ParticleGroup PG)
            {
                if (PG == null)
                {
                    PG = new ParticleGroup();
                }
                this.Value = PG;
            }

            public override IGH_Goo Duplicate()
            {
                return DuplicateParticleGroup();
            }
            public ParticleGroupGoo DuplicateParticleGroup()
            {
                return new ParticleGroupGoo(Value == null ? new ParticleGroup() : Value.Duplicate());
            }

            #endregion

            //-------------------------------------------------------------------

            #region properties

            public override bool IsValid
            {
                get
                {
                    return true;
                }
            }

            public override string ToString()
            {
                if (Value == null)
                {
                    return "Null Particle Group";
                }
                else
                {
                    return "Particle Group";
                }
            }
            public override string TypeName
            {
                get
                {
                    return "Particle Group";
                }
            }
            public override string TypeDescription
            {
                get
                {
                    return "Particle Group";
                }
            }

            #endregion

            #region casting methods

            public override bool CastTo<Q>(ref Q target)
            {
                target = (Q)(object)Value;
                return true;
            }

            public override bool CastFrom(object source)
            {
                Value = (ParticleGroup)source;
                return true;
            }

            #endregion
        }

        public class ParticleGroupParameter : GH_PersistentParam<ParticleGroupGoo>
        {
            public ParticleGroupParameter()
                : base(new GH_InstanceDescription("Particle Group List", "Particle Group List", "Particle Group List", "Nuclei5", "Parameters"))
            {
            }

            protected override System.Drawing.Bitmap Icon
            {
                get
                {
                    return null;
                }
            }

            public override GH_Exposure Exposure
            {
                get
                {
                    return GH_Exposure.hidden;
                }
            }

            public override Guid ComponentGuid
            {
                get
                {
                    return new Guid("0825e87c-5048-519b-bb28-9df51012ecb9");
                }
            }

            protected override GH_GetterResult Prompt_Singular(ref ParticleGroupGoo value)
            {
                return GH_GetterResult.cancel;

            }
            protected override GH_GetterResult Prompt_Plural(ref List<ParticleGroupGoo> values)
            {
                return GH_GetterResult.cancel;
            }

            /*
            protected override System.Windows.Forms.ToolStripMenuItem Menu_CustomSingleValueItem()
            {
                System.Windows.Forms.ToolStripMenuItem item = new System.Windows.Forms.ToolStripMenuItem();
                item.Text = "Not available";
                item.Visible = false;
                return item;
            }
            protected override System.Windows.Forms.ToolStripMenuItem Menu_CustomMultiValueItem()
            {
                System.Windows.Forms.ToolStripMenuItem item = new System.Windows.Forms.ToolStripMenuItem();
                item.Text = "Not available";
                item.Visible = false;
                return item;
            }
            */

        }
    }
}
