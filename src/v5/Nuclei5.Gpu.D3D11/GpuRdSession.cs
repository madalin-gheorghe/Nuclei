using System;
using System.IO;
using System.Runtime.InteropServices;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace Nuclei5
{
    internal enum RdField { A, B, Feed, Kill, Da, Db, Reaction, Activity, Obstacle, Angle, Strength, VelocityX, VelocityY }

    internal readonly struct GpuRdFieldView
    {
        internal readonly ID3D11Buffer Buffer;
        internal readonly ID3D11ShaderResourceView View;
        internal readonly ID3D11UnorderedAccessView WriteView;
        internal readonly int Count;
        internal readonly long Generation;

        internal GpuRdFieldView(ID3D11Buffer buffer, ID3D11ShaderResourceView view,
            ID3D11UnorderedAccessView writeView, int count, long generation)
        {
            Buffer = buffer;
            View = view;
            WriteView = writeView;
            Count = count;
            Generation = generation;
        }
    }

    internal sealed partial class GpuRdSession : IDisposable
    {
        const int Threads = 256;
        internal const int MaximumCells = 4 * 1024 * 1024;
        internal const int MaximumSubsteps = 64;
        static long nextLifetime;
        static readonly int ParameterBytes = Marshal.SizeOf<Parameters>();

        readonly ID3D11Device device;
        readonly ID3D11DeviceContext context;
        readonly bool ownsDevice;
        readonly int count;
        readonly Planes[] published = new Planes[2];
        readonly Planes[] next = new Planes[2];
        readonly Planes[] authored = new Planes[2];
        readonly float[][] authoredValues = new float[2][];
        readonly float[][] preparedMaps = new float[2][];
        readonly Planes[] reservedMaps = new Planes[2];
        readonly bool[] mapChanged = new bool[2];
        readonly Planes[] staged = new Planes[4 + RdSpatialData.ChannelCount];
        readonly Planes[] reservedTargets = new Planes[4 + RdSpatialData.ChannelCount];
        readonly bool[] hasStage = new bool[4 + RdSpatialData.ChannelCount];

        ID3D11Buffer parameters;
        ID3D11ComputeShader stepShader;
        ID3D11ComputeShader gatherShader;
        ID3D11ComputeShader previewShader;
        Planes previewScratch;
        ID3D11Buffer previewReadback;
        Parameters defaults;
        Parameters prepared;
        int preparedSubsteps, failAfterPass;
        bool disposed, invalid, integrating, readyToPublish;

        internal bool IsValid => !disposed && !invalid;
        internal long LifetimeGeneration { get; } = System.Threading.Interlocked.Increment(ref nextLifetime);
        internal long PublicationVersion { get; private set; }
        // Legacy preview and extraction caches compare this stamp to their captured state.
        internal long Generation => IsValid && !integrating ? PublicationVersion : -1;
        internal int Tick { get; private set; }
        internal int Substeps { get; private set; }
        internal long UpdateCount { get; private set; }
        internal long DispatchCount { get; private set; }
        internal long ParameterUploadBytes { get; private set; }
        internal long AuthoredMapUploadBytes { get; private set; }
        internal string LastFeedSource { get; private set; }
        internal string LastKillSource { get; private set; }
        internal long ExtractionBytes { get; private set; }
        internal long ExtractionIndexUploadBytes { get; private set; }
        internal long PreviewBytes { get; private set; }
        internal long DiagnosticBytes { get; private set; }
        internal int EssentialFieldBytes => count * sizeof(float) * 4;
        internal int OptionalFieldBytes => PlaneBytes(authored) + PlaneBytes(spatialMaps);
        internal int StagingFieldBytes => PlaneBytes(staged);
        internal int ReservedFieldBytes => PlaneBytes(reservedMaps) + PlaneBytes(reservedTargets) + PlaneBytes(reservedSpatial);
        internal bool SoftwareFallback { get; }

        int PlaneBytes(Planes[] planes)
        {
            int bytes = 0;
            foreach (var plane in planes)
                if (plane != null) bytes += count * sizeof(float);
            return bytes;
        }

        static void ValidateRuntime(float da, float db, float feed, float kill, float dt, int substeps)
        {
            if (!Finite(da) || !Finite(db) || da < 0 || db < 0 || !Finite(dt) || dt <= 0
                || 4.0 * dt * Math.Max(da, db) > 1.0)
                throw new ArgumentException("RD requires nonnegative diffusion, positive timestep and 4 × dt × max(Da, Db) ≤ 1.");
            if (!Unit(feed) || !Unit(kill))
                throw new ArgumentException("RD Feed and Kill must be in [0,1].");
            if (substeps < 1 || substeps > MaximumSubsteps)
                throw new ArgumentOutOfRangeException(nameof(substeps), "RD Substeps must be a whole number from 1 to 64.");
        }

        internal GpuRdSession(int nx, int ny, float[] a, float[] b,
            float da, float db, float feed, float kill, float dt, bool periodic,
            float[] feedMap, float[] killMap,
            ID3D11Device sharedDevice = null, ID3D11DeviceContext sharedContext = null, int substeps = 1, RdSpatialData spatial = null)
        {
            if (nx <= 0 || ny <= 0 || (long)nx * ny > MaximumCells)
                throw new ArgumentOutOfRangeException(nameof(nx), "RD requires positive dimensions within the 4,194,304-cell limit.");
            ValidateRuntime(da, db, feed, kill, dt, substeps);
            if ((sharedDevice == null) != (sharedContext == null))
                throw new ArgumentException("Supply both the shared D3D11 device and immediate context.");

            count = nx * ny;
            ValidateValues(a, count, "A");
            ValidateValues(b, count, "B");
            if (feedMap != null) ValidateValues(feedMap, count, "Feed");
            if (killMap != null) ValidateValues(killMap, count, "Kill");
            Substeps = substeps;
            authoredValues[0] = feedMap;
            authoredValues[1] = killMap;
            LastFeedSource = feedMap == null ? "Scalar" : "Map";
            LastKillSource = killMap == null ? "Scalar" : "Map";
            defaults = new Parameters
            {
                Nx = nx, Ny = ny, Count = count, Periodic = periodic ? 1 : 0,
                Da = da, Db = db, Feed = feed, Kill = kill, Dt = dt
            };

            ownsDevice = sharedDevice == null;
            bool softwareFallback = false;
            if (ownsDevice)
                GpuFullSlimeSolverEngine.CreateDevice(out device, out context, out softwareFallback);
            else
            {
                device = sharedDevice;
                context = sharedContext;
            }
            SoftwareFallback = softwareFallback;

            try
            {
                parameters = device.CreateBuffer(ParameterBytes, BindFlags.ConstantBuffer,
                    ResourceUsage.Default, CpuAccessFlags.None, ResourceOptionFlags.None, 0);
                stepShader = LoadShader("GrayScottStep");
                PrepareSpatial(spatial ?? RdSpatialData.Empty);
                ApplySpatial();
                gatherShader = LoadShader("GatherRdCells");
                previewShader = LoadShader("BuildRdPreview");
                published[0] = new Planes(device, count);
                published[1] = new Planes(device, count);
                next[0] = new Planes(device, count);
                next[1] = new Planes(device, count);
                Upload(a, published[0]);
                Upload(b, published[1]);
                if (feedMap != null)
                {
                    authored[0] = new Planes(device, count, false);
                    Upload(feedMap, authored[0]);
                    AuthoredMapUploadBytes += count * sizeof(float);
                }
                if (killMap != null)
                {
                    authored[1] = new Planes(device, count, false);
                    Upload(killMap, authored[1]);
                    AuthoredMapUploadBytes += count * sizeof(float);
                }
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        // Settings owns immutable authored arrays. A retained instance needs no dense scan.
        // Recreated but identical lists also avoid an upload when a GH scalar is edited.
        internal void PrepareRuntime(float da, float db, float feed, float kill, float dt, bool periodic,
            float[] feedMap, float[] killMap, int substeps, RdSpatialData spatial = null)
        {
            ThrowIfUnavailable();
            DiscardMapPreparation();
            ValidateRuntime(da, db, feed, kill, dt, substeps);
            if (periodic != (defaults.Periodic != 0))
                throw new ArgumentException("RD boundary topology changed. Press Reset to apply it.");
            if (failAfterPass > substeps)
                throw new ArgumentException("The diagnostic failure pass exceeds the requested RD Substeps.");

            prepared = defaults;
            prepared.Da = da;
            prepared.Db = db;
            prepared.Feed = feed;
            prepared.Kill = kill;
            prepared.Dt = dt;
            try
            {
                PrepareSpatial(spatial ?? RdSpatialData.Empty);
                PrepareMap(0, feedMap, "Feed");
                PrepareMap(1, killMap, "Kill");
                preparedSubsteps = substeps;
            }
            catch
            {
                DiscardMapPreparation();
                throw;
            }
        }

        void PrepareMap(int index, float[] values, string channel)
        {
            preparedMaps[index] = values;
            var current = authoredValues[index];
            if (ReferenceEquals(current, values)) return;
            if (values == null)
            {
                mapChanged[index] = true;
                return;
            }
            mapChanged[index] = ValidateValues(values, count, channel, current);
            if (current == null) reservedMaps[index] = new Planes(device, count, false);
        }

        internal void ApplyPreparedRuntime()
        {
            ThrowIfUnavailable();
            if (preparedSubsteps == 0) return;
            try
            {
                for (int i = 0; i < authored.Length; i++)
                {
                    var values = preparedMaps[i];
                    if (mapChanged[i])
                    {
                        if (values == null)
                        {
                            authored[i]?.Dispose();
                            authored[i] = null;
                        }
                        else
                        {
                            if (authored[i] == null)
                            {
                                authored[i] = reservedMaps[i];
                                reservedMaps[i] = null;
                            }
                            Upload(values, authored[i]);
                            AuthoredMapUploadBytes += count * sizeof(float);
                        }
                    }
                    authoredValues[i] = values;
                }
                ApplySpatial();
                defaults = prepared;
                Substeps = preparedSubsteps;
            }
            catch
            {
                Invalidate();
                throw;
            }
            finally { DiscardMapPreparation(); }
        }

        void DiscardMapPreparation()
        {
            DiscardSpatial();
            preparedSubsteps = 0;
            for (int i = 0; i < reservedMaps.Length; i++)
            {
                reservedMaps[i]?.Dispose();
                reservedMaps[i] = null;
                preparedMaps[i] = null;
                mapChanged[i] = false;
            }
        }

        internal void DiscardPreparedRuntime()
        {
            DiscardMapPreparation();
            for (int i = 0; i < reservedTargets.Length; i++)
            {
                reservedTargets[i]?.Dispose();
                reservedTargets[i] = null;
            }
        }

        internal bool Matches(ID3D11Device candidateDevice, ID3D11DeviceContext candidateContext, int cells) =>
            IsValid && !integrating && ReferenceEquals(device, candidateDevice)
            && ReferenceEquals(context, candidateContext) && count == cells;

        internal GpuRdFieldView GetCompletedField(RdField field)
        {
            ThrowIfUnavailable();
            return published[ConcentrationIndex(field)].Borrow(Generation);
        }

        internal GpuRdFieldView GetParameterField(RdField field)
        {
            ThrowIfUnavailable();
            return authored[ParameterIndex(field)]?.Borrow(Generation) ?? default;
        }

        internal float GetAuthoredRate(RdField field)
        {
            return ParameterIndex(field) == 0 ? defaults.Feed : defaults.Kill;
        }

        // Reserving is safe during preflight. StageTarget commits to using the plane on the next step.
        internal GpuRdFieldView ReserveTarget(RdField field)
        {
            ThrowIfUnavailable();
            int i = FieldIndex(field);
            if (i >= 4) EnsureSpatialShader();
            if (staged[i] == null && reservedTargets[i] == null)
                reservedTargets[i] = new Planes(device, count);
            return (staged[i] ?? reservedTargets[i]).Borrow(Generation);
        }

        internal GpuRdFieldView StageTarget(RdField field)
        {
            var plane = ReserveTarget(field);
            int i = FieldIndex(field);
            if (staged[i] == null)
            {
                staged[i] = reservedTargets[i];
                reservedTargets[i] = null;
            }
            hasStage[i] = true;
            return plane;
        }

        internal void DiscardStagedTargets()
        {
            Array.Clear(hasStage, 0, hasStage.Length);
        }

        internal void PruneTargets(bool a, bool b, bool feed, bool kill)
        {
            ThrowIfUnavailable();
            DropTarget(0, a);
            DropTarget(1, b);
            DropTarget(2, feed);
            DropTarget(3, kill);
        }

        void DropTarget(int index, bool retain)
        {
            if (retain) return;
            reservedTargets[index]?.Dispose();
            reservedTargets[index] = null;
            staged[index]?.Dispose();
            staged[index] = null;
            hasStage[index] = false;
        }

        // A one-shot diagnostic fault exercises the same partial-write path as a device error.
        internal void InjectFailureAfterSubstep(int pass)
        {
            ThrowIfUnavailable();
            if (pass < 1 || pass > (preparedSubsteps > 0 ? preparedSubsteps : Substeps))
                throw new ArgumentOutOfRangeException(nameof(pass));
            failAfterPass = pass;
        }

        internal void Step(bool diagnostic = false)
        {
            Integrate(diagnostic);
            PublishStep();
        }

        // All recipe reads and history samples must be complete before entering this method.
        // On even passes the original pair becomes the destination. Hide all views until
        // group publication and invalidate on any failure, so no intermediate swap escapes.
        internal void Integrate(bool diagnostic = false)
        {
            ThrowIfUnavailable();
            if (preparedSubsteps != 0)
                throw new InvalidOperationException("Apply the prepared RD settings before integration.");

            var step = defaults;
            Planes feed = hasStage[2] ? staged[2] : authored[0];
            Planes kill = hasStage[3] ? staged[3] : authored[1];
            step.HasFeed = feed != null ? 1 : 0;
            step.HasKill = kill != null ? 1 : 0;
            step.Diagnostic = diagnostic ? 1 : 0;
            LastFeedSource = hasStage[2] ? "Recipe" : feed != null ? "Map" : "Scalar";
            LastKillSource = hasStage[3] ? "Recipe" : kill != null ? "Map" : "Scalar";
            integrating = true;
            try
            {
                using (var flags = diagnostic ? new Planes(device, 1) : null)
                {
                    if (diagnostic) context.UpdateSubresourceSafe(new uint[] { 0 }, flags.Buffer, 0, 0, 0, 0, false);
                    try
                    {
                        bool spatial = BindSpatial(ref step);
                        SetParameters(spatial ? spatialShader : stepShader, step);
                        context.CSSetShaderResource(2, feed?.View);
                        context.CSSetShaderResource(3, kill?.View);
                        context.CSSetUnorderedAccessView(2, flags?.WriteView, -1);

                        Planes a = hasStage[0] ? staged[0] : published[0];
                        Planes b = hasStage[1] ? staged[1] : published[1];
                        for (int pass = 1; pass <= Substeps; pass++)
                        {
                            var output = (pass & 1) != 0 ? next : published;
                            DispatchIntegration(a, b, output);
                            if (step.ProtectStaged != 0 && pass < Substeps)
                            {
                                context.CSSetShaderResource(14, null);
                                context.CSSetShaderResource(15, null);
                                step.ProtectStaged = 0;
                                SetParameters(spatialShader, step);
                            }
                            if (pass == failAfterPass)
                                throw new InvalidOperationException("Diagnostic failure after RD substep " + pass + ".");
                            a = output[0];
                            b = output[1];
                        }
                    }
                    finally { Unbind(); }

                    device.DeviceRemovedReason.CheckError();
                    if (diagnostic)
                    {
                        int[] invalid = new int[1];
                        ReadBuffer(flags.Buffer, invalid);
                        DiagnosticBytes += sizeof(int);
                        if (invalid[0] != 0)
                            throw new InvalidOperationException("Non-finite RD output before clamping. Invalid channel bitmask " + invalid[0] + ".");
                    }
                }
                readyToPublish = true;
            }
            catch
            {
                Invalidate();
                throw;
            }
            finally
            {
                failAfterPass = 0;
                DiscardStagedTargets();
            }
        }

        void DispatchIntegration(Planes a, Planes b, Planes[] output)
        {
            context.CSSetShaderResource(0, a.View);
            context.CSSetShaderResource(1, b.View);
            context.CSSetUnorderedAccessView(0, output[0].WriteView, -1);
            context.CSSetUnorderedAccessView(1, output[1].WriteView, -1);
            Dispatch(count);
            DispatchCount++;
            // Only the two ping-pong slots change, other bindings remain fixed.
            context.CSSetUnorderedAccessView(0, null, -1);
            context.CSSetUnorderedAccessView(1, null, -1);
            context.CSSetShaderResource(0, null);
            context.CSSetShaderResource(1, null);
        }

        internal void PublishStep()
        {
            if (!IsValid || !readyToPublish)
                throw new InvalidOperationException("No completed RD integration is awaiting publication.");
            if ((Substeps & 1) != 0)
            {
                Swap(0);
                Swap(1);
            }
            UpdateCount += Substeps;
            Tick++;
            PublicationVersion++;
            readyToPublish = integrating = false;
        }

        internal void Invalidate()
        {
            invalid = true;
            readyToPublish = integrating = false;
            DiscardStagedTargets();
            DiscardPreparedRuntime();
        }

        internal float[] Extract(RdField field, int[] indices, bool all)
        {
            var source = GetCompletedField(field);
            int length = all ? count : indices.Length;
            if (length == 0) return Array.Empty<float>();

            var result = new float[length];
            if (all) ReadBuffer(source.Buffer, result);
            else
            {
                foreach (int i in indices)
                    if ((uint)i >= (uint)count) throw new ArgumentOutOfRangeException(nameof(indices));
                using (var selection = new Planes(device, length, false))
                using (var gathered = new Planes(device, length))
                {
                    context.UpdateSubresourceSafe(indices, selection.Buffer, 0, 0, 0, 0, false);
                    ExtractionIndexUploadBytes += length * sizeof(int);
                    var sample = defaults;
                    sample.SampleCount = length;
                    try
                    {
                        SetParameters(gatherShader, sample);
                        context.CSSetShaderResource(0, source.View);
                        context.CSSetShaderResource(4, selection.View);
                        context.CSSetUnorderedAccessView(0, gathered.WriteView, -1);
                        Dispatch(length);
                    }
                    finally { Unbind(); }
                    ReadBuffer(gathered.Buffer, result);
                }
            }

            ExtractionBytes += length * sizeof(float);
            return result;
        }

        internal int[] PreviewPixels(RdField field, float minimum, float maximum, int palette)
        {
            var result = new int[count];
            FillPreviewPixels(field, minimum, maximum, palette, result);
            return result;
        }

        // A visible consumer owns its display image. Never expose this buffer as
        // simulation data or allocate the preview resources for hidden consumers.
        internal void FillPreviewPixels(RdField field, float minimum, float maximum, int palette, int[] result)
        {
            if (result == null || result.Length != count) throw new ArgumentException("Wrong preview grid size.");
            var source = GetCompletedField(field);
            var pixel = defaults;
            pixel.RangeMin = minimum;
            pixel.RangeScale = 1 / (maximum - minimum);
            pixel.Palette = palette;

            if (previewScratch == null) previewScratch = new Planes(device, count);
            if (previewReadback == null) previewReadback = NewReadback(count);
            try
            {
                SetParameters(previewShader, pixel);
                context.CSSetShaderResource(0, source.View);
                context.CSSetUnorderedAccessView(3, previewScratch.WriteView, -1);
                Dispatch(count);
            }
            finally { Unbind(); }

            context.CopyResource(previewReadback, previewScratch.Buffer);
            var mapped = context.Map(previewReadback, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
            try { Marshal.Copy(mapped.DataPointer, result, 0, count); }
            finally { context.Unmap(previewReadback); }
            PreviewBytes += count * sizeof(int);
        }

        void SetParameters(ID3D11ComputeShader shader, Parameters values)
        {
            context.UpdateSubresourceSafe(ref values, parameters, 0, 0, 0, 0, false);
            ParameterUploadBytes += ParameterBytes;
            context.CSSetShader(shader);
            context.CSSetConstantBuffer(0, parameters);
        }

        void Dispatch(int length) => context.Dispatch((length + Threads - 1) / Threads, 1, 1);

        void Unbind()
        {
            for (int i = 0; i < 4; i++) context.CSSetUnorderedAccessView(i, null, -1);
            for (int i = 0; i < (spatialShader == null ? 5 : 16); i++) context.CSSetShaderResource(i, null);
            context.CSSetConstantBuffer(0, null);
            context.CSSetShader(null);
        }

        void Swap(int channel)
        {
            var previous = published[channel];
            published[channel] = next[channel];
            next[channel] = previous;
        }

        ID3D11Buffer NewReadback(int length)
        {
            return device.CreateBuffer(checked(length * sizeof(float)), BindFlags.None,
                ResourceUsage.Staging, CpuAccessFlags.Read, ResourceOptionFlags.None, 0);
        }

        void ReadBuffer(ID3D11Buffer source, float[] result)
        {
            using (var readback = NewReadback(result.Length))
            {
                context.CopyResource(readback, source);
                var mapped = context.Map(readback, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
                try { Marshal.Copy(mapped.DataPointer, result, 0, result.Length); }
                finally { context.Unmap(readback); }
            }
        }

        void ReadBuffer(ID3D11Buffer source, int[] result)
        {
            using (var readback = NewReadback(result.Length))
            {
                context.CopyResource(readback, source);
                var mapped = context.Map(readback, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
                try { Marshal.Copy(mapped.DataPointer, result, 0, result.Length); }
                finally { context.Unmap(readback); }
            }
        }

        void Upload(float[] values, Planes plane) =>
            context.UpdateSubresourceSafe(values, plane.Buffer, 0, 0, 0, 0, false);

        ID3D11ComputeShader LoadShader(string entry)
        {
            string name = "Nuclei5.GpuShaders." + entry + ".cso";
            using (Stream stream = typeof(GpuRdSession).Assembly.GetManifestResourceStream(name))
            {
                if (stream == null) throw new InvalidOperationException("Missing embedded RD shader " + name + ".");
                using (var binary = new MemoryStream())
                {
                    stream.CopyTo(binary);
                    return device.CreateComputeShader(binary.ToArray(), null);
                }
            }
        }

        static int FieldIndex(RdField field)
        {
            int index = (int)field;
            if ((uint)index >= 4 + RdSpatialData.ChannelCount) throw new ArgumentOutOfRangeException(nameof(field));
            return index;
        }

        static int ConcentrationIndex(RdField field)
        {
            if (field == RdField.A) return 0;
            if (field == RdField.B) return 1;
            throw new ArgumentOutOfRangeException(nameof(field));
        }

        static int ParameterIndex(RdField field)
        {
            if (field == RdField.Feed) return 0;
            if (field == RdField.Kill) return 1;
            throw new ArgumentOutOfRangeException(nameof(field));
        }

        internal static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        internal static bool Unit(float value) => value >= 0 && value <= 1;

        static bool ValidateValues(float[] values, int count, string channel, float[] current = null)
        {
            if (values == null || values.Length != count)
                throw new ArgumentException(channel + " must contain one value per RD cell.");
            bool changed = current == null;
            for (int i = 0; i < values.Length; i++)
            {
                if (!Unit(values[i])) throw new ArgumentException(channel + " cell " + i + " must be in [0,1].");
                if (!changed && values[i] != current[i]) changed = true;
            }
            return changed;
        }

        void ThrowIfUnavailable()
        {
            if (disposed) throw new ObjectDisposedException(nameof(GpuRdSession));
            if (invalid) throw new InvalidOperationException("The RD state is invalid. Press Reset.");
            if (integrating) throw new InvalidOperationException("RD integration has not been published.");
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            DiscardPreparedRuntime();
            Array.Clear(authoredValues, 0, authoredValues.Length);
            foreach (var plane in spatialMaps) plane?.Dispose();
            spatialShader?.Dispose();
            foreach (var plane in published) plane?.Dispose();
            foreach (var plane in next) plane?.Dispose();
            foreach (var plane in authored) plane?.Dispose();
            foreach (var plane in staged) plane?.Dispose();
            parameters?.Dispose();
            stepShader?.Dispose();
            gatherShader?.Dispose();
            previewReadback?.Dispose();
            previewScratch?.Dispose();
            previewShader?.Dispose();
            if (ownsDevice)
            {
                context?.Dispose();
                device?.Dispose();
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Parameters
        {
            internal int Nx, Ny, Count, Periodic;
            internal float Da, Db, Feed, Kill;
            internal float Dt;
            internal int HasFeed, HasKill, Diagnostic;
            internal int SampleCount, Palette;
            internal float RangeMin, RangeScale;
            internal int SpatialMask, ProtectStaged;
            internal float ReactionScale, Activity;
            internal float Obstacle, Angle, Strength, VelocityX;
            internal float VelocityY;
            internal int Pad0, Pad1, Pad2;
        }

        sealed class Planes : IDisposable
        {
            internal readonly ID3D11Buffer Buffer;
            internal readonly ID3D11ShaderResourceView View;
            internal readonly ID3D11UnorderedAccessView WriteView;
            readonly int count;

            internal Planes(ID3D11Device device, int count, bool writable = true)
            {
                this.count = count;
                BindFlags flags = BindFlags.ShaderResource;
                if (writable) flags |= BindFlags.UnorderedAccess;
                try
                {
                    Buffer = device.CreateBuffer(checked(count * sizeof(float)), flags, ResourceUsage.Default,
                        CpuAccessFlags.None, ResourceOptionFlags.BufferStructured, sizeof(float));
                    View = device.CreateShaderResourceView(Buffer, new ShaderResourceViewDescription(Buffer,
                        Format.Unknown, 0, count, BufferExtendedShaderResourceViewFlags.None));
                    if (writable)
                        WriteView = device.CreateUnorderedAccessView(Buffer, new UnorderedAccessViewDescription(Buffer,
                            Format.Unknown, 0, count, BufferUnorderedAccessViewFlags.None));
                }
                catch
                {
                    Dispose();
                    throw;
                }
            }

            internal GpuRdFieldView Borrow(long generation) => new GpuRdFieldView(Buffer, View, WriteView, count, generation);

            public void Dispose()
            {
                WriteView?.Dispose();
                View?.Dispose();
                Buffer?.Dispose();
            }
        }
    }
}
