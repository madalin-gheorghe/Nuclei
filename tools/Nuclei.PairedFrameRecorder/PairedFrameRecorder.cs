// Paste this entire file into a Rhino 9 GH1 C# Script component in SDK mode.
// Inputs (Item access): Run(bool), Folder(string), Pairs(int), Width(int), Height(int).
// Outputs: Status, Progress (number from 0 to 1).
// Do not connect this component to the simulation graph.
using System;
using System.Collections.Generic;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using Grasshopper;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Special;
using Rhino;
using Rhino.Display;
using Rhino.DocObjects;

public class Script_Instance : GH_ScriptInstance
{
  private Recorder recorder;
  private bool wasRunning;

  private void RunScript(bool Run, string Folder, int Pairs, int Width, int Height,
    ref object Status, ref object Progress)
  {
    if (!Run)
    {
      if (recorder != null) recorder.RequestStop("Stopped");
      wasRunning = false;
    }
    else if (!wasRunning)
    {
      wasRunning = true; // Require False -> True before starting another run.
      try
      {
        recorder = null;
        recorder = new Recorder((GH_Component)Component, Folder, Pairs, Width, Height);
        recorder.Start();
      }
      catch (Exception ex)
      {
        if (recorder != null) recorder.Stop("Error: " + ex.Message);
        Component.AddRuntimeMessage(GH_RuntimeMessageLevel.Error, ex.Message);
        Component.Message = "Recorder error";
      }
    }
    Status = recorder == null ? "Ready" : recorder.Status;
    Progress = recorder == null ? 0.0 : recorder.Progress;
  }

  private sealed class Recorder
  {
    // Instance IDs in the shipped 14_3D Intro.gh, verified from its GH_IO archive.
    private static readonly Guid SolverId = new Guid("775fe0d2-5ebe-4b85-82b0-1d7f38732e81");
    private static readonly Guid TrailsId = new Guid("0cef2a71-dbd7-46f2-a3f1-7be719b5bf25");
    private static readonly Guid VolumeId = new Guid("8556110e-65cb-45d8-8f8e-df992fd08398");
    private readonly GH_Component owner, solver, trails, volume;
    private readonly GH_Document document;
    private readonly RhinoDoc rhinoDocument;
    private readonly RhinoView view;
    private ViewportInfo camera;
    private readonly FieldInfo iterationField;
    private readonly Dictionary<IGH_PreviewObject, bool> visibility =
      new Dictionary<IGH_PreviewObject, bool>();
    private readonly System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer();
    private readonly string root;
    private readonly int pairCount, width, height;
    private StreamWriter manifest;
    private bool active, busy;
    private int phase, completed, expectedIteration;
    private string pendingTrails, pendingVolume;
    private string stopRequested;

    public string Status { get; private set; }
    public double Progress { get { return (double)completed / pairCount; } }

    public Recorder(GH_Component component, string folder, int pairs, int w, int h)
    {
      if (String.IsNullOrWhiteSpace(folder) || !Path.IsPathRooted(folder))
        throw new ArgumentException("Folder must be an absolute output folder path.");
      if (pairs < 1 || w < 64 || h < 64 || w > 8192 || h > 8192)
        throw new ArgumentException("Use Pairs >= 1 and dimensions from 64 to 8192.");
      owner = component;
      document = owner.OnPingDocument();
      if (document == null) throw new InvalidOperationException("No GH1 document.");
      solver = Find(SolverId, "Nuclei4.SolverGPU");
      trails = Find(TrailsId, "Nuclei4.Preview_Particle_Trails_GPU");
      volume = Find(VolumeId, "Nuclei4.Preview_Voxel");
      if (solver.Locked || trails.Locked || volume.Locked)
        throw new InvalidOperationException("Enable the solver and both preview components first.");
      RequireResetFalse();
      if (solver.Phase != GH_SolutionPhase.Computed)
        throw new InvalidOperationException("Solve/reset the definition before starting the recorder.");
      iterationField = solver.GetType().GetField("iteration", BindingFlags.Instance | BindingFlags.NonPublic);
      if (iterationField == null || iterationField.FieldType != typeof(int))
        throw new InvalidOperationException("This Nuclei build has no supported iteration counter.");
      rhinoDocument = RhinoDoc.ActiveDoc;
      view = rhinoDocument == null ? null : rhinoDocument.Views.ActiveView;
      if (view == null) throw new InvalidOperationException("Activate a Rhino model viewport first.");
      camera = new ViewportInfo(view.ActiveViewport);
      width = w;
      height = h;
      pairCount = pairs;
      root = Path.Combine(Path.GetFullPath(folder), "paired-" +
        DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6));
      Status = "Ready";
    }

    public void Start()
    {
      Directory.CreateDirectory(Path.Combine(root, "trails"));
      Directory.CreateDirectory(Path.Combine(root, "volume"));
      manifest = new StreamWriter(Path.Combine(root, "pairs.csv"), false);
      manifest.AutoFlush = true;
      manifest.WriteLine("pair,iteration,trails,volume");
      // GH_Timer is also the class behind Grasshopper's Trigger component.
      // Leave timers paused on completion/cancellation to preserve the final state.
      foreach (GH_Timer timer in document.Objects.OfType<GH_Timer>()) timer.Locked = true;
      foreach (IGH_PreviewObject preview in document.Objects.OfType<IGH_PreviewObject>())
        visibility.Add(preview, preview.Hidden);
      active = true;
      expectedIteration = Iteration();
      // Isolate Nuclei previews from other GH geometry, including Dendro output.
      foreach (IGH_PreviewObject preview in visibility.Keys)
        preview.Hidden = !ReferenceEquals(preview, trails) && !ReferenceEquals(preview, volume);
      clock.Interval = 100;
      clock.Tick += Tick;
      RhinoApp.EscapeKeyPressed += Escape;
      clock.Start();
      Update("Recording 0/" + pairCount);
      RhinoApp.WriteLine("Nuclei paired capture: " + root);
    }

    private GH_Component Find(Guid id, string typeName)
    {
      GH_Component result = document.FindObject(id, false) as GH_Component;
      if (result == null || result.GetType().FullName != typeName)
        throw new InvalidOperationException("Cannot find " + typeName +
          ". Use the original V4 GH1 14_3D Intro.gh with Nuclei V4 loaded.");
      return result;
    }

    private int Iteration() { return (int)iterationField.GetValue(solver); }

    private void RequireResetFalse()
    {
      GH_BooleanToggle reset = solver.Params.Input[0].Sources.SingleOrDefault() as GH_BooleanToggle;
      if (reset == null || reset.Value)
        throw new InvalidOperationException("Set the solver's existing Reset toggle to False first.");
    }

    private void RequireSameIteration()
    {
      if (Iteration() != expectedIteration)
        throw new InvalidOperationException("Simulation changed outside the recorder; incomplete pair discarded.");
    }

    private void Check(GH_Component component)
    {
      if (component.Locked || component.Phase != GH_SolutionPhase.Computed ||
        component.RuntimeMessages(GH_RuntimeMessageLevel.Error).Count > 0)
        throw new InvalidOperationException(component.Name + " is disabled, unsolved or has errors.");
    }

    // Showing a preview schedules a preview-only solve in Nuclei. Explicitly solve
    // it now to re-register its conduit. Never expire the solver in this method.
    private void RefreshPreviews()
    {
      trails.ExpireSolution(false);
      volume.ExpireSolution(false);
      document.NewSolution(false);
      RequireSameIteration();
      if (!trails.Hidden) Check(trails);
      if (!volume.Hidden) Check(volume);
    }

    private void Tick(object sender, EventArgs args)
    {
      if (!active || busy || document.SolutionDepth != 0) return;
      busy = true;
      try
      {
        if (stopRequested != null) { Stop(stopRequested); return; }
        if (!ReferenceEquals(owner.OnPingDocument(), document) || owner.Locked ||
          !ReferenceEquals(Instances.ActiveCanvas == null ? null : Instances.ActiveCanvas.Document, document) ||
          !ReferenceEquals(RhinoDoc.ActiveDoc, rhinoDocument) || !document.Enabled || !GH_Document.EnableSolutions)
        {
          Stop("Stopped: recording document is no longer active");
          return;
        }
        RequireResetFalse();
        RequireSameIteration();
        if (document.Objects.OfType<GH_Timer>().Any(t => !t.Locked))
          throw new InvalidOperationException("A Trigger was enabled during recording. Keep Triggers paused.");

        if (phase == 0)
        {
          // Both previews must be visible when the solver assesses GPU output demand.
          trails.Hidden = false;
          volume.Hidden = false;
          // Publish current Progress and solve downstream camera controls before
          // capturing this pair. Do not wire Progress back into solver inputs.
          owner.ExpireSolution(false);
          RefreshPreviews();
          if (stopRequested != null) throw new OperationCanceledException();
          solver.ExpireSolution(false);
          document.NewSolution(false); // The only deliberate simulation step.
          Check(solver);
          int next = Iteration();
          if (next != expectedIteration + 1)
            throw new InvalidOperationException("Solver did not advance exactly once. Check Max Iterations and solver status.");
          expectedIteration = next;
          Check(trails);
          Check(volume);
          // Freeze this pair's animated view. Both captures restore this snapshot,
          // including after the volume preview's display-only refresh.
          camera.Dispose();
          camera = new ViewportInfo(view.ActiveViewport);
          volume.Hidden = true;
          view.Redraw();
          phase = 1;
        }
        else if (phase == 1)
        {
          pendingTrails = Path.Combine(root, "trails", "capture.pending.png");
          Capture(pendingTrails);
          trails.Hidden = true;
          volume.Hidden = false;
          RefreshPreviews(); // Rebuild volume display only, at the same iteration.
          view.Redraw();
          phase = 2;
        }
        else
        {
          pendingVolume = Path.Combine(root, "volume", "capture.pending.png");
          Capture(pendingVolume);
          RequireSameIteration();
          int pair = completed + 1;
          string filename = "frame_" + pair.ToString("D6") + ".png";
          string t = "trails/" + filename;
          string v = "volume/" + filename;
          File.Move(pendingTrails, Path.Combine(root, t));
          pendingTrails = Path.Combine(root, t);
          File.Move(pendingVolume, Path.Combine(root, v));
          pendingVolume = Path.Combine(root, v);
          manifest.WriteLine(pair + "," + expectedIteration + "," + t + "," + v);
          pendingTrails = null;
          pendingVolume = null;
          completed = pair;
          Update("Recording " + completed + "/" + pairCount);
          if (completed == pairCount) Stop("Complete: " + completed + " pairs");
          else phase = 0;
        }
      }
      catch (OperationCanceledException)
      {
        Stop(stopRequested ?? "Cancelled");
      }
      catch (Exception ex)
      {
        Stop("Error: " + ex.Message);
        owner.AddRuntimeMessage(GH_RuntimeMessageLevel.Error, ex.Message);
        RhinoApp.WriteLine("Nuclei recorder: " + ex.Message);
      }
      finally { busy = false; }
    }

    private void Capture(string path)
    {
      if (stopRequested != null) throw new OperationCanceledException();
      RequireSameIteration();
      view.ActiveViewport.SetViewProjection(camera, false);
      view.Redraw();
      var capture = new ViewCapture
      {
        Width = width, Height = height, DrawAxes = false, DrawGrid = false,
        DrawGridAxes = false, ScaleScreenItems = false, TransparentBackground = false
      };
      using (var bitmap = capture.CaptureToBitmap(view))
      {
        if (bitmap == null) throw new InvalidOperationException("Rhino viewport capture returned no image.");
        bitmap.Save(path, ImageFormat.Png);
      }
      if (stopRequested != null) throw new OperationCanceledException();
      RequireSameIteration();
    }

    private void Escape(object sender, EventArgs args) { RequestStop("Cancelled"); }

    public void RequestStop(string reason)
    {
      stopRequested = reason;
      if (!busy) Stop(reason);
    }

    public void Stop(string reason)
    {
      if (!active && manifest == null) return;
      active = false;
      clock.Stop();
      clock.Tick -= Tick;
      RhinoApp.EscapeKeyPressed -= Escape;
      clock.Dispose();
      if (manifest != null) { Cleanup(() => manifest.Dispose()); manifest = null; }
      // Only remove this run's unfinished temporary pair, never completed images.
      foreach (string path in new[] { pendingTrails, pendingVolume })
        if (path != null && File.Exists(path)) Cleanup(() => File.Delete(path));
      foreach (var saved in visibility) Cleanup(() => saved.Key.Hidden = saved.Value);
      visibility.Clear();
      camera.Dispose();
      Update(reason + " | " + root);
      rhinoDocument.Views.Redraw();
      RhinoApp.WriteLine(Status);
    }

    private static void Cleanup(Action action)
    {
      try { action(); }
      catch (Exception ex) { RhinoApp.WriteLine("Nuclei recorder cleanup: " + ex.Message); }
    }

    private void Update(string text)
    {
      Status = text;
      owner.Message = active ? completed + "/" + pairCount + " pairs" : text.Split('|')[0].Trim();
      // Re-solve this script to publish Status/Progress to connected panels.
      // Expiring only the recorder leaves the simulation solver's state intact.
      if (ReferenceEquals(owner.OnPingDocument(), document) && document.Enabled)
        document.ScheduleSolution(1, d =>
        {
          if (ReferenceEquals(owner.OnPingDocument(), d)) owner.ExpireSolution(false);
        });
      if (Instances.ActiveCanvas != null) Instances.ActiveCanvas.Invalidate();
    }
  }
}
