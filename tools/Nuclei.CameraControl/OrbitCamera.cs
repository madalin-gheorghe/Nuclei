// GH1 C# Script, SDK mode. Replace the entire default script with this file.
// Item inputs: Apply(bool), Progress(double), Position(Point3d), Target(Point3d), FOV(double).
// Output: Status. FOV is the full VERTICAL field of view, in degrees.
using System;
using Grasshopper.Kernel;
using Rhino;
using Rhino.Geometry;

public class Script_Instance : GH_ScriptInstance
{
  // One complete orbit around world Z, preserving the starting height and radius.
  private static Point3d OrbitPosition(Point3d start, Point3d target, double progress)
  {
    double angle = 2.0 * Math.PI * progress;
    double x = start.X - target.X;
    double y = start.Y - target.Y;
    return new Point3d(target.X + x * Math.Cos(angle) - y * Math.Sin(angle),
      target.Y + x * Math.Sin(angle) + y * Math.Cos(angle), start.Z);
  }

  private void RunScript(bool Apply, double Progress, Point3d Position, Point3d Target, double FOV,
    ref object Status)
  {
    Status = "Press Apply to set the active Rhino model viewport.";
    if (!Apply) return;

    try
    {
      if (!Position.IsValid || !Target.IsValid)
        throw new ArgumentException("Position and Target must be valid points.");
      if (Double.IsNaN(Progress) || Double.IsInfinity(Progress))
        throw new ArgumentException("Progress must be a finite number.");
      Position = OrbitPosition(Position, Target, Math.Max(0.0, Math.Min(1.0, Progress)));
      Vector3d direction = Target - Position;
      if (direction.Length <= RhinoMath.ZeroTolerance || !direction.Unitize())
        throw new ArgumentException("Position and Target must be different points.");
      if (Double.IsNaN(FOV) || Double.IsInfinity(FOV) || FOV <= 0 || FOV >= 179)
        throw new ArgumentException("FOV must be greater than 0 and less than 179 degrees.");

      var doc = RhinoDoc.ActiveDoc;
      var view = doc == null ? null : doc.Views.ActiveView;
      if (view == null || view is Rhino.Display.RhinoPageView)
        throw new InvalidOperationException("Activate a Rhino model viewport first.");
      var viewport = view.ActiveViewport;
      if (viewport.Size.Width <= 0 || viewport.Size.Height <= 0)
        throw new InvalidOperationException("The viewport has no usable size.");

      // Rhino CameraAngle is HALF the angle along the smaller viewport dimension.
      // Convert the requested full vertical angle, accounting for portrait views.
      double aspect = (double)viewport.Size.Width / viewport.Size.Height;
      double halfVertical = RhinoMath.ToRadians(FOV) * 0.5;
      double halfSmallest = Math.Atan(Math.Tan(halfVertical) * Math.Min(1.0, aspect));

      // Keep the camera upright relative to world Z. Looking along Z uses Y as up.
      Vector3d referenceUp = Math.Abs(direction * Vector3d.ZAxis) > 0.999
        ? Vector3d.YAxis : Vector3d.ZAxis;
      Vector3d up = referenceUp - (referenceUp * direction) * direction;
      up.Unitize();

      if (!viewport.ChangeToPerspectiveProjection(true, 50.0))
        throw new InvalidOperationException("Could not switch to perspective projection.");
      viewport.SetCameraLocations(Target, Position); // Rhino takes target FIRST.
      viewport.CameraUp = up;
      viewport.CameraAngle = halfSmallest;
      view.Redraw();

      Status = String.Format("Camera set. Position: {0}; Target: {1}; vertical FOV: {2:0.###}°",
        Position, Target, FOV);
    }
    catch (Exception ex)
    {
      Status = ex.Message;
      Component.AddRuntimeMessage(GH_RuntimeMessageLevel.Error, ex.Message);
    }
  }
}

