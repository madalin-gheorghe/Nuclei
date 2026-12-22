// Compiled together with GpuRdSession.hlsl. A/B are the current input
// planes. PublishedA/B are needed only to reject a staged write on pass one.
StructuredBuffer<float> DaMap       : register(t5);
StructuredBuffer<float> DbMap       : register(t6);
StructuredBuffer<float> ReactionMap : register(t7);
StructuredBuffer<float> ActivityMap : register(t8);
StructuredBuffer<float> ObstacleMap : register(t9);
StructuredBuffer<float> AngleMap    : register(t10);
StructuredBuffer<float> StrengthMap : register(t11);
StructuredBuffer<float> VelocityXMap : register(t12);
StructuredBuffer<float> VelocityYMap : register(t13);
StructuredBuffer<float> PublishedA : register(t14);
StructuredBuffer<float> PublishedB : register(t15);

bool RdWall(uint i)
{
    return ((SpatialMask & 16) != 0 ? ObstacleMap[i] : Obstacle) >= 0.5;
}

bool RdFrozen(uint i)
{
    return ((SpatialMask & 8) != 0 ? ActivityMap[i] : Activity) < 0.5;
}

float2 RdPair(uint i, bool locked)
{
    if (ProtectStaged != 0 && locked)
        return float2(PublishedA[i], PublishedB[i]);
    return float2(A[i], B[i]);
}

float2 RdDiffusion(uint i)
{
    return float2((SpatialMask & 1) != 0 ? DaMap[i] : Da,
                  (SpatialMask & 2) != 0 ? DbMap[i] : Db);
}

float2 RdVelocity(uint i)
{
    return float2((SpatialMask & 128) != 0 ? VelocityXMap[i] : VelocityX,
                  (SpatialMask & 256) != 0 ? VelocityYMap[i] : VelocityY);
}

// Round to an undirected 45 degree axis. Reduce before rounding so
// negative angles and large finite degree values agree with CPU preflight.
uint RdAxis(float degrees)
{
    float magnitude = abs(degrees);
    if (magnitude >= 180.0)
    {
        if (magnitude < 16777216.0)
            magnitude = float(uint(magnitude) % 180) + frac(magnitude);
        else
        {
            // These floats are already integers. Reduce the significand and
            // shift in small chunks so even the largest input fits in uint.
            uint bits = asuint(magnitude);
            uint remainder = ((bits & 0x7fffff) | 0x800000) % 180;
            uint shift = (bits >> 23) - 150;
            [loop] while (shift > 0)
            {
                uint chunk = min(shift, 16u);
                remainder = (remainder << chunk) % 180;
                shift -= chunk;
            }
            magnitude = float(remainder);
        }
    }
    // Ties round toward increasing angle, including negative inputs.
    if (degrees < 0)
        return magnitude <= 22.5 ? 0 : magnitude <= 67.5 ? 3 :
               magnitude <= 112.5 ? 2 : magnitude <= 157.5 ? 1 : 0;
    return magnitude < 22.5 ? 0 : magnitude < 67.5 ? 1 :
           magnitude < 112.5 ? 2 : magnitude < 157.5 ? 3 : 0;
}

float RdStrength(uint i)
{
    return (SpatialMask & 64) != 0 ? StrengthMap[i] : Strength;
}

uint RdDirection(uint i)
{
    return RdAxis((SpatialMask & 32) != 0 ? AngleMap[i] : Angle);
}

float RdWeight(uint axis, float strength, uint face, bool axial)
{
    float isotropic = axial ? 1.0 - strength : 0.0;
    return isotropic + (axis == face ? (axial ? 2.0 : 1.0) * strength : 0.0);
}

static const int2 RdOffset[8] = {
    int2(-1, 0), int2(1, 0), int2(0, -1), int2(0, 1),
    int2(-1, -1), int2(1, 1), int2(-1, 1), int2(1, -1)
};
static const uint RdFace[8] = { 0, 0, 2, 2, 1, 1, 3, 3 };

[numthreads(256, 1, 1)]
void GrayScottSpatialStep(uint3 id : SV_DispatchThreadID)
{
    uint i = id.x;
    if (i >= CellCount) return;

    bool locked = RdWall(i) || RdFrozen(i);
    float2 cell = RdPair(i, locked);
    if (locked)
    {
        OutA[i] = cell.x;
        OutB[i] = cell.y;
        return;
    }

    int2 xy = int2(i / Ny, i % Ny);
    int2 size = int2(Nx, Ny);
    float2 diffusion = RdDiffusion(i);
    float2 velocity = RdVelocity(i);
    // A neighbor may direct flux toward an isotropic cell.
    bool directional = (SpatialMask & 64) != 0 || Strength > 0.0;
    float strength = RdStrength(i);
    uint axis = directional ? RdDirection(i) : 0;
    float2 flux = 0.0;

    [loop] for (uint d = 0; d < (directional ? 8u : 4u); ++d)
    {
        int2 delta = RdOffset[d];
        int2 p = xy + delta;
        if (Periodic != 0)
        {
            p = (p < 0) ? p + size : p;
            p = (p >= size) ? p - size : p;
        }
        else if (any(p < 0) || any(p >= size)) continue;

        uint j = RdIndex(p.x, p.y);
        if (i == j || RdWall(j)) continue;
        bool axial = d < 4;
        if (!axial && (RdWall(RdIndex(p.x, xy.y)) || RdWall(RdIndex(xy.x, p.y))))
            continue;

        float2 neighbor = RdPair(j, RdFrozen(j));
        float wi = 1.0, wj = 1.0;
        if (directional)
        {
            uint face = RdFace[d];
            wi = RdWeight(axis, strength, face, axial);
            wj = RdWeight(RdDirection(j), RdStrength(j), face, axial);
        }
        float2 sharedWeight = (0.5 * wi) * diffusion + (0.5 * wj) * RdDiffusion(j);
        flux += sharedWeight * (neighbor - cell);

        if (axial)
        {
            float2 meanVelocity = 0.5 * velocity + 0.5 * RdVelocity(j);
            float outward = dot(meanVelocity, float2(delta));
            flux -= max(outward, 0.0) * cell + min(outward, 0.0) * neighbor;
        }
    }

    float f = HasFeed != 0 ? FeedMap[i] : Feed;
    float k = HasKill != 0 ? KillMap[i] : Kill;
    float r = (SpatialMask & 4) != 0 ? ReactionMap[i] : ReactionScale;
    float reaction = r * cell.x * cell.y * cell.y;
    float nextA = cell.x + Dt * (flux.x - reaction + f * (1.0 - cell.x));
    float nextB = cell.y + Dt * (flux.y + reaction - (f + k) * cell.y);
    bool validA = isfinite(nextA);
    bool validB = isfinite(nextB);
    if (Diagnostic != 0 && (!validA || !validB))
        InterlockedOr(Invalid[0], (validA ? 0 : 1) | (validB ? 0 : 2));
    OutA[i] = validA ? saturate(nextA) : cell.x;
    OutB[i] = validB ? saturate(nextB) : cell.y;
}
