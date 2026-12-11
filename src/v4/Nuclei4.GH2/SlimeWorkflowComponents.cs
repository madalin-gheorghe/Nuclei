using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using Grasshopper2.Components;
using Grasshopper2.Data;
using Grasshopper2.Display;
using Grasshopper2.Doc;
using Grasshopper2.Parameters;
using Grasshopper2.UI;
using GrasshopperIO;
using Nuclei4;
using Rhino.Geometry;

namespace Nuclei4.GH2
{
    static class Gh2Input
    {
        internal static decimal MinDecimal => decimal.MinValue;
        internal static decimal MaxDecimal => decimal.MaxValue;
        internal static UiNumber Number(double value) => UiNumber.Standard(MinDecimal, MaxDecimal, (decimal)value, 4);
        internal static UiInteger Integer(int value) => new UiInteger(int.MinValue, int.MaxValue, value);
    }

    [IoId("c1b9afbb-51b0-4856-8a06-e08f43e2aa11")]
    public sealed class ConstructVoxels : NucleiGh2Component
    {
        static readonly object SingleInstanceGate = new object();
        VoxelField field;
        double size = 1.0;
        int x = 100, y = 100, z = 1;
        Box? previewBounds;

        public ConstructVoxels() : base(new Nomen("Construct Voxels", "Construct Voxels", "Nuclei", "Environment")) { }
        public ConstructVoxels(IReader reader) : base(Gh2ComponentNames.MatchPortName(reader, "out", 0, "Voxel Field", "Output Voxels")) { }

        protected override void BeforeProcess(Solution solution)
        {
            base.BeforeProcess(solution);
            Document document = Document;
            if (document == null) return;

            // V4 keeps one Construct Voxels instance per document because it
            // updates shared voxel-space state. Preserve that document invariant
            // in GH2 and deterministically keep the first instance in object order.
            lock (SingleInstanceGate)
            {
                ConstructVoxels[] instances = document.Objects.PrimaryAndSecondary
                    .OfType<ConstructVoxels>()
                    .ToArray();
                for (int i = 1; i < instances.Length; i++)
                {
                    document.Objects.Remove(instances[i]);
                }
            }
        }

        public override bool DisplayCapable => true;

        public override BoundingBox DisplayBounds() => previewBounds?.BoundingBox ?? BoundingBox.Empty;

        public override void DisplayFaces(Rhino.Display.DisplayPipeline pipeline, Guises guises, ref BoundingBox bounds)
        {
            if (pipeline == null || Display == ObjectDisplay.Hidden || !previewBounds.HasValue) return;
            Box box = previewBounds.Value;
            bounds = box.BoundingBox;
            pipeline.DrawBox(box, Color.Purple);
        }

        protected override void AddInputs(InputAdder a)
        {
            a.AddNumber("Voxel Size", "voxelSize", "Size of one voxel in model units.", Gh2Input.Number(1.0), Access.Item, Requirement.MustExist);
            a.AddInteger("X Voxels", "xVoxels", "Voxel count along X.", Gh2Input.Integer(100), Access.Item, Requirement.MustExist);
            a.AddInteger("Y Voxels", "yVoxels", "Voxel count along Y.", Gh2Input.Integer(100), Access.Item, Requirement.MustExist);
            a.AddInteger("Z Voxels", "zVoxels", "Voxel count along Z.", Gh2Input.Integer(1), Access.Item, Requirement.MustExist);
        }
        protected override void AddOutputs(OutputAdder a) => a.AddGeneric("Output Voxels", "voxels", "Voxel field.", Access.Item);
        protected override void Process(IDataAccess a)
        {
            a.GetItem(0, out double s); a.GetItem(1, out int rx); a.GetItem(2, out int ry); a.GetItem(3, out int rz);
            Globals.voxelSize = s;
            if (!(s > 0)) s = 1.0;
            rx = Math.Max(1, rx); ry = Math.Max(1, ry); rz = Math.Max(1, rz);
            bool sameGrid = field != null && x == rx && y == ry && z == rz
                && Math.Abs(size - s) < 1e-12;
            if (!sameGrid)
            {
                field = new VoxelField(VoxelGridData.CreateFullDomain(rx, ry, rz, s));
                size = s; x = rx; y = ry; z = rz;
            }
            previewBounds = new Box(Plane.WorldXY,
                new Interval(0, rx * s),
                new Interval(0, ry * s),
                new Interval(0, rz * s));
            long voxelCount = (long)rx * ry * rz;
            a.AddMessage(Message.Remark("Voxels: " + voxelCount,
                "Total number of voxels in the constructed field."));
            a.SetItem(0, field);
        }
    }

    [IoId("e0d3ee8d-d46c-4cda-87c3-b6ced5f6ca4a")]
    [DoNotOptimiseConstructor]
    public sealed class SlimeParticleGroup : NucleiGh2Component
    {
        static readonly Color DefaultColor = Color.FromArgb(125, 220, 255, 0);
        VoxelField lastField;
        ParticleGroup group;
        double lastSpeed, lastDistance, lastSensorAngle, lastRotation, lastDeposit, lastWander;
        int lastCount;
        Color lastColor;
        Point3d[] lastPoints;

        public SlimeParticleGroup() : base(new Nomen("Construct Slime Particles", "Construct Slime Particles", "Nuclei", "Particles"))
        {
            var colourInput = (Grasshopper2.Parameters.Standard.ColourParameter)Parameters.Inputs.ElementAt(9);
            colourInput.Set(new[] { Grasshopper2.Types.Colour.Colour.FromGdi(DefaultColor) });
        }
        public SlimeParticleGroup(IReader reader) : base(reader) { }
        protected override void AddInputs(InputAdder a)
        {
            a.AddGeneric("Voxel Field", "voxels", "Voxel field used to seed particles.", Access.Item, Requirement.MustExist);
            a.AddPoint("Initial Particle Positions", "particlePos", "Optional initial particle positions.", Access.Twig, Requirement.MayBeMissing);
            a.AddInteger("Particle Count", "count", "Number to seed when no initial positions are supplied.", Gh2Input.Integer(0), Access.Item, Requirement.MustExist);
            a.AddNumber("Speed", "speed", "Particle movement speed.", Gh2Input.Number(1.3), Access.Item, Requirement.MustExist);
            a.AddNumber("Sensor Distance", "sensorDistance", "Maximum sensing distance.", Gh2Input.Number(6), Access.Item, Requirement.MustExist);
            a.AddNumber("Sensor Angle", "sensorAngle", "Sensing angle in degrees.", Gh2Input.Number(45), Access.Item, Requirement.MustExist);
            a.AddNumber("Rotation Angle", "rotationAngle", "Rotation angle in degrees.", Gh2Input.Number(45), Access.Item, Requirement.MustExist);
            a.AddNumber("Deposit", "deposit", "Chemoattractant deposited per particle.", Gh2Input.Number(1), Access.Item, Requirement.MustExist);
            a.AddNumber("Wander", "wander", "Random direction frequency from zero to one.", Gh2Input.Number(0), Access.Item, Requirement.MustExist);
            a.AddColour("Colour", "colour", "Particle display colour.", Access.Item, Requirement.MayBeMissing);
        }
        protected override void AddOutputs(OutputAdder a)
        {
            var output = a.AddGeneric("Output Particle Group", "particles", "V4 particle group.", Access.Item);
            output.Modifiers = output.Modifiers.WithFlatten();
        }
        protected override void Process(IDataAccess a)
        {
            VoxelField voxels = Gh2DataAccess.GetVoxelField(a, 0, 1.0);
            Point3d[] points = Gh2DataAccess.GetTwigItems<Point3d>(a, 1);
            a.GetItem(2, out int count); a.GetItem(3, out double speed); a.GetItem(4, out double distance);
            a.GetItem(5, out double sensorAngle); a.GetItem(6, out double rotation); a.GetItem(7, out double deposit);
            a.GetItem(8, out double wander); Color color = Gh2DataAccess.GetColour(a, 9);
            if (color.IsEmpty) color = DefaultColor;
            count = Math.Max(0, count);
            if (!SameInputs(voxels, points, count, speed, distance, sensorAngle, rotation, deposit, wander, color))
            {
                group = new ParticleGroup(speed, distance, (int)Math.Floor(sensorAngle), (int)Math.Floor(rotation), deposit, wander, -1, color);
                group.ant = false;
                group.particles = points.Length > 0
                    ? ParticleGenerator.CreateFromPointsInField(points, group, voxels)
                    : ParticleGenerator.CreateScatteredParticlesForField(count, group, voxels);
                lastField = voxels; lastPoints = (Point3d[])points.Clone(); lastCount = count;
                lastSpeed = speed; lastDistance = distance; lastSensorAngle = sensorAngle; lastRotation = rotation;
                lastDeposit = deposit; lastWander = wander; lastColor = color;
            }
            int particleCount = group != null && group.particles != null ? group.particles.Count : 0;
            a.AddMessage(Message.Remark("Particles: " + particleCount,
                "Number of slime particles generated for this particle group."));
            a.SetItem(0, group);
        }
        bool SameInputs(VoxelField voxels, Point3d[] points, int count, double speed, double distance, double sensorAngle, double rotation, double deposit, double wander, Color color)
        {
            if (group == null || !ReferenceEquals(lastField, voxels) || lastCount != count || lastSpeed != speed || lastDistance != distance
                || lastSensorAngle != sensorAngle || lastRotation != rotation || lastDeposit != deposit || lastWander != wander || lastColor != color
                || lastPoints.Length != points.Length) return false;
            for (int i = 0; i < points.Length; i++) if (lastPoints[i] != points[i]) return false;
            return true;
        }
    }

    [IoId("9f63ca61-2b39-45d0-a00e-70d4dd7f391a")]
    public sealed class SolverGpu : NucleiGh2Component
    {
        static readonly Name Gh1SolutionSemanticsKey = new Name("Gh1SolutionSemantics");
        static readonly SemaphoreSlim GpuContextGate = new SemaphoreSlim(1, 1);
        bool gh1SolutionSemantics;
        bool gh1ExternalSolutions;
        string interfaceUpgradeIssue;
        Grasshopper2.Parameters.Standard.IntegerParameter legacyMaximum;
        IGh2GpuBackend engine;
        Gh2GpuSolverOutputSink sink;
        SolverGpuInputSnapshot snapshot;
        VoxelField outputField;
        VoxelField sourceField;
        ParticleGroup[] sourceGroups;
        int[] sourceGroupCounts;
        bool[] sourceGroupKinds;
        int[] liveGroupPopulations;
        bool sourceWrapBoundaries;
        SolverGpuSettings settings;
        int iteration;
        int maxIterations = 100000;
        int lastParticleSyncIteration;
        int lastVoxelSyncIteration;
        bool runAfterSolution;
        readonly object continuationGate = new object();
        Solution pendingContinuation;
        Document continuationDocument;
        int continuationVersion;
        System.Threading.Timer continuationTimer;
        int queuedContinuationVersion;
        const double ContinuationIntervalMilliseconds = 1000.0 / 30.0;
        const double VolumePreviewContinuationIntervalMilliseconds = 250.0;
        readonly System.Diagnostics.Stopwatch continuationClock = System.Diagnostics.Stopwatch.StartNew();
        double nextContinuationMilliseconds;
        bool particleGpuPreviewEnabled;
        bool particleGpuTrailPreviewEnabled;
        int particleGpuTrailPreviewSize;
        string status = "Ready";
        string gpuFaultMessage;
        string gpuFaultStatus;

        public SolverGpu() : base(new Nomen("Solver GPU", "GPU Solver", "Nuclei", "Solver")) { Threading = ThreadingState.SingleThreaded; DocumentChanged += OnDocumentChanged; }
        public SolverGpu(IReader reader) : this(Gh2SolverArchiveUpgrade.Prepare(reader), true) { }
        private SolverGpu(IReader reader, bool prepared) : base(reader)
        {
            gh1SolutionSemantics = reader.TryRead(Gh1SolutionSemanticsKey, false);
            gh1ExternalSolutions = reader.TryRead(new Name("Gh1ExternalSolutions"), false);
            interfaceUpgradeIssue = reader.TryRead(new Name("InterfaceUpgradeIssue"), "");
            if (reader.HasNode(new Name("LegacyMaximum")))
                legacyMaximum = new Grasshopper2.Parameters.Standard.IntegerParameter(reader.FindReader(new Name("LegacyMaximum")));
            Threading = ThreadingState.SingleThreaded; DocumentChanged += OnDocumentChanged;
        }
        internal void EnableGh1SolutionSemantics(bool externalSolutions) { gh1SolutionSemantics = true; gh1ExternalSolutions = externalSolutions; }
        public override void Store(IWriter writer)
        {
            if (gh1SolutionSemantics) writer.Boolean(Gh1SolutionSemanticsKey, true);
            if (gh1ExternalSolutions) writer.Boolean(new Name("Gh1ExternalSolutions"), true);
            if (!string.IsNullOrEmpty(interfaceUpgradeIssue)) writer.String(new Name("InterfaceUpgradeIssue"), interfaceUpgradeIssue);
            if (legacyMaximum != null) writer.Storable(new Name("LegacyMaximum"), legacyMaximum);
            base.Store(writer);
        }
        protected override void AddInputs(InputAdder a)
        {
            a.AddBoolean("Reset", "reset", "Reset the GPU session from current inputs.", Access.Item, Requirement.MayBeMissing);
            a.AddBoolean("Run", "run", "Run continuously; false holds the current state. Migrated external-solution graphs advance once per external solution.", Access.Item, Requirement.MayBeMissing);
            a.AddGeneric("Voxels", "voxels", "Input voxel field.", Access.Item, Requirement.MayBeMissing);
            var particleGroups = a.AddGeneric("Particles", "particles", "Input particle groups.", Access.Tree, Requirement.MayBeMissing);
            particleGroups.Modifiers = particleGroups.Modifiers.WithFlatten();
            var settings = a.AddText("Solver Settings", "settings", "V4 solver settings strings.", Access.Tree, Requirement.MayBeMissing);
            settings.Modifiers = settings.Modifiers.WithFlatten();
        }
        protected override void AddOutputs(OutputAdder a)
        {
            a.AddGeneric("Output Particles", "particles", "V4 aggregate particle list output.", Access.Item);
            a.AddGeneric("Output Voxels", "voxels", "Solver voxel field output.", Access.Item);
            a.AddText("GPU Status", "status", "Current GPU session status and iteration.", Access.Item);
        }
        protected override void Process(IDataAccess a)
        {
            a.Solution.Token.ThrowIfCancellationRequested();
            if (!string.IsNullOrEmpty(interfaceUpgradeIssue) || legacyMaximum != null)
            {
                string issue = legacyMaximum != null ? "Upgrading Max to Solver Iterations; waiting for document load." : interfaceUpgradeIssue;
                Label = "Upgrade required\nIteration: " + iteration;
                a.SetItem(2, "Upgrade required\nIteration: " + iteration + "\n" + issue);
                a.AddError(issue, "Original controls were not reconnected to other ports. Review this graph and replace the solver where removed controls cannot be translated.");
                runAfterSolution = false;
                return;
            }
            VoxelField voxels = Gh2DataAccess.GetVoxelField(a, 2, Globals.voxelSize);
            ParticleGroup[] particles = Gh2DataAccess.GetTreeItems<ParticleGroup>(a, 3);
            a.GetItem(1, out bool run);
            bool reset = true;
            if (a.GetItem(0, out bool resetInput)) reset = resetInput;
            string[] settingStrings = Gh2DataAccess.GetTreeItems<string>(a, 4);
            SolverGpuSettings requestedSettings = SolverGpuSettings.FromStrings(settingStrings);
            int maxIterations = Math.Max(0, requestedSettings.MaxIterations);
            this.maxIterations = maxIterations;
            requestedSettings.MaxIterations = maxIterations;
            bool faultLatched = !string.IsNullOrEmpty(gpuFaultMessage) && !reset;
            bool resetNow = voxels != null
                && (reset || (!faultLatched && (engine == null || !ReferenceEquals(sourceField, voxels) || !SameGroups(sourceGroups, particles)
                    || !StateMatches(voxels, particles))));
            bool inputSettingsSupported = true;
            if (resetNow)
            {
                try { ResetSession(voxels, particles, requestedSettings, a.Solution.Token); }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { LatchGpuFault("GPU reset failed: " + ex.Message, "GPU reset error"); }
            }
            else if (voxels == null && gpuFaultMessage == null)
                DisposeSession();
            else if (engine != null)
            {
                GpuContextGate.Wait(a.Solution.Token);
                Exception updateError = null;
                try
                {
                    settings = requestedSettings;
                    if (settings.DynamicPopulation && liveGroupPopulations != null)
                    {
                        int livePopulation;
                        if (engine.TryCompletePopulationReadback(liveGroupPopulations, out livePopulation))
                            sink.SetParticleCount(livePopulation);
                    }

                    bool groupVisualMetadataChanged = sink.ApplyLiveGroupSettings(particles, liveGroupPopulations);
                    SolverGpuInputSnapshot.CaptureRuntimeGroupSettings(
                        particles, snapshot.ParticleGroups, liveGroupPopulations,
                        out float[] groupData0, out float[] groupData1,
                        out _, out _);
                    float[] groupColors = SolverGpuInputSnapshot.CaptureGroupColors(particles);
                    inputSettingsSupported = engine.UpdateGroupSettings(groupData0, groupData1, groupColors);
                    if (inputSettingsSupported && iteration < maxIterations)
                        inputSettingsSupported = UpdateLiveVoxelBehaviorFields(voxels, particles);

                    ConfigureGpuParticlePreviewPasses(groupVisualMetadataChanged);
                    if (!inputSettingsSupported) status = "GPU input update unsupported";
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    inputSettingsSupported = false;
                    updateError = ex;
                }
                finally { GpuContextGate.Release(); }
                if (updateError != null)
                    LatchGpuFault("GPU particle settings update failed: " + updateError.Message, "GPU settings error");
            }
            bool populationCapacityExceeded = !reset && engine != null
                && !engine.SupportsPopulationCapacity(requestedSettings);
            string populationCapacityWarning = populationCapacityExceeded
                ? "Requested maximum population " + requestedSettings.MaximumPopulation
                    + " exceeds allocated GPU capacity " + engine.ParticleCapacity
                    + ". Set the maximum to " + engine.ParticleCapacity
                    + " or less to resume from this state, or Reset to allocate the requested maximum."
                : null;
            if (populationCapacityExceeded)
                a.AddWarning(populationCapacityWarning, "The current GPU state and iteration are retained.");
            // An explicit Run request also schedules migrated documents. The
            // external-solution flag only supplies legacy single steps when
            // Run is off; it must not suppress the user's continuous Run.
            runAfterSolution = engine != null && gpuFaultMessage == null && run && !reset && !populationCapacityExceeded && iteration < maxIterations;
            bool particleOutputDemanded = NeedsOutputData(Parameters.Outputs.ElementAt(0));
            bool voxelOutputDemanded = NeedsOutputData(Parameters.Outputs.ElementAt(1));
            bool stepAfterImplicitReset = gh1SolutionSemantics && resetNow && !reset;
            if (engine != null && (!resetNow || stepAfterImplicitReset) && !reset && !populationCapacityExceeded && inputSettingsSupported && (run || gh1ExternalSolutions) && iteration < maxIterations)
            {
                try
                {
                    GpuContextGate.Wait(a.Solution.Token);
                    try
                    {
                        a.Solution.Token.ThrowIfCancellationRequested();
                        if (stepAfterImplicitReset)
                        {
                            // GH1 enables visible preview passes before its
                            // reset-and-step solution. The step itself creates
                            // the first frame; refreshing here would dispatch
                            // the same trail iteration twice and reset history.
                            ConfigureGpuParticlePreviewPasses(false, false);
                        }
                        settings.MaxIterations = maxIterations;
                        GpuStepDemand demand = GpuStepDemand.None;
                        if (particleOutputDemanded) demand |= GpuStepDemand.SynchronizeParticles;
                        if (voxelOutputDemanded) demand |= GpuStepDemand.SynchronizeVoxels;
                        GpuFullSolverStepResult result = engine.Step(settings, new GpuStepRequest(iteration, demand));
                        if (result.SyncedParticles) lastParticleSyncIteration = iteration + 1;
                        if (result.SyncedParticles) liveGroupPopulations = sink.CaptureGroupPopulations();
                        if (result.SyncedVoxels) lastVoxelSyncIteration = iteration + 1;
                    }
                    finally { GpuContextGate.Release(); }
                    iteration++;
                    status = iteration >= maxIterations ? "Complete" : "Running";
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    LatchGpuFault("GPU solver failed: " + ex.Message, "GPU solver error");
                }
            }
            else if (populationCapacityExceeded) status = "Paused: population capacity " + engine.ParticleCapacity;
            else if (engine != null && !resetNow && inputSettingsSupported) status = iteration >= maxIterations ? "Complete" : "Held";
            else if (engine == null && gpuFaultMessage == null) status = "Ready";
            if (engine != null)
            {
                try
                {
                    GpuContextGate.Wait(a.Solution.Token);
                    try
                    {
                        a.Solution.Token.ThrowIfCancellationRequested();
                        if (particleOutputDemanded && lastParticleSyncIteration < iteration)
                        {
                            engine.SynchronizeParticleOutput(settings, Math.Max(0, iteration - 1));
                            lastParticleSyncIteration = iteration;
                            liveGroupPopulations = sink.CaptureGroupPopulations();
                        }
                        if (voxelOutputDemanded && lastVoxelSyncIteration < iteration)
                        {
                            engine.SynchronizeVoxelOutput();
                            lastVoxelSyncIteration = iteration;
                        }
                    }
                    finally { GpuContextGate.Release(); }
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { LatchGpuFault("GPU output readback failed: " + ex.Message, "GPU readback error"); }
            }
            if (gpuFaultMessage != null)
            {
                status = gpuFaultStatus + ": " + gpuFaultMessage;
                a.AddError(gpuFaultMessage, "Press Reset to recreate the GPU session.");
            }
            Label = (gpuFaultStatus ?? status) + "\nIteration: " + iteration;
            a.SetItem(0, snapshot != null ? snapshot.Particles : new ParticleList());
            a.SetItem(1, outputField ?? voxels);
            a.SetItem(2, status + "\nIteration: " + iteration
                + (populationCapacityExceeded ? "\n" + populationCapacityWarning : ""));
        }
        protected override void PostProcess(Solution solution, FleetingCustomData customData)
        {
            base.PostProcess(solution, customData);
            if (!runAfterSolution || gpuFaultMessage != null || iteration >= maxIterations || Document == null || solution.Token.IsCancellationRequested) return;
            // Wait off the UI timer queue, then marshal only the actual graph
            // continuation to the UI thread. No compute or Rhino work runs here.
            lock (continuationGate)
            {
                pendingContinuation = solution;
                continuationDocument = Document;
                ++continuationVersion;
                if (continuationTimer == null)
                    continuationTimer = new System.Threading.Timer(QueueContinuation, null, Timeout.Infinite, Timeout.Infinite);
                if (nextContinuationMilliseconds <= 0)
                    nextContinuationMilliseconds = continuationClock.Elapsed.TotalMilliseconds + ContinuationInterval();
                ArmContinuationLocked();
            }
        }

        void ArmContinuationLocked()
        {
            int delay = Math.Max(1, (int)Math.Ceiling(nextContinuationMilliseconds - continuationClock.Elapsed.TotalMilliseconds));
            continuationTimer?.Change(delay, Timeout.Infinite);
        }

        void QueueContinuation(object state)
        {
            try { QueueContinuationCore(); }
            catch (Exception ex)
            {
                lock (continuationGate)
                {
                    pendingContinuation = null;
                    continuationDocument = null;
                    queuedContinuationVersion = 0;
                    nextContinuationMilliseconds = 0;
                }
                // Thread-pool exceptions must not escape and terminate Rhino.
                if (Document != null) LatchGpuFault("GPU continuation dispatch failed: " + ex.Message, "GPU scheduling error");
            }
        }

        void QueueContinuationCore()
        {
            int version;
            lock (continuationGate)
            {
                Solution completed = pendingContinuation;
                Document document = continuationDocument;
                if (completed == null || document == null || document != Document || !runAfterSolution
                    || completed.Token.IsCancellationRequested || completed.Phase == SolutionPhase.Cancelled
                    || completed.Phase == SolutionPhase.Faulted || gpuFaultMessage != null || iteration >= maxIterations
                    || !SolutionServer.EnableSolutions)
                {
                    pendingContinuation = null;
                    continuationDocument = null;
                    nextContinuationMilliseconds = 0;
                    return;
                }
                if (completed.Phase != SolutionPhase.Completed || document.Solution.State.CurrentlyRunning != null
                    || queuedContinuationVersion != 0)
                {
                    continuationTimer?.Change(1, Timeout.Infinite);
                    return;
                }
                if (continuationClock.Elapsed.TotalMilliseconds < nextContinuationMilliseconds)
                {
                    ArmContinuationLocked();
                    return;
                }
                version = continuationVersion;
                queuedContinuationVersion = version;
            }
            // Never marshal while holding the gate. The UI may be cancelling a
            // solution whose PostProcess callback needs the same gate.
            Eto.Forms.Application.Instance.AsyncInvoke(() => ContinueOnUiThread(version));
        }

        void ContinueOnUiThread(int version)
        {
            try
            {
                Document document;
                lock (continuationGate)
                {
                    if (queuedContinuationVersion == version) queuedContinuationVersion = 0;
                    if (version != continuationVersion) return;
                    Solution completed = pendingContinuation;
                    document = continuationDocument;
                    pendingContinuation = null;
                    continuationDocument = null;
                    if (completed == null || completed.Token.IsCancellationRequested || completed.Phase != SolutionPhase.Completed
                        || document != Document || document == null || !runAfterSolution || gpuFaultMessage != null
                        || iteration >= maxIterations || !SolutionServer.EnableSolutions
                        || document.Solution.State.CurrentlyRunning != null)
                    {
                        nextContinuationMilliseconds = 0;
                        return;
                    }
                    // Missed deadlines are dropped; never issue catch-up bursts.
                    nextContinuationMilliseconds = continuationClock.Elapsed.TotalMilliseconds + ContinuationInterval();
                }
                Expire();
                document.Solution.Start(SolutionMode.Regular);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { LatchGpuFault("GPU continuation failed: " + ex.Message, "GPU scheduling error"); }
        }

        double ContinuationInterval()
        {
            // A live 3D volume draw shares Rhino's UI thread with the next
            // solution. Leave time for canvas interaction between redraws.
            return Gh2GpuVoxelPreviewProviders.HasRecent3dPreview(outputField)
                ? VolumePreviewContinuationIntervalMilliseconds
                : ContinuationIntervalMilliseconds;
        }

        void ResetSession(VoxelField voxels, ParticleGroup[] particles, SolverGpuSettings requestedSettings, CancellationToken token)
        {
            GpuContextGate.Wait(token);
            try
            {
                // Capture first so a reset that cannot construct its new backend
                // still leaves the reset-time CPU output available, as in V4.
                SolverGpuInputSnapshot nextSnapshot = SolverGpuInputSnapshot.Capture(
                    voxels, new List<ParticleGroup>(particles), requestedSettings.WrapBoundaries);
                DisposeSessionLocked();
                sourceField = voxels; sourceGroups = (ParticleGroup[])particles.Clone();
                sourceGroupCounts = CaptureGroupCounts(particles);
                sourceGroupKinds = CaptureGroupKinds(particles);
                settings = requestedSettings;
                snapshot = nextSnapshot;
                sink = new Gh2GpuSolverOutputSink(snapshot, snapshot.ParticleCount);
                outputField = snapshot.Field;
                liveGroupPopulations = sink.CaptureGroupPopulations();
                sourceWrapBoundaries = requestedSettings.WrapBoundaries;
                engine = Gh2GpuBackendFactory.Create(
                    GpuBackendKind.Direct3D11, snapshot, sink, settings,
                    false, false, false, 0, 1);
                particleGpuPreviewEnabled = false;
                outputField.GpuVolumeMeshProvider = CreateVolumeMeshOnDemand;
                outputField.DynamicStateSynchronizer = SynchronizeVoxelOutputOnDemand;
                if (snapshot.ParticleGroups.Length > 0)
                {
                    snapshot.Particles.GpuPreviewFrameProvider = CreateParticlePreviewFrameOnDemand;
                    snapshot.Particles.GpuTrailPreviewFrameProvider = CreateParticleTrailPreviewFrameOnDemand;
                }
                Gh2GpuVoxelPreviewProviders.Register(outputField, CreateVoxelPreviewFrameOnDemand);
                lastParticleSyncIteration = 0; lastVoxelSyncIteration = 0;
                gpuFaultMessage = null;
                gpuFaultStatus = null;
                status = "Reset";
                Label = status;
            }
            finally { GpuContextGate.Release(); }
        }

        void DisposeSession()
        {
            GpuContextGate.Wait();
            try { DisposeSessionLocked(); }
            finally { GpuContextGate.Release(); }
        }

        void LatchGpuFault(string message, string faultStatus)
        {
            GpuContextGate.Wait();
            try
            {
                gpuFaultMessage = message;
                gpuFaultStatus = faultStatus;
                status = faultStatus + ": " + message;
                runAfterSolution = false;

                // Retain the CPU snapshot, output field and iteration, but remove
                // callbacks that could enter a failed or disposed GPU session.
                if (snapshot != null)
                {
                    snapshot.Particles.GpuPreviewFrameProvider = null;
                    snapshot.Particles.GpuTrailPreviewFrameProvider = null;
                }
                if (outputField != null)
                {
                    outputField.GpuVolumeMeshProvider = null;
                    outputField.DynamicStateSynchronizer = null;
                    Gh2GpuVoxelPreviewProviders.Register(outputField, null);
                }
                IGh2GpuBackend failedEngine = engine;
                engine = null;
                try { failedEngine?.Dispose(); }
                catch { /* Keep the original GPU failure visible and latched. */ }
            }
            finally { GpuContextGate.Release(); }
        }

        void DisposeSessionLocked()
        {
            if (snapshot != null && snapshot.ParticleGroups.Length > 0)
            {
                snapshot.Particles.GpuPreviewFrameProvider = null;
                snapshot.Particles.GpuTrailPreviewFrameProvider = null;
            }
            if (outputField != null)
            {
                outputField.GpuVolumeMeshProvider = null;
                outputField.DynamicStateSynchronizer = null;
                Gh2GpuVoxelPreviewProviders.Register(outputField, null);
            }
            engine?.Dispose(); engine = null; sink = null; snapshot = null; settings = null;
            outputField = null; sourceField = null; sourceGroups = null; sourceGroupCounts = null; sourceGroupKinds = null;
            liveGroupPopulations = null; sourceWrapBoundaries = false; iteration = 0; runAfterSolution = false;
            particleGpuPreviewEnabled = false;
            particleGpuTrailPreviewEnabled = false;
            particleGpuTrailPreviewSize = 0;
            lastParticleSyncIteration = 0; lastVoxelSyncIteration = 0;
        }

        GpuParticlePreviewFrame CreateParticlePreviewFrameOnDemand()
        {
            if (engine == null) return null;
            GpuContextGate.Wait();
            try
            {
                if (engine == null) return null;
                if (!particleGpuPreviewEnabled)
                {
                    engine.SetSharedParticlePreviewEnabled(true);
                    engine.RefreshParticlePreview(settings, SolverGpuDimensionMode.FromResolution(
                        snapshot.Field.ResX, snapshot.Field.ResY, snapshot.Field.ResZ), iteration);
                    particleGpuPreviewEnabled = true;
                }
                return engine.CreateParticlePreviewFrame();
            }
            finally { GpuContextGate.Release(); }
        }

        GpuDensityFieldPreviewFrame CreateVoxelPreviewFrameOnDemand(int valueIndex, float minimum, float maximum, int scale)
        {
            if (engine == null) return null;
            GpuContextGate.Wait();
            try
            {
                if (engine == null) return null;
                return engine.CreateVoxelFieldPreviewFrame(
                    valueIndex,
                    SolverGpuDimensionMode.FromResolution(snapshot.Field.ResX, snapshot.Field.ResY, snapshot.Field.ResZ),
                    minimum,
                    maximum,
                    scale);
            }
            finally { GpuContextGate.Release(); }
        }

        GpuVolumeMeshResult CreateVolumeMeshOnDemand(float isoValue, int maximumTriangles, int smoothingIterations)
        {
            if (engine == null) return null;
            GpuContextGate.Wait();
            try
            {
                if (engine == null) return null;
                return engine.CreateDensityMesh(isoValue, maximumTriangles, smoothingIterations);
            }
            finally { GpuContextGate.Release(); }
        }

        void SynchronizeVoxelOutputOnDemand()
        {
            GpuContextGate.Wait();
            try
            {
                if (engine == null || outputField == null || lastVoxelSyncIteration >= iteration) return;
                engine.SynchronizeVoxelOutput();
                lastVoxelSyncIteration = iteration;
            }
            finally { GpuContextGate.Release(); }
        }

        GpuParticleTrailPreviewFrame CreateParticleTrailPreviewFrameOnDemand()
        {
            if (engine == null || settings == null || settings.TrailSize <= 1) return null;
            GpuContextGate.Wait();
            try
            {
                if (engine == null || settings == null || settings.TrailSize <= 1) return null;
                if (!particleGpuTrailPreviewEnabled || particleGpuTrailPreviewSize != settings.TrailSize)
                {
                    engine.SetSharedParticleTrailPreviewEnabled(true, settings.TrailSize);
                    engine.RefreshParticleTrailPreview(settings, SolverGpuDimensionMode.FromResolution(
                        snapshot.Field.ResX, snapshot.Field.ResY, snapshot.Field.ResZ), iteration);
                    particleGpuTrailPreviewEnabled = true;
                    particleGpuTrailPreviewSize = settings.TrailSize;
                }
                return engine.CreateParticleTrailPreviewFrame();
            }
            finally { GpuContextGate.Release(); }
        }

        static bool SameGroups(ParticleGroup[] left, ParticleGroup[] right)
        {
            if (left == null || right == null || left.Length != right.Length) return false;
            for (int i = 0; i < left.Length; i++) if (!ReferenceEquals(left[i], right[i])) return false;
            return true;
        }

        bool StateMatches(VoxelField field, ParticleGroup[] groups)
        {
            if (snapshot == null || field.ResX != snapshot.ResX || field.ResY != snapshot.ResY || field.ResZ != snapshot.ResZ
                || Math.Abs(field.VoxelSize - snapshot.Field.VoxelSize) >= 0.000001)
                return false;
            if (sourceGroupCounts == null || sourceGroupKinds == null || groups.Length != sourceGroupCounts.Length)
                return false;
            for (int i = 0; i < groups.Length; i++)
            {
                ParticleGroup group = groups[i];
                int count = group != null && group.particles != null ? group.particles.Count : 0;
                bool ant = group != null && group.ant;
                if (count != sourceGroupCounts[i] || ant != sourceGroupKinds[i]) return false;
            }
            return true;
        }

        static int[] CaptureGroupCounts(ParticleGroup[] groups)
        {
            int[] counts = new int[groups != null ? groups.Length : 0];
            for (int i = 0; i < counts.Length; i++)
                counts[i] = groups[i] != null && groups[i].particles != null ? groups[i].particles.Count : 0;
            return counts;
        }

        static bool[] CaptureGroupKinds(ParticleGroup[] groups)
        {
            bool[] kinds = new bool[groups != null ? groups.Length : 0];
            for (int i = 0; i < kinds.Length; i++) kinds[i] = groups[i] != null && groups[i].ant;
            return kinds;
        }

        bool UpdateLiveVoxelBehaviorFields(VoxelField inputField, ParticleGroup[] inputGroups)
        {
            bool wrapBoundaries = settings != null && settings.WrapBoundaries;
            if (ReferenceEquals(inputField, sourceField) && wrapBoundaries == sourceWrapBoundaries) return true;

            SolverGpuInputSnapshot fieldSnapshot = SolverGpuInputSnapshot.CaptureVoxelFields(
                inputField, new List<ParticleGroup>(inputGroups), wrapBoundaries);
            if (fieldSnapshot.ResX != snapshot.ResX || fieldSnapshot.ResY != snapshot.ResY || fieldSnapshot.ResZ != snapshot.ResZ)
                return false;
            if (!engine.UpdateVoxelBehaviorFields(fieldSnapshot)) return false;

            if (outputField != null)
            {
                outputField.GpuVolumeMeshProvider = null;
                outputField.DynamicStateSynchronizer = null;
                Gh2GpuVoxelPreviewProviders.Register(outputField, null);
            }
            outputField = fieldSnapshot.Field;
            sink.UpdateVoxelField(outputField);
            outputField.GpuVolumeMeshProvider = CreateVolumeMeshOnDemand;
            outputField.DynamicStateSynchronizer = SynchronizeVoxelOutputOnDemand;
            Gh2GpuVoxelPreviewProviders.Register(outputField, CreateVoxelPreviewFrameOnDemand);
            sourceWrapBoundaries = wrapBoundaries;
            lastParticleSyncIteration = -1;
            lastVoxelSyncIteration = -1;
            return true;
        }

        void ConfigureGpuParticlePreviewPasses(bool groupVisualMetadataChanged, bool refresh = true)
        {
            if (engine == null || settings == null) return;
            bool particlePreview = HasVisiblePreviewRecipient(Parameters.Outputs.ElementAt(0), typeof(Gh2ParticlePreviewComponent));
            bool trailPreview = HasVisiblePreviewRecipient(Parameters.Outputs.ElementAt(0), typeof(ParticleTrailPreview));
            bool refreshParticlePreview = particlePreview && (!particleGpuPreviewEnabled || groupVisualMetadataChanged);
            bool refreshTrailPreview = trailPreview && settings.TrailSize > 1
                && (!particleGpuTrailPreviewEnabled || particleGpuTrailPreviewSize != settings.TrailSize || groupVisualMetadataChanged);
            engine.SetSharedParticlePreviewEnabled(particlePreview);
            particleGpuPreviewEnabled = particlePreview;
            engine.SetSharedParticleTrailPreviewEnabled(trailPreview, settings.TrailSize);
            particleGpuTrailPreviewEnabled = trailPreview && settings.TrailSize > 1;
            particleGpuTrailPreviewSize = particleGpuTrailPreviewEnabled ? settings.TrailSize : 0;
            if (refresh)
            {
                SolverGpuDimensionMode dimensionMode = SolverGpuDimensionMode.FromResolution(
                    snapshot.Field.ResX, snapshot.Field.ResY, snapshot.Field.ResZ);
                if (refreshParticlePreview) engine.RefreshParticlePreview(settings, dimensionMode, iteration);
                if (refreshTrailPreview) engine.RefreshParticleTrailPreview(settings, dimensionMode, iteration);
            }
        }

        bool NeedsOutputData(IParameter output)
        {
            return HasDemandingRecipient(output, new HashSet<IParameter>());
        }

        bool HasDemandingRecipient(IParameter source, HashSet<IParameter> visited)
        {
            if (source == null || source.Outputs == null) return false;
            for (int recipientIndex = 0; recipientIndex < source.Outputs.Count; recipientIndex++)
            {
                IParameter recipient = Document?.Objects?.FindParameter(source.Outputs[recipientIndex]);
                if (recipient == null) return true;
                if (!visited.Add(recipient)) continue;
                Component owner = GetOwningComponent(recipient);
                if (IsGpuPreview(owner)) continue;
                // V4's volume converter uses the GPU mesh provider and asks for
                // dynamic-field readback on demand via VoxelField. Do not turn
                // that consumer into per-step solver output demand.
                if (owner is Gh2VolumeToMesh) continue;

                bool hasDownstream = false;
                if (owner != null && owner.Parameters != null && owner.Parameters.Outputs != null)
                {
                    foreach (IParameter downstream in owner.Parameters.Outputs)
                    {
                        if (downstream != null && downstream.Outputs != null && downstream.Outputs.Count > 0)
                        {
                            hasDownstream = true;
                            if (HasDemandingRecipient(downstream, visited)) return true;
                        }
                    }
                }
                if (!hasDownstream) return true;
            }
            return false;
        }

        bool HasVisiblePreviewRecipient(IParameter output, Type previewType)
        {
            return HasVisiblePreviewRecipient(output, previewType, new HashSet<IParameter>());
        }

        bool HasVisiblePreviewRecipient(IParameter source, Type previewType, HashSet<IParameter> visited)
        {
            if (source == null || source.Outputs == null) return false;
            for (int recipientIndex = 0; recipientIndex < source.Outputs.Count; recipientIndex++)
            {
                IParameter recipient = Document?.Objects?.FindParameter(source.Outputs[recipientIndex]);
                if (recipient == null) continue;
                if (!visited.Add(recipient)) continue;
                Component owner = GetOwningComponent(recipient);
                if (owner != null && previewType.IsInstanceOfType(owner) && owner.Display != ObjectDisplay.Hidden) return true;
                if (IsGpuPreview(owner)) continue;
                if (owner?.Parameters?.Outputs == null) continue;
                foreach (IParameter downstream in owner.Parameters.Outputs)
                    if (HasVisiblePreviewRecipient(downstream, previewType, visited)) return true;
            }
            return false;
        }

        static bool IsGpuPreview(Component owner)
        {
            return owner is Gh2ParticlePreviewComponent
                || owner is ParticleTrailPreview
                || owner is Gh2VoxelPreviewComponent;
        }

        static Component GetOwningComponent(IParameter parameter)
        {
            // Parameter.Attributes.Owner is the parameter's own attributes;
            // the GH2 document hierarchy exposes its component via ParentObject.
            return parameter?.ParentObject as Component;
        }

        void OnDocumentChanged(object sender, EventArgs e)
        {
            Rhino.RhinoApp.Idle -= UpgradeMaximumOnIdle;
            if (Document != null && legacyMaximum != null) Rhino.RhinoApp.Idle += UpgradeMaximumOnIdle;
            lock (continuationGate)
            {
                ++continuationVersion;
                var timer = continuationTimer;
                continuationTimer = null;
                timer?.Dispose();
                queuedContinuationVersion = 0;
                nextContinuationMilliseconds = 0;
                pendingContinuation = null;
                continuationDocument = null;
            }
            if (Document == null) DisposeSession();
        }

        void UpgradeMaximumOnIdle(object sender, EventArgs e)
        {
            if (Document == null || legacyMaximum == null) { Rhino.RhinoApp.Idle -= UpgradeMaximumOnIdle; return; }
            if (Document.Solution.State.CurrentlyRunning != null) return;

            Rhino.RhinoApp.Idle -= UpgradeMaximumOnIdle;
            try
            {
                var limit = new Gh2Iterations();
                limit.Parameters.RemoveInput(0);
                limit.Parameters.AddInput(legacyMaximum);
                if (!Document.Objects.Add(limit, new Eto.Drawing.PointF(Attributes.Pivot.X - 240, Attributes.Pivot.Y + 160)))
                    throw new InvalidOperationException("Could not add Solver Iterations for legacy Max.");
                var input = legacyMaximum;
                foreach (Guid sourceId in input.Inputs.ToArray())
                {
                    var source = Document.Objects.FindParameter(sourceId);
                    if (source == null) throw new InvalidOperationException("Missing legacy Max source " + sourceId);
                    Connections.Connect(source, input, null);
                }
                if (!Connections.Connect(limit.Parameters.Outputs.First(), Parameters.Inputs.ElementAt(4), null))
                    throw new InvalidOperationException("Could not connect migrated Solver Iterations.");
                legacyMaximum = null;
                Expire();
            }
            catch (Exception ex) { interfaceUpgradeIssue = "Legacy Max upgrade failed: " + ex.Message; }
        }
    }

    [IoId("d25a5652-df41-47e4-b330-59c5525376f7")]
    public sealed class ParticlePositions : NucleiGh2Component
    {
        // Retain the old archive ID for loading only; new definitions use the
        // GH1-matched Extract Particle Positions component and its grouped tree.
        public ParticlePositions() : base(new Nomen("Particle Positions", "Positions", "Nuclei", "Particles").WithRank(Rank.Hidden)) { }
        public ParticlePositions(IReader reader) : base(reader) { }
        protected override void AddInputs(InputAdder a) => a.AddGeneric("Particles", "particles", "Aggregate V4 particle list.", Access.Item, Requirement.MayBeMissing);
        protected override void AddOutputs(OutputAdder a) => a.AddPoint("Positions", "particlePos", "Particle position list.", Access.Twig);
        protected override void Process(IDataAccess a)
        {
            a.GetItem(0, out ParticleList particles);
            var points = new List<Point3d>();
            if (particles != null) foreach (Particle p in particles) points.Add(p.pPlane.Origin);
            a.SetTwig(0, points.ToArray(), null, null);
        }
    }
}
