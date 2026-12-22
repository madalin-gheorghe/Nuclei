cbuffer MotionParameters : register(b0)
{
    uint Nx, Ny, Capacity, GenerationOffset;
    int SpeedOffset;
    uint HasMultiplier, Groups, Periodic;
    float CellSize, SpeedDefault;
    float2 Padding;
};

struct MotionSample
{
    float2 position;
    uint generation;
    float travelLimit;
};

StructuredBuffer<float4> Groups0 : register(t0);
StructuredBuffer<float> Behavior : register(t1);
StructuredBuffer<float> Multiplier : register(t2);
RWStructuredBuffer<float4> Positions : register(u0);
RWStructuredBuffer<uint> Auxiliary : register(u1);
RWStructuredBuffer<MotionSample> Previous : register(u2);
RWStructuredBuffer<uint> Bins : register(u3);
RWStructuredBuffer<float> MotionX : register(u4);
RWStructuredBuffer<float> MotionY : register(u5);
RWStructuredBuffer<float4> Directions : register(u6);
RWStructuredBuffer<float4> Axes : register(u7);

uint MotionIndex(uint3 group, uint lane)
{
    return (group.x + group.y * 65535u) * 256u + lane;
}

bool InGrid(float2 cell)
{
    return all(isfinite(cell)) && all(cell >= 0.0f) && all(cell < float2(Nx, Ny));
}

uint CellIndex(float2 cell)
{
    uint2 xy = (uint2)floor(cell);
    return xy.x * Ny + xy.y;
}

[numthreads(256, 1, 1)]
void SnapshotParticleMotion(uint3 group : SV_GroupID, uint lane : SV_GroupIndex)
{
    uint i = MotionIndex(group, lane);
    if (i >= Capacity) return;
    float4 p = Positions[i];
    float2 cell = p.xy / CellSize;
    MotionSample s;
    s.position = p.xy;
    s.generation = Auxiliary[GenerationOffset + i];
    s.travelLimit = -1.0f;
    // The fractional ant carrying tag does not change group ownership.
    if (p.w >= -0.5f && round(p.w) < (float)Groups && InGrid(cell))
    {
        int parent = asint(Directions[i].w);
        uint index = parent >= 0 && (uint)parent < Nx * Ny ? (uint)parent : CellIndex(cell);
        float speed = SpeedOffset < 0 ? SpeedDefault : Behavior[(uint)SpeedOffset + index];
        float factor = HasMultiplier != 0 ? Multiplier[index] : 1.0f;
        s.travelLimit = abs(Groups0[(uint)round(p.w)].x * speed * factor);
    }
    Previous[i] = s;
}

// SM5 has uint atomics. Add a signed 64-bit fixed-point value by updating
// the low word and passing that operation's carry into the high word.
// Resolution runs only once every producer has finished. The CPU bounds
// the largest possible accumulated magnitude, including collocated slots.
void Accumulate(uint address, float displacement)
{
    float scaled = round(abs(displacement) * 1048576.0f);
    uint hi = (uint)floor(scaled * (1.0f / 4294967296.0f));
    uint lo = (uint)(scaled - (float)hi * 4294967296.0f);
    if (displacement < 0)
    {
        lo = 0u - lo;
        hi = ~hi + (lo == 0u ? 1u : 0u);
    }
    uint before;
    InterlockedAdd(Bins[address], lo, before);
    InterlockedAdd(Bins[address + 1u], hi + (before + lo < before ? 1u : 0u));
}

[numthreads(256, 1, 1)]
void BinParticleMotion(uint3 group : SV_GroupID, uint lane : SV_GroupIndex)
{
    uint i = MotionIndex(group, lane);
    if (i >= Capacity) return;
    MotionSample s = Previous[i];
    float4 p = Positions[i];
    float2 cell = p.xy / CellSize;
    if (s.travelLimit < 0 || !isfinite(s.travelLimit) || !(p.w >= -0.5f) ||
        !InGrid(cell) || s.generation != Auxiliary[GenerationOffset + i]) return;

    float2 delta = p.xy - s.position;
    float2 extent = float2(Nx, Ny) * CellSize;
    bool wrapped = Periodic != 0 && Axes[i].w > 0.5f;
    if (Periodic != 0)
    {
        // Use the short signed displacement across each periodic seam.
        delta -= round(delta / extent) * extent;
    }
    // Reject discontinuous relocations. The particle solver wraps to a
    // fixed 0.1 world-unit inset with 0.01 tolerance on each axis.
    float2 scale = max(abs(p.xy), abs(s.position));
    float tolerance = 1e-6f * max(CellSize, max(scale.x, scale.y));
    float2 d = delta / CellSize;
    if (!all(isfinite(d)) || any(abs(d) > float2(Nx, Ny)) ||
        length(d) > (s.travelLimit + tolerance + (wrapped ? 0.156f : 0.0f)) / CellSize) return;

    uint baseIndex = 5u * CellIndex(cell);
    Accumulate(baseIndex, d.x);
    Accumulate(baseIndex + 2u, d.y);
    InterlockedAdd(Bins[baseIndex + 4u], 1u);
}

float DecodeSum(uint address)
{
    uint lo = Bins[address];
    uint hi = Bins[address + 1u];
    bool negative = (hi & 0x80000000u) != 0u;
    if (negative)
    {
        lo = 0u - lo;
        hi = ~hi + (lo == 0u ? 1u : 0u);
    }
    float magnitude = (float)hi * 4096.0f + (float)lo * (1.0f / 1048576.0f);
    return negative ? -magnitude : magnitude;
}

[numthreads(256, 1, 1)]
void ResolveParticleMotion(uint3 group : SV_GroupID, uint lane : SV_GroupIndex)
{
    uint cell = MotionIndex(group, lane);
    if (cell >= Nx * Ny) return;
    uint address = 5u * cell;
    uint count = Bins[address + 4u];
    float scale = count > 0u ? 1.0f / (float)count : 0.0f;
    MotionX[cell] = DecodeSum(address) * scale;
    MotionY[cell] = DecodeSum(address + 2u) * scale;
}
