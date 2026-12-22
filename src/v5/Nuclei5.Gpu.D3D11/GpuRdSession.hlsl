cbuffer RdParameters : register(b0)
{
    uint Nx;
    uint Ny;
    uint CellCount;
    uint Periodic;
    float Da;
    float Db;
    float Feed;
    float Kill;
    float Dt;
    uint HasFeed;
    uint HasKill;
    uint Diagnostic;
    uint SampleCount;
    uint Palette;
    float RangeMin;
    float RangeScale;
    uint SpatialMask, ProtectStaged;
    float ReactionScale, Activity;
    float Obstacle, Angle, Strength, VelocityX;
    float VelocityY;
    uint Pad0, Pad1, Pad2;
};

StructuredBuffer<float> A : register(t0);
StructuredBuffer<float> B : register(t1);
StructuredBuffer<float> FeedMap : register(t2);
StructuredBuffer<float> KillMap : register(t3);
StructuredBuffer<uint> Selection : register(t4);
RWStructuredBuffer<float> OutA : register(u0);
RWStructuredBuffer<float> OutB : register(u1);
RWStructuredBuffer<uint> Invalid : register(u2);
RWStructuredBuffer<uint> Pixels : register(u3);

uint RdIndex(uint x, uint y)
{
    return x * Ny + y;
}

[numthreads(256, 1, 1)]
void GrayScottStep(uint3 id : SV_DispatchThreadID)
{
    uint i = id.x;
    if (i >= CellCount) return;

    uint x = i / Ny;
    uint y = i % Ny;
    uint left = RdIndex(x > 0 ? x - 1 : (Periodic != 0 ? Nx - 1 : x), y);
    uint right = RdIndex(x + 1 < Nx ? x + 1 : (Periodic != 0 ? 0 : x), y);
    uint down = RdIndex(x, y > 0 ? y - 1 : (Periodic != 0 ? Ny - 1 : y));
    uint up = RdIndex(x, y + 1 < Ny ? y + 1 : (Periodic != 0 ? 0 : y));

    float a = A[i];
    float b = B[i];
    float la = A[left] + A[right] + A[down] + A[up] - 4.0 * a;
    float lb = B[left] + B[right] + B[down] + B[up] - 4.0 * b;
    float f = HasFeed != 0 ? FeedMap[i] : Feed;
    float k = HasKill != 0 ? KillMap[i] : Kill;
    float reaction = a * b * b;
    float nextA = a + Dt * (Da * la - reaction + f * (1.0 - a));
    float nextB = b + Dt * (Db * lb + reaction - (f + k) * b);
    bool validA = isfinite(nextA);
    bool validB = isfinite(nextB);
    if (Diagnostic != 0 && (!validA || !validB))
        InterlockedOr(Invalid[0], (validA ? 0 : 1) | (validB ? 0 : 2));
    OutA[i] = validA ? saturate(nextA) : a;
    OutB[i] = validB ? saturate(nextB) : b;
}

[numthreads(256, 1, 1)]
void GatherRdCells(uint3 id : SV_DispatchThreadID)
{
    if (id.x < SampleCount) OutA[id.x] = A[Selection[id.x]];
}

[numthreads(256, 1, 1)]
void BuildRdPreview(uint3 id : SV_DispatchThreadID)
{
    uint i = id.x;
    if (i >= CellCount) return;

    float t = saturate((A[i] - RangeMin) * RangeScale);
    float3 rgb = t.xxx;
    if (Palette == 1)
        rgb = t < 0.5
            ? lerp(float3(0.04, 0.06, 0.18), float3(0.28, 0.27, 0.69), 2.0 * t)
            : lerp(float3(0.28, 0.27, 0.69), float3(0.98, 0.86, 0.40), 2.0 * t - 1.0);
    uint3 bytes = (uint3)round(255.0 * rgb);
    Pixels[(i % Ny) * Nx + i / Ny] = 0xff000000 | (bytes.r << 16) | (bytes.g << 8) | bytes.b;
}
