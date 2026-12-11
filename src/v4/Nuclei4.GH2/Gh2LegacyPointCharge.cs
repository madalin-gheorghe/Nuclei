using System;
using Grasshopper.Kernel.Types;
using Grasshopper2.Components;
using Grasshopper2.Parameters;
using Grasshopper2.Types.Fields;
using Grasshopper2.UI;
using GrasshopperIO;
using Rhino.Geometry;

namespace Nuclei4.GH2
{
    [IoId("899bbff2-e96d-4323-bcb0-cf320da8a9de")]
    public sealed class Gh2LegacyPointField : Field
    {
        private readonly GH_Field field;
        private readonly Point3d point;
        private readonly double charge, decay;
        private readonly Box? bounds;

        public Gh2LegacyPointField(Point3d point, double charge, double decay, Box? bounds)
        {
            if (!point.IsValid || !double.IsFinite(charge) || !double.IsFinite(decay) || (bounds.HasValue && !bounds.Value.IsValid))
                throw new ArgumentException("Invalid legacy point field state.");
            this.point = point; this.charge = charge; this.decay = decay; this.bounds = bounds;
            var element = new GH_PointCharge { Location = point, Charge = charge, Decay = decay };
            if (bounds.HasValue) { element.Limits = bounds.Value; element.IsLimited = true; }
            field = new GH_Field();
            field.Elements.Add(element);
        }

        public Gh2LegacyPointField(IReader reader) : this(ReadPoint(reader), reader.Number64(new Name("Charge")),
            reader.Number64(new Name("Decay")), ReadBounds(reader)) { }

        private static Point3d ReadPoint(IReader reader)
        {
            if (reader.Integer32(new Name("Version")) != 1) throw new InvalidOperationException("Unsupported legacy field version.");
            double[] data = reader.Number64Array(new Name("Point"));
            if (data == null || data.Length != 3) throw new InvalidOperationException("Invalid legacy field point.");
            return new Point3d(data[0], data[1], data[2]);
        }

        private static Box? ReadBounds(IReader reader)
        {
            if (!reader.Boolean(new Name("HasBounds"))) return null;
            double[] d = reader.Number64Array(new Name("Bounds"));
            if (d == null || d.Length != 15) throw new InvalidOperationException("Invalid legacy field bounds.");
            foreach (double value in d) if (!double.IsFinite(value)) throw new InvalidOperationException("Nonfinite legacy field bounds.");
            var plane = new Plane(new Point3d(d[0], d[1], d[2]), new Vector3d(d[3], d[4], d[5]), new Vector3d(d[6], d[7], d[8]));
            return new Box(plane, new Interval(d[9], d[10]), new Interval(d[11], d[12]), new Interval(d[13], d[14]));
        }

        public override FieldType Type => FieldType.Vector;
        public override string Name => "Legacy point charge";
        public override Vector3d VectorAt(Point3d location) => field.TensorAt(location);
        public override double ScalarAt(Point3d location) => VectorAt(location).Length;
        public override void Store(IWriter writer)
        {
            writer.Integer32(new Name("Version"), 1);
            writer.Number64Array(new Name("Point"), new[] { point.X, point.Y, point.Z });
            writer.Number64(new Name("Charge"), charge); writer.Number64(new Name("Decay"), decay);
            writer.Boolean(new Name("HasBounds"), bounds.HasValue);
            if (bounds.HasValue)
            {
                Box b = bounds.Value; Plane p = b.Plane;
                writer.Number64Array(new Name("Bounds"), new[] { p.OriginX, p.OriginY, p.OriginZ,
                    p.XAxis.X, p.XAxis.Y, p.XAxis.Z, p.YAxis.X, p.YAxis.Y, p.YAxis.Z,
                    b.X.T0, b.X.T1, b.Y.T0, b.Y.T1, b.Z.T0, b.Z.T1 });
            }
        }
    }

    [IoId("e205fe77-7bf7-4d17-9cb8-4dc99c3b9884")]
    public sealed class Gh2LegacyPointCharge : NucleiGh2Component
    {
        public Gh2LegacyPointCharge() : base(new Nomen("Point Charge", "Point Charge", "Nuclei", "Migration")) { }
        public Gh2LegacyPointCharge(IReader reader) : base(reader) { }
        protected override void AddInputs(InputAdder a)
        {
            a.AddPoint("Point", "P", "Charge position", Access.Item, Requirement.MustExist);
            a.AddNumber("Charge", "C", "Charge", Access.Item, Requirement.MustExist);
            a.AddNumber("Decay", "D", "Decay", Access.Item, Requirement.MustExist);
            a.AddBox("Bounds", "B", "Optional GH1 bounds", Access.Item, Requirement.MayBeMissing);
        }
        protected override void AddOutputs(OutputAdder a) => a.AddField("Field", "F", "Legacy point charge field", Access.Item);
        protected override void Process(IDataAccess a)
        {
            a.AddWarning("Merged field strength may differ from Grasshopper 1.", "Review downstream scalar or Strength results after migration.");
            if (!a.GetItem(0, out Point3d point) || !a.GetItem(1, out double charge) || !a.GetItem(2, out double decay)) return;
            bool hasBounds = a.GetItem(3, out Box bounds);
            a.SetItem(0, new Gh2LegacyPointField(point, charge, decay, hasBounds ? bounds : (Box?)null));
        }
    }
}
