using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Numerics;
using System.Text;
using Vortice.D3DCompiler;
using Vortice.Direct3D11;

namespace Nuclei5
{
    internal sealed partial class GpuFullSlimeSolverEngine
    {
        internal enum CouplingMap { Density, AntBase, AntFoodTrail, EdibleFood, RdA, RdB, ParticleVelocityX, ParticleVelocityY }
        internal enum CouplingDestination
        {
            Food, LegacySpeed, MinimumDensity, MaximumDensity, Speed,
            SensorDistance, SensorAngle, RotationAngle, Density, AntBase, AntFoodTrail, RdA, RdB, RdFeed, RdKill,
            RdDa, RdDb, RdReaction, RdActivity, RdObstacle, RdAngle, RdStrength, RdVelocityX, RdVelocityY
        }

        internal readonly struct CouplingInput
        {
            internal readonly GpuFullSlimeSolverEngine Engine;
            internal readonly CouplingMap Map;
            internal readonly GpuRdSession ReactionDiffusion;
            internal bool IsField => Engine != null || ReactionDiffusion != null;
            internal (object Owner, CouplingMap Map) Key => ((object)Engine ?? ReactionDiffusion, Map);
            RdField RdKey => Map == CouplingMap.RdA ? RdField.A : RdField.B;
            internal ID3D11Buffer Buffer => Engine != null ? Engine.CouplingSource(Map) : ReactionDiffusion.GetCompletedField(RdKey).Buffer;
            internal ID3D11ShaderResourceView View => Engine != null ? Engine.GetCouplingSourceView(Map) : ReactionDiffusion.GetCompletedField(RdKey).View;
            internal readonly int Delay;
            internal readonly float Scalar;

            internal CouplingInput(GpuFullSlimeSolverEngine engine, CouplingMap map, int delay, float scalar)
            {
                Engine = engine;
                ReactionDiffusion = null;
                Map = map;
                Delay = delay;
                Scalar = scalar;
            }

            internal CouplingInput(GpuRdSession session, RdField field, int delay)
            {
                Engine = null;
                ReactionDiffusion = session ?? throw new ArgumentNullException(nameof(session));
                Map = field == RdField.A ? CouplingMap.RdA : field == RdField.B ? CouplingMap.RdB
                    : throw new ArgumentOutOfRangeException(nameof(field));
                Delay = delay;
                Scalar = 0;
            }

            internal bool Matches(ID3D11Device device, ID3D11DeviceContext context, int count) => Engine != null
                ? ReferenceEquals(device, Engine.device) && ReferenceEquals(context, Engine.context) && count == Engine.voxelCount
                : ReactionDiffusion.Matches(device, context, count);
        }

        sealed class CouplingHistory : IDisposable
        {
            readonly ID3D11Buffer[] buffers;
            readonly ID3D11ShaderResourceView[] views;
            int samples;
            internal int Count => buffers.Length;

            internal CouplingHistory(GpuFullSlimeSolverEngine owner, int count)
            {
                buffers = new ID3D11Buffer[count];
                views = new ID3D11ShaderResourceView[count];
                try
                {
                    for (int i = 0; i < count; i++)
                    {
                        buffers[i] = owner.CreateCouplingBuffer(BindFlags.ShaderResource);
                        views[i] = owner.CreateSrv(buffers[i], owner.voxelCount);
                    }
                }
                catch
                {
                    Dispose();
                    throw;
                }
            }

            internal void Capture(ID3D11DeviceContext context, ID3D11Buffer completed)
            {
                context.CopyResource(buffers[samples % Count], completed);
                samples++;
            }

            internal ID3D11ShaderResourceView Read(int delay)
                => views[Math.Max(samples - 1 - delay, 0) % Count];

            public void Dispose()
            {
                foreach (var view in views) view?.Dispose();
                foreach (var buffer in buffers) buffer?.Dispose();
            }
        }

        sealed class CouplingProgram : IDisposable
        {
            internal Dictionary<(object, CouplingMap), CouplingHistory> History =
                new Dictionary<(object, CouplingMap), CouplingHistory>();
            internal Dictionary<(object, CouplingMap), CouplingHistory> PreparedHistory;

            internal void CommitHistory()
            {
                if (PreparedHistory == null) return;
                DisposeReplaced(History, PreparedHistory);
                History = PreparedHistory;
                PreparedHistory = null;
            }

            internal void DiscardPreparedHistory()
            {
                if (PreparedHistory == null) return;
                DisposeReplaced(PreparedHistory, History);
                PreparedHistory = null;
            }

            static void DisposeReplaced(Dictionary<(object, CouplingMap), CouplingHistory> from,
                Dictionary<(object, CouplingMap), CouplingHistory> retained)
            {
                foreach (var entry in from)
                    if (!retained.TryGetValue(entry.Key, out var ring) || !ReferenceEquals(ring, entry.Value))
                        entry.Value.Dispose();
            }
            internal ID3D11ComputeShader Shader;
            internal string ShaderKey;

            public void Dispose()
            {
                DiscardPreparedHistory();
                foreach (var history in History.Values) history.Dispose();
                History.Clear();
                Shader?.Dispose();
            }
        }

        readonly Dictionary<CouplingDestination, CouplingProgram> couplingPrograms = new Dictionary<CouplingDestination, CouplingProgram>();
        readonly Dictionary<CouplingMap, ID3D11Buffer> couplingSnapshots = new Dictionary<CouplingMap, ID3D11Buffer>();
        readonly HashSet<CouplingMap> capturedMaps = new HashSet<CouplingMap>();
        ID3D11Buffer couplingConstants;
        ID3D11UnorderedAccessView brainBehaviorWriteView;
        ID3D11UnorderedAccessView brainDensityLimitsWriteView;
        ID3D11Buffer brainMapPreviewStaging;

        internal GpuFullSlimeSolverEngine(ID3D11Device device, ID3D11DeviceContext context, int cells)
        {
            this.device = device ?? throw new ArgumentNullException(nameof(device));
            this.context = context ?? throw new ArgumentNullException(nameof(context));
            voxelCount = cells;
            ownsDevice = false;
        }

        static bool IsRdDestination(CouplingDestination destination) => destination == CouplingDestination.RdA
            || destination == CouplingDestination.RdB || destination == CouplingDestination.RdFeed || destination == CouplingDestination.RdKill;

        internal void BeginCouplingStep() => capturedMaps.Clear();

        internal void CaptureCouplingSource(CouplingDestination destination)
        {
            CouplingMap map;
            switch (destination)
            {
                case CouplingDestination.Density: map = CouplingMap.Density; break;
                case CouplingDestination.AntBase: map = CouplingMap.AntBase; break;
                case CouplingDestination.AntFoodTrail: map = CouplingMap.AntFoodTrail; break;
                case CouplingDestination.Food: map = CouplingMap.EdibleFood; break;
                default: return;
            }
            if (capturedMaps.Contains(map)) return;
            if (!couplingSnapshots.TryGetValue(map, out var buffer))
            {
                buffer = CreateCouplingBuffer(BindFlags.ShaderResource);
                couplingSnapshots.Add(map, buffer);
            }
            if (map == CouplingMap.EdibleFood)
            {
                if (foodOffset < 0) throw new InvalidOperationException("The selected setup has no edible Food channel.");
                int start = checked(foodOffset * sizeof(uint));
                int end = checked(start + voxelCount * sizeof(uint));
                context.CopySubresourceRegion(buffer, 0, 0, 0, 0, depositBuffer, 0,
                    new Vortice.Mathematics.Box(start, 0, 0, end, 1, 1));
            }
            else context.CopyResource(buffer, CouplingSource(map));
            capturedMaps.Add(map);
        }

        const int BehaviorMask = 0b111100;
        const int DensityMask = 0b000011;
        int writableBehaviorMask;
        int preparedBehaviorMask;
        PreparedBehaviorGroup pendingBehavior;
        PreparedBehaviorGroup pendingLimits;
        ID3D11Buffer authoredBehaviorBuffer;
        ID3D11Buffer authoredDensityLimitsBuffer;

        sealed class PreparedBehaviorGroup : IDisposable
        {
            internal readonly int[] Offsets;
            internal readonly int Elements;
            internal ID3D11Buffer Buffer;
            internal ID3D11Buffer Authored;
            internal ID3D11ShaderResourceView View;
            internal ID3D11UnorderedAccessView WriteView;

            internal PreparedBehaviorGroup(ID3D11Device device, GpuFullSlimeSolverEngine owner, float[] values,
                int[] offsets, bool writable)
            {
                Offsets = offsets;
                Elements = values?.Length ?? 0;
                if (values == null) return;
                int bytes = checked(values.Length * sizeof(float));
                var flags = BindFlags.ShaderResource;
                if (writable) flags |= BindFlags.UnorderedAccess;
                try
                {
                    Buffer = device.CreateBuffer(values, flags, ResourceUsage.Default, CpuAccessFlags.None,
                        ResourceOptionFlags.BufferStructured, bytes, sizeof(float));
                    View = owner.CreateSrv(Buffer, Elements);
                    if (!writable) return;
                    WriteView = owner.CreateUav(Buffer, Elements);
                    Authored = device.CreateBuffer(values, flags, ResourceUsage.Default, CpuAccessFlags.None,
                        ResourceOptionFlags.BufferStructured, bytes, sizeof(float));
                }
                catch
                {
                    Dispose();
                    throw;
                }
            }

            internal void Install(ref ID3D11Buffer buffer, ref ID3D11ShaderResourceView view,
                ref ID3D11UnorderedAccessView writeView, ref ID3D11Buffer authored, ref int elementCount)
            {
                writeView?.Dispose();
                view?.Dispose();
                buffer?.Dispose();
                authored?.Dispose();
                buffer = Buffer;
                view = View;
                writeView = WriteView;
                authored = Authored;
                elementCount = Elements;
                Buffer = Authored = null;
                View = null;
                WriteView = null;
            }

            public void Dispose()
            {
                WriteView?.Dispose();
                View?.Dispose();
                Buffer?.Dispose();
                Authored?.Dispose();
            }
        }

        internal void PrepareWritableBehaviorMaps(GpuSolverInput snapshot, ISet<CouplingDestination> destinations)
        {
            DiscardPreparedBehaviorMaps();
            preparedBehaviorMask = 0;
            foreach (var destination in destinations)
                if (destination >= CouplingDestination.MinimumDensity && destination <= CouplingDestination.RotationAngle)
                    preparedBehaviorMask |= 1 << (destination - CouplingDestination.MinimumDensity);

            if ((preparedBehaviorMask & BehaviorMask) != (writableBehaviorMask & BehaviorMask))
                pendingBehavior = Pack(snapshot.VoxelBehaviorData, new[] { snapshot.SpeedOffset, snapshot.SensorDistanceOffset,
                    snapshot.SensorAngleOffset, snapshot.RotationAngleOffset }, new[] { snapshot.SpeedDefault,
                    snapshot.SensorDistanceDefault, snapshot.SensorAngleDefault, snapshot.RotationAngleDefault },
                    preparedBehaviorMask >> 2);
            if ((preparedBehaviorMask & DensityMask) != (writableBehaviorMask & DensityMask))
                pendingLimits = Pack(snapshot.VoxelDensityLimits, new[] { snapshot.MinimumDensityOffset, snapshot.MaximumDensityOffset },
                    new[] { snapshot.MinimumDensityDefault, snapshot.MaximumDensityDefault }, preparedBehaviorMask & DensityMask);

            PreparedBehaviorGroup Pack(float[] source, int[] authoredOffsets, float[] defaults, int active)
            {
                var offsets = new int[authoredOffsets.Length];
                int elements = 0;
                for (int channel = 0; channel < offsets.Length; channel++)
                {
                    bool required = authoredOffsets[channel] >= 0 || (active & (1 << channel)) != 0;
                    offsets[channel] = required ? elements : -1;
                    if (required) elements = checked(elements + voxelCount);
                }
                var values = elements == 0 ? null : new float[elements];
                for (int channel = 0; channel < offsets.Length; channel++)
                {
                    int offset = offsets[channel];
                    if (offset < 0) continue;
                    if (authoredOffsets[channel] >= 0)
                        Array.Copy(source, authoredOffsets[channel], values, offset, voxelCount);
                    else
                        for (int i = offset; i < offset + voxelCount; i++) values[i] = defaults[channel];
                }
                return new PreparedBehaviorGroup(device, this, values, offsets, active != 0);
            }
        }

        internal void CommitPreparedBehaviorMaps(GpuSolverInput snapshot)
        {
            if (pendingBehavior != null)
            {
                pendingBehavior.Install(ref voxelBehaviorBuffer, ref voxelBehaviorView, ref brainBehaviorWriteView,
                    ref authoredBehaviorBuffer, ref voxelBehaviorElementCount);
                speedOffset = pendingBehavior.Offsets[0];
                sensorDistanceOffset = pendingBehavior.Offsets[1];
                sensorAngleOffset = pendingBehavior.Offsets[2];
                rotationAngleOffset = pendingBehavior.Offsets[3];
                hasVoxelBehavior = HasVoxelBehavior(snapshot) || brainBehaviorWriteView != null;
            }
            if (pendingLimits != null)
            {
                pendingLimits.Install(ref voxelDensityLimitsBuffer, ref voxelDensityLimitsView, ref brainDensityLimitsWriteView,
                    ref authoredDensityLimitsBuffer, ref voxelDensityLimitElementCount);
                minimumDensityOffset = pendingLimits.Offsets[0];
                maximumDensityOffset = pendingLimits.Offsets[1];
                hasVoxelDensityLimits = HasVoxelDensityLimits(snapshot) || brainDensityLimitsWriteView != null;
            }
            writableBehaviorMask = preparedBehaviorMask;
            DiscardPreparedBehaviorMaps();
        }

        internal void DiscardPreparedBehaviorMaps()
        {
            pendingBehavior?.Dispose();
            pendingLimits?.Dispose();
            pendingBehavior = null;
            pendingLimits = null;
        }

        internal void DiscardCouplingPreparation()
        {
            DiscardPreparedBehaviorMaps();
            foreach (var program in couplingPrograms.Values) program.DiscardPreparedHistory();
        }

        internal void RestoreAuthoredCouplingMaps()
        {
            if (authoredBehaviorBuffer != null) context.CopyResource(voxelBehaviorBuffer, authoredBehaviorBuffer);
            if (authoredDensityLimitsBuffer != null) context.CopyResource(voxelDensityLimitsBuffer, authoredDensityLimitsBuffer);
        }

        (ID3D11UnorderedAccessView View, int Offset) DestinationView(CouplingDestination target, bool prepared = false)
        {
            if (prepared)
            {
                if (target >= CouplingDestination.MinimumDensity && target <= CouplingDestination.MaximumDensity && pendingLimits != null)
                    return (pendingLimits.WriteView, pendingLimits.Offsets[target - CouplingDestination.MinimumDensity]);
                if (target >= CouplingDestination.Speed && target <= CouplingDestination.RotationAngle && pendingBehavior != null)
                    return (pendingBehavior.WriteView, pendingBehavior.Offsets[target - CouplingDestination.Speed]);
            }
            switch (target)
            {
                case CouplingDestination.Food: return (depositView, foodOffset);
                case CouplingDestination.LegacySpeed: return (liveSpeedWriteView, 0);
                case CouplingDestination.MinimumDensity: return (brainDensityLimitsWriteView, minimumDensityOffset);
                case CouplingDestination.MaximumDensity: return (brainDensityLimitsWriteView, maximumDensityOffset);
                case CouplingDestination.Speed: return (brainBehaviorWriteView, speedOffset);
                case CouplingDestination.SensorDistance: return (brainBehaviorWriteView, sensorDistanceOffset);
                case CouplingDestination.SensorAngle: return (brainBehaviorWriteView, sensorAngleOffset);
                case CouplingDestination.RotationAngle: return (brainBehaviorWriteView, rotationAngleOffset);
                case CouplingDestination.Density: return (CurrentDensityView(), 0);
                case CouplingDestination.AntBase: return (CurrentAntBaseView(), 0);
                case CouplingDestination.AntFoodTrail: return (CurrentAntFoodView(), 0);
                default: throw new ArgumentOutOfRangeException(nameof(target));
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct CouplingConstants
        {
            internal uint Count, FoodStart, RemainderStart, Mode;
            internal Vector4 Scalars0, Scalars1, Scalars2, Scalars3, Motion;
        }

        ID3D11Buffer CreateCouplingBuffer(BindFlags flags)
            => device.CreateBuffer(checked(voxelCount * sizeof(float)), flags, ResourceUsage.Default,
                CpuAccessFlags.None, ResourceOptionFlags.BufferStructured, sizeof(float));

        ID3D11Buffer CouplingSource(CouplingMap map)
        {
            if (capturedMaps.Contains(map)) return couplingSnapshots[map];
            switch (map)
            {
                case CouplingMap.ParticleVelocityX: return ParticleMotionBuffer(false);
                case CouplingMap.ParticleVelocityY: return ParticleMotionBuffer(true);
                case CouplingMap.Density: return CurrentDensityBuffer();
                case CouplingMap.AntBase: return CurrentAntBaseBuffer();
                case CouplingMap.AntFoodTrail: return CurrentAntFoodBuffer();
                default: throw new ArgumentOutOfRangeException(nameof(map));
            }
        }

        void PrepareCouplingHistory(CouplingProgram program, IReadOnlyList<CouplingInput> inputs)
        {
            var required = new Dictionary<(object, CouplingMap), int>();
            foreach (var input in inputs)
            {
                if (!input.IsField) continue;
                if (!input.Matches(device, context, voxelCount) || input.Buffer == null)
                    throw new InvalidOperationException("GPU Formula fields must share one device and matching grids.");
                if (input.Delay <= 0) continue;
                var key = input.Key;
                required.TryGetValue(key, out int capacity);
                required[key] = Math.Max(capacity, input.Delay + 1);
            }
            long bytes = 0;
            foreach (var count in required.Values) bytes += (long)count * voxelCount * sizeof(float);
            if (bytes > 128 * 1024 * 1024) throw new InvalidOperationException("GPU Formula history exceeds 128 MiB. Shorten the delay or use a smaller grid.");
            program.DiscardPreparedHistory();
            program.PreparedHistory = new Dictionary<(object, CouplingMap), CouplingHistory>();
            try
            {
                foreach (var entry in required)
                {
                    if (!program.History.TryGetValue(entry.Key, out var ring) || ring.Count != entry.Value)
                        ring = new CouplingHistory(this, entry.Value);
                    program.PreparedHistory.Add(entry.Key, ring);
                }
            }
            catch
            {
                program.DiscardPreparedHistory();
                throw;
            }
        }

        void EnsureCouplingShader(CouplingProgram program, string expression, IReadOnlyList<CouplingInput> inputs, CouplingDestination destination)
        {
            bool food = destination == CouplingDestination.Food;
            var source = new StringBuilder(@"
cbuffer Parameters : register(b0)
{
    uint Count, FoodStart, RemainderStart, Mode;
    float4 Scalars[4];
    float4 Motion;
};
float RecipeDivide(float dividend, float divisor)
{
    return divisor == 0.0f ? 0.0f : dividend / divisor;
}
float RecipeRemap(float x, float a, float b, float c, float d)
{
    return a == b ? 0.0f : c + (x - a) * (d - c) / (b - a);
}
");
            for (int i = 0; i < inputs.Count; i++)
            {
                if (!inputs[i].IsField)
                    source.AppendLine($"float Input{i}(uint index) {{ return Scalars[{i / 4}][{i % 4}]; }}");
                else
                {
                    bool packedFood = inputs[i].Map == CouplingMap.EdibleFood;
                    string elementType = packedFood ? "uint" : "float";
                    string sample = packedFood ? $"Field{i}[index] * (1.0f / 1024.0f)" : $"Field{i}[index]";
                    if (inputs[i].Map == CouplingMap.ParticleVelocityX || inputs[i].Map == CouplingMap.ParticleVelocityY)
                        sample = $"Field{i}[index] * Motion.x";
                    source.AppendLine($"StructuredBuffer<{elementType}> Field{i} : register(t{i});");
                    source.AppendLine($"float Input{i}(uint index) {{ return {sample}; }}");
                }
            }
            source.AppendLine(food ? "RWStructuredBuffer<uint> Output : register(u0);" : "RWStructuredBuffer<float> Output : register(u0);");
            source.AppendLine(@"
[numthreads(256, 1, 1)]
void Evaluate(uint3 group : SV_GroupID, uint thread : SV_GroupIndex)
{
    uint index = (group.x + group.y * 65535u) * 256u + thread;
    if (index >= Count) return;");
            source.Append("    float value = ").Append(expression).AppendLine(";");
            source.AppendLine("    if (!isfinite(value)) value = 0.0f;");
            source.AppendLine(food ? @"
    uint address = FoodStart + index;
    uint remainder = RemainderStart + index;
    uint previous = Output[address];
    float units = max(value, 0.0f) * 1024.0f;
    if (Mode == 2u) units = -units;
    if (Mode != 1u) units += asfloat(Output[remainder]);
    float integral = floor(units + 0.5f);
    uint magnitude = abs(integral) >= 4294967296.0f ? 0xffffffffu : (uint)abs(integral);
    uint result = Mode == 1u ? magnitude
        : integral < 0.0f ? previous - min(magnitude, previous)
        : previous + min(magnitude, 0xffffffffu - previous);
    Output[address] = result;
    bool saturated = units < -(float)previous || units > (float)(0xffffffffu - previous);
    Output[remainder] = Mode == 1u || saturated ? 0u : asuint(units - integral);" :
                destination == CouplingDestination.LegacySpeed ? "    Output[index] = max(value, 0.0f);" : @"
    uint address = FoodStart + index;
    float previous = Output[address];
    float result = Mode == 1u ? value : max(previous, 0.0f) + (Mode == 2u ? -value : value);
    Output[address] = isfinite(result) ? max(result, 0.0f) : 0.0f;");
            if (IsRdDestination(destination))
                source.AppendLine("    Output[index] = saturate(Output[index]);");
            // Spatial formulas supply their own validated outer clamp.
            // Signed transport and angles must survive the unsigned legacy path.
            if (destination >= CouplingDestination.RdDa)
                source.AppendLine("    Output[index] = value;");
            if (destination == CouplingDestination.MinimumDensity || destination == CouplingDestination.MaximumDensity)
                source.AppendLine("    if (Mode == 1u && value < 0.0f) Output[FoodStart + index] = -1.0f;");
            source.AppendLine("}");
            string key = source.ToString();
            if (program.ShaderKey == key) return;
            var result = Compiler.Compile(key, null, null, "Evaluate", "Nuclei GPU Formula", "cs_5_0",
                ShaderFlags.OptimizationLevel3, EffectFlags.None, out var code, out var errors);
            using (code)
            using (errors)
            {
                if (result.Failure)
                    throw new InvalidOperationException("GPU Formula could not compile: " + (errors == null ? result.ToString() : Marshal.PtrToStringAnsi(errors.BufferPointer)));
                var replacement = device.CreateComputeShader(code, null);
                program.Shader?.Dispose();
                program.Shader = replacement;
                program.ShaderKey = key;
            }
        }

        internal void ApplyCouplingExpression(string expression, IReadOnlyList<CouplingInput> inputs, bool food, uint mode)
        {
            ApplyCouplingMap(expression, inputs, food ? CouplingDestination.Food : CouplingDestination.LegacySpeed, mode);
        }

        internal void PrepareCouplingMap(string expression, IReadOnlyList<CouplingInput> inputs, CouplingDestination destination,
            ID3D11UnorderedAccessView target = null)
        {
            var (view, offset) = target == null ? DestinationView(destination, prepared: true) : (target, 0);
            if (view == null || offset < 0) throw new InvalidOperationException("The selected recipe target map is unavailable.");
            var program = GetCouplingProgram(expression, inputs, destination);
            PrepareCouplingHistory(program, inputs);
            foreach (var input in inputs)
                if (input.IsField && input.View == null) throw new InvalidOperationException("The selected input field is unavailable.");
        }

        CouplingProgram GetCouplingProgram(string expression, IReadOnlyList<CouplingInput> inputs, CouplingDestination destination)
        {
            if (!couplingPrograms.TryGetValue(destination, out var program))
            {
                program = new CouplingProgram();
                couplingPrograms.Add(destination, program);
            }
            EnsureCouplingShader(program, expression, inputs, destination);
            if (couplingConstants == null)
                couplingConstants = device.CreateBuffer(Marshal.SizeOf<CouplingConstants>(), BindFlags.ConstantBuffer,
                    ResourceUsage.Default, CpuAccessFlags.None, ResourceOptionFlags.None, 0);
            return program;
        }

        readonly Dictionary<ID3D11Buffer, ID3D11ShaderResourceView> couplingSources =
            new Dictionary<ID3D11Buffer, ID3D11ShaderResourceView>();

        ID3D11ShaderResourceView GetCouplingSourceView(CouplingMap map)
        {
            if (map == CouplingMap.ParticleVelocityX || map == CouplingMap.ParticleVelocityY)
                return ParticleMotionView(map == CouplingMap.ParticleVelocityY);
            var buffer = CouplingSource(map);
            if (!couplingSources.TryGetValue(buffer, out var view))
            {
                view = CreateSrv(buffer, voxelCount);
                couplingSources.Add(buffer, view);
            }
            return view;
        }

        internal void ApplyCouplingMap(string expression, IReadOnlyList<CouplingInput> inputs, CouplingDestination destination, uint mode,
            ID3D11UnorderedAccessView target = null, float motionScale = 1)
        {
            var (view, offset) = target == null ? DestinationView(destination) : (target, 0);
            if (view == null || offset < 0) throw new InvalidOperationException("The selected recipe target map is unavailable.");
            var program = GetCouplingProgram(expression, inputs, destination);
            if (program.PreparedHistory == null) PrepareCouplingHistory(program, inputs);
            program.CommitHistory();
            var captured = new HashSet<(object, CouplingMap)>();
            foreach (var input in inputs)
                if (input.IsField && captured.Add(input.Key) && program.History.TryGetValue(input.Key, out var ring))
                    ring.Capture(context, input.Buffer);
            var parameters = new CouplingConstants
            {
                Count = (uint)voxelCount,
                FoodStart = (uint)offset,
                RemainderStart = (uint)Math.Max(recipeFoodRemainderOffset, 0),
                Mode = mode,
                Motion = new Vector4(motionScale, 0, 0, 0)
            };
            var scalars = new float[16];
            try
            {
                for (int i = 0; i < inputs.Count; i++)
                {
                    var input = inputs[i];
                    if (!input.IsField) scalars[i] = input.Scalar;
                    else
                    {
                        ID3D11ShaderResourceView inputView;
                        if (program.History.TryGetValue(input.Key, out var history))
                            inputView = history.Read(input.Delay);
                        else
                            inputView = input.View;
                        context.CSSetShaderResource(i, inputView);
                    }
                }
                parameters.Scalars0 = new Vector4(scalars[0], scalars[1], scalars[2], scalars[3]);
                parameters.Scalars1 = new Vector4(scalars[4], scalars[5], scalars[6], scalars[7]);
                parameters.Scalars2 = new Vector4(scalars[8], scalars[9], scalars[10], scalars[11]);
                parameters.Scalars3 = new Vector4(scalars[12], scalars[13], scalars[14], scalars[15]);
                context.UpdateSubresourceSafe(ref parameters, couplingConstants, 0, 0, 0, 0, false);
                context.CSSetConstantBuffer(0, couplingConstants);
                context.CSSetUnorderedAccessView(0, view, -1);
                context.CSSetShader(program.Shader);
                DispatchLinear256(voxelCount);
                if (destination == CouplingDestination.Food) brainFoodPreviewDirty = true;
            }
            finally
            {
                context.CSSetShader(null);
                context.CSSetUnorderedAccessView(0, null, -1);
                context.CSSetConstantBuffer(0, null);
                for (int i = 0; i < inputs.Count; i++)
                {
                    context.CSSetShaderResource(i, null);
                }
            }
        }

        internal float[] ReadBrainBehaviorPreview(CouplingDestination destination)
        {
            if (destination < CouplingDestination.MinimumDensity || destination > CouplingDestination.RotationAngle)
                throw new ArgumentOutOfRangeException(nameof(destination));
            var (view, offset) = DestinationView(destination);
            if (view == null) return null;
            bool density = destination == CouplingDestination.MinimumDensity || destination == CouplingDestination.MaximumDensity;
            var buffer = density ? voxelDensityLimitsBuffer : voxelBehaviorBuffer;
            int byteCount = checked(voxelCount * sizeof(float));
            int start = checked(offset * sizeof(float));
            if (brainMapPreviewStaging == null) brainMapPreviewStaging = CreateReadbackBuffer(byteCount);
            context.CopySubresourceRegion(brainMapPreviewStaging, 0, 0, 0, 0, buffer, 0,
                new Vortice.Mathematics.Box(start, 0, 0, start + byteCount, 1, 1));
            var mapped = context.Map(brainMapPreviewStaging, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
            try
            {
                var values = new float[voxelCount];
                Marshal.Copy(mapped.DataPointer, values, 0, values.Length);
                return values;
            }
            finally { context.Unmap(brainMapPreviewStaging); }
        }

        internal void PruneCouplingPrograms(ISet<CouplingDestination> active)
        {
            foreach (var destination in new List<CouplingDestination>(couplingPrograms.Keys))
            {
                if (active.Contains(destination)) continue;
                couplingPrograms[destination].Dispose();
                couplingPrograms.Remove(destination);
            }
        }

        internal void ClearCouplingExpression()
        {
            DiscardPreparedBehaviorMaps();
            foreach (var program in couplingPrograms.Values) program.Dispose();
            couplingPrograms.Clear();
            couplingConstants?.Dispose();
            couplingConstants = null;
        }

        bool voxelPreviewPending;
        bool voxelPreviewIncludesFood;
        bool brainFoodPreviewDirty;

        internal void QueueVoxelPreview()
        {
            if (voxelPreviewPending) return;
            if (processDensity)
            {
                EnsureDensityReadbackResources();
                context.CopyResource(densityReadbackBuffer, CurrentDensityBuffer());
            }
            if (hasAntParticles)
            {
                EnsureAntReadbackResources();
                context.CopyResource(antFoodReadbackBuffer, CurrentAntFoodBuffer());
                context.CopyResource(antBaseReadbackBuffer, CurrentAntBaseBuffer());
            }
            // Only ants consume Food. For a slime field the authored Food channel
            // stays current after Reset until a recipe writes it.
            voxelPreviewIncludesFood = foodOffset >= 0 && (hasAntParticles || brainFoodPreviewDirty);
            if (voxelPreviewIncludesFood)
            {
                int bytes = checked(voxelCount * sizeof(uint));
                int start = checked(foodOffset * sizeof(uint));
                if (foodReadback == null) foodReadback = new int[voxelCount];
                if (foodReadbackBuffer == null) foodReadbackBuffer = CreateReadbackBuffer(bytes);
                context.CopySubresourceRegion(foodReadbackBuffer, 0, 0, 0, 0, depositBuffer, 0,
                    new Vortice.Mathematics.Box(start, 0, 0, start + bytes, 1, 1));
                brainFoodPreviewDirty = false;
            }
            voxelPreviewPending = processDensity || hasAntParticles || voxelPreviewIncludesFood;
        }

        internal void CompleteVoxelPreview()
        {
            if (!voxelPreviewPending) return;
            // Test the last copy first. Once it is ready, preceding copies on
            // this immediate context are also ready without a GPU wait.
            if (voxelPreviewIncludesFood && !MapPreview(noWait: true, foodReadbackBuffer,
                pointer => Marshal.Copy(pointer, foodReadback, 0, foodReadback.Length))) return;
            if (hasAntParticles && (!MapPreview(true, antBaseReadbackBuffer,
                pointer => Marshal.Copy(pointer, antBaseReadback, 0, antBaseReadback.Length))
                || !MapPreview(true, antFoodReadbackBuffer,
                    pointer => Marshal.Copy(pointer, antFoodReadback, 0, antFoodReadback.Length)))) return;
            if (processDensity && !MapPreview(true, densityReadbackBuffer,
                pointer => Marshal.Copy(pointer, densityReadback, 0, densityReadback.Length))) return;
            voxelPreviewPending = false;
            ApplyDynamicFieldsToOutput(voxelPreviewIncludesFood);
        }

        bool MapPreview(bool noWait, ID3D11Buffer buffer, Action<IntPtr> copy)
        {
            var result = context.Map(buffer, 0, MapMode.Read,
                noWait ? Vortice.Direct3D11.MapFlags.DoNotWait : Vortice.Direct3D11.MapFlags.None, out var mapped);
            if (result.Code == unchecked((int)0x887A000A)) return false;
            result.CheckError();
            try { copy(mapped.DataPointer); }
            finally { context.Unmap(buffer); }
            return true;
        }

        void DisposeBrainMaps()
        {
            ClearCouplingExpression();
            ReleaseParticleMotion();
            foreach (var view in couplingSources.Values) view.Dispose();
            couplingSources.Clear();
            foreach (var snapshot in couplingSnapshots.Values) snapshot.Dispose();
            couplingSnapshots.Clear();
            brainBehaviorWriteView?.Dispose();
            brainDensityLimitsWriteView?.Dispose();
            brainMapPreviewStaging?.Dispose();
        }
    }
}
