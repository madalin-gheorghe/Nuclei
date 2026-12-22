
cbuffer FieldConstants : register(b0)
{
    float4 ScreenToUv0;
    float4 ScreenToUv1;
    float4 ScreenToUv2;
    float4 UnusedTransform;
    float4 ViewportAndTexture;
    float4 Thresholds;
    float4 CustomColor;
    float4 Unused2;
    float4 Style;
    row_major float4x4 ScreenToWorld;
    float4 VolumeBox;
    float4 VolumeGrid;
    float4 VolumeAtlas;
};

// Draw-uniform specialization. The host checks these exact values before binding the shader.
#ifdef NUCLEI_HIGH_VOLUME_V2
#define FIELD_FANCY 0.0f
#define FIELD_RENDERER_VERSION 2.0f
#define FIELD_VOLUME_MODE 1.0f
#define FIELD_FOOD_OVERLAY 0.0f
#else
#define FIELD_FANCY UnusedTransform.y
#define FIELD_RENDERER_VERSION VolumeAtlas.w
#define FIELD_VOLUME_MODE VolumeBox.w
#define FIELD_FOOD_OVERLAY Style.w
#endif

Texture2D<float4> DensityTexture : register(t0);
Texture2D<float4> GradientTexture : register(t1);
Texture2D<float4> TransferTexture : register(t2);
Texture2D<float> OccupancyTexture : register(t3);
Texture2D<float> ShadowTexture : register(t4);
Texture2D<float4> HistoryTexture : register(t5);
RWTexture2D<float> OccupancyOutput : register(u0);
RWTexture2D<float> ShadowOutput : register(u1);
SamplerState AtlasSampler : register(s0);

struct VSOutput
{
    float4 Position : SV_POSITION;
};

VSOutput VSMain(uint vertexId : SV_VertexID)
{
    VSOutput output;
    if (vertexId == 0)
    {
        output.Position = float4(-1.0, -1.0, 0.52, 1.0);
    }
    else if (vertexId == 1)
    {
        output.Position = float4(-1.0, 3.0, 0.52, 1.0);
    }
    else
    {
        output.Position = float4(3.0, -1.0, 0.52, 1.0);
    }

    return output;
}

float2 ScreenToUv(float2 screen)
{
    float denom = dot(ScreenToUv2.xyz, float3(screen, 1.0));
    if (abs(denom) <= 0.000001)
    {
        return float2(-10.0, -10.0);
    }

    float u = dot(ScreenToUv0.xyz, float3(screen, 1.0)) / denom;
    float v = dot(ScreenToUv1.xyz, float3(screen, 1.0)) / denom;
    return float2(u, v);
}

bool InPreviewRange(float value)
{
    if (FIELD_FOOD_OVERLAY > 0.5) return value > 0.0;
    if (Thresholds.w > 0.5 && Thresholds.w < 1.5 && value >= 0.0 && value < 0.01) return true;
    bool allowZero = Thresholds.w > 0.5 && Thresholds.w < 1.5;
    return (allowZero || value > 0.001) && value >= Thresholds.x && value <= Thresholds.y;
}

bool IsDynamicColorPreview()
{
    return Thresholds.w > 5.5;
}

float PreviewValue(float4 sample)
{
    if (!IsDynamicColorPreview()) return sample.r;
    if (Thresholds.w > 12.5) return sample.a;

    if (Thresholds.w < 6.5) return sample.a;
    if (Thresholds.w < 7.5) return sample.r;
    if (Thresholds.w < 8.5) return sample.g;
    if (Thresholds.w < 9.5) return sample.b;
    if (Thresholds.w < 10.5) return max(sample.g, sample.b);
    return max(sample.r, max(sample.g, sample.b));
}

float3 PreviewColor(float value, float n)
{
    float glow = smoothstep(0.08, 0.95, n);
    float hot = smoothstep(0.55, 1.0, n);
    float3 baseColor = lerp(float3(0.01, 0.025, 0.035), float3(0.10, 0.92, 0.72), glow);
    float3 color = lerp(baseColor, float3(1.0, 0.78, 0.28), hot);
    if (Thresholds.z > 0.5)
    {
        return CustomColor.rgb;
    }

    if (Thresholds.w < 6.5)
    {
        return float3(n, n, n);
    }

    if (Thresholds.w < 7.5)
    {
        return (FIELD_VOLUME_MODE > 0.5 ? float3(1.0, 0.800, 0.219) : float3(0.874510, 1.0, 0.482353)) * n;
    }

    if (Thresholds.w < 8.5)
    {
        return float3(0.223529, 1.0, 0.666667) * n;
    }

    if (Thresholds.w < 9.5)
    {
        return float3(1.0, 0.0, 0.392157) * n;
    }

    return color;
}

float3 PreviewSampleColor(float4 sample, float value, float n)
{
    if (Thresholds.w > 12.5)
        return (Thresholds.z > 0.5 ? CustomColor.rgb : float3(1.0, 1.0, 1.0)) * saturate(sample.a * Style.y);
    if (IsDynamicColorPreview())
    {
        float foodVisual = saturate(sample.a * Style.y);
        float slimeVisual = saturate(sample.r * Style.y);
        float foodPheromoneVisual = saturate(sample.g * Style.y);
        float basePheromoneVisual = saturate(sample.b * Style.y);
        float3 slimeColor = Thresholds.z > 0.5 ? CustomColor.rgb : (FIELD_VOLUME_MODE > 0.5 ? float3(1.0, 0.800, 0.219) : float3(0.874510, 1.0, 0.482353));
        float3 foodPheromoneColor = Thresholds.z > 0.5 && Thresholds.w < 8.5 ? CustomColor.rgb : float3(0.223529, 1.0, 0.666667);
        float3 basePheromoneColor = Thresholds.z > 0.5 && Thresholds.w < 9.5 ? CustomColor.rgb : float3(1.0, 0.0, 0.392157);

        float3 foreground = 0.0;
        float foregroundStrength = 0.0;
        if (Thresholds.w > 6.5 && Thresholds.w < 7.5)
        {
            foreground = slimeColor * slimeVisual;
            foregroundStrength = slimeVisual;
        }
        else if (Thresholds.w < 8.5 && Thresholds.w > 7.5)
        {
            foreground = foodPheromoneColor * foodPheromoneVisual;
            foregroundStrength = foodPheromoneVisual;
        }
        else if (Thresholds.w < 9.5 && Thresholds.w > 8.5)
        {
            foreground = basePheromoneColor * basePheromoneVisual;
            foregroundStrength = basePheromoneVisual;
        }
        else if (Thresholds.w < 10.5 && Thresholds.w > 9.5)
        {
            foreground = foodPheromoneColor * foodPheromoneVisual + basePheromoneColor * basePheromoneVisual;
            foregroundStrength = max(foodPheromoneVisual, basePheromoneVisual);
        }
        else if (Thresholds.w > 10.5)
        {
            foreground = slimeColor * slimeVisual
                + foodPheromoneColor * foodPheromoneVisual
                + basePheromoneColor * basePheromoneVisual;
            foregroundStrength = max(slimeVisual, max(foodPheromoneVisual, basePheromoneVisual));
        }

        return saturate(foreground);
    }

    return PreviewColor(value, n);
}

float4 RenderPlane(VSOutput input)
{
    float2 uv = ScreenToUv(input.Position.xy);
    if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0)
    {
        clip(-1.0);
    }

    float2 textureSize = max(ViewportAndTexture.zw, float2(1.0, 1.0));
    int2 texel = clamp((int2)floor(saturate(uv) * textureSize), int2(0, 0), (int2)textureSize - int2(1, 1));
    float4 sample = DensityTexture.Load(int3(texel, 0));
    float value = PreviewValue(sample);
    bool inRange = InPreviewRange(value);
    float n = saturate(value * Style.y);

    if (Style.z <= 0.5)
    {
        if (!inRange)
        {
            clip(-1.0);
        }
    }

    float3 color = PreviewSampleColor(sample, value, n);
    if (Thresholds.z > 0.5 && !IsDynamicColorPreview())
    {
        color = CustomColor.rgb * n;
    }
    else if (Thresholds.w > 0.5 && Thresholds.w < 1.5 && value < 0.01)
    {
        color = float3(0.113725, 0.074510, 0.207843);
    }

    if (Style.z > 0.5 && !inRange)
    {
        color = float3(0.0, 0.0, 0.0);
    }
    float alpha = Style.z > 0.5 || FIELD_FOOD_OVERLAY > 0.5 ? 1.0 : saturate(0.12 + n * Style.x);
    return float4(color, alpha);
}

float3 ScreenToWorldPoint(float2 screen, float depth)
{
    float4 world = mul(ScreenToWorld, float4(screen.x, screen.y, depth, 1.0));
    if (abs(world.w) <= 0.000001)
    {
        return world.xyz;
    }

    return world.xyz / world.w;
}

bool IntersectVolumeBox(float3 origin, float3 direction, out float enterT, out float exitT)
{
    float3 safeDirection = direction;
    safeDirection.x = abs(safeDirection.x) < 0.000001 ? (safeDirection.x < 0.0 ? -0.000001 : 0.000001) : safeDirection.x;
    safeDirection.y = abs(safeDirection.y) < 0.000001 ? (safeDirection.y < 0.0 ? -0.000001 : 0.000001) : safeDirection.y;
    safeDirection.z = abs(safeDirection.z) < 0.000001 ? (safeDirection.z < 0.0 ? -0.000001 : 0.000001) : safeDirection.z;

    float3 boxMin = float3(0.0, 0.0, 0.0);
    float3 boxMax = max(VolumeBox.xyz, float3(0.0001, 0.0001, 0.0001));
    float3 invDirection = 1.0 / safeDirection;
    float3 t0 = (boxMin - origin) * invDirection;
    float3 t1 = (boxMax - origin) * invDirection;
    float3 tNear = min(t0, t1);
    float3 tFar = max(t0, t1);
    enterT = max(max(tNear.x, tNear.y), tNear.z);
    exitT = min(min(tFar.x, tFar.y), tFar.z);
    return exitT > max(enterT, 0.0);
}

float4 SampleVolumeAtlasSlice(float2 voxelCoord, int z)
{
    int resX = max((int)VolumeGrid.x, 1);
    int resY = max((int)VolumeGrid.y, 1);
    int resZ = max((int)VolumeGrid.z, 1);
    int columns = max((int)VolumeGrid.w, 1);
    int rows = max((int)VolumeAtlas.x, 1);

    z = clamp(z, 0, resZ - 1);
    int column = z % columns;
    int row = z / columns;
    if (row >= rows)
    {
        return 0.0;
    }

    float2 atlasSize = max(ViewportAndTexture.zw, float2(1.0, 1.0));
    float2 clampedVoxel = clamp(voxelCoord, float2(0.0, 0.0), float2((float)(resX - 1), (float)(resY - 1)));
    float2 atlasPixel = float2((float)(column * resX), (float)(row * resY)) + clampedVoxel + 0.5;
    return DensityTexture.SampleLevel(AtlasSampler, atlasPixel / atlasSize, 0.0);
}

float4 SampleVolumeAtlasTrilinear(float3 worldPosition)
{
    int resX = max((int)VolumeGrid.x, 1);
    int resY = max((int)VolumeGrid.y, 1);
    int resZ = max((int)VolumeGrid.z, 1);

    float3 normalized = saturate(worldPosition / max(VolumeBox.xyz, float3(0.0001, 0.0001, 0.0001)));
    float3 coord = normalized * float3((float)max(resX - 1, 0), (float)max(resY - 1, 0), (float)max(resZ - 1, 0));
    int z0 = clamp((int)floor(coord.z), 0, resZ - 1);
    int z1 = min(z0 + 1, resZ - 1);
    float zBlend = frac(coord.z);
    float4 lower = SampleVolumeAtlasSlice(coord.xy, z0);
    float4 upper = SampleVolumeAtlasSlice(coord.xy, z1);
    return lerp(lower, upper, zBlend);
}

float4 LoadVolumeAtlasVoxel(int x, int y, int z);

float CubicWeight(float x)
{
    x = abs(x);
    if (x <= 1.0) return 1.0 - 2.5 * x * x + 1.5 * x * x * x;
    if (x < 2.0) return 2.0 - 4.0 * x + 2.5 * x * x - 0.5 * x * x * x;
    return 0.0;
}

float4 SampleVolumeAtlasTricubic(float3 worldPosition)
{
    int3 resolution = max((int3)VolumeGrid.xyz, int3(1, 1, 1));
    float3 normalized = saturate(worldPosition / max(VolumeBox.xyz, 0.0001));
    float3 coordinate = normalized * max(float3(resolution - 1), 0.0);
    int3 baseVoxel = (int3)floor(coordinate);
    float4 result = 0.0;
    float totalWeight = 0.0;
    float4 minimumSample = 1000000.0;
    float4 maximumSample = -1000000.0;
    [unroll]
    for (int z = -1; z <= 2; z++)
    {
        [unroll]
        for (int y = -1; y <= 2; y++)
        {
            [unroll]
            for (int x = -1; x <= 2; x++)
            {
                int3 voxel = clamp(baseVoxel + int3(x, y, z), 0, resolution - 1);
                float weight = CubicWeight((float)x - frac(coordinate.x))
                    * CubicWeight((float)y - frac(coordinate.y))
                    * CubicWeight((float)z - frac(coordinate.z));
                float4 voxelSample = LoadVolumeAtlasVoxel(voxel.x, voxel.y, voxel.z);
                result += voxelSample * weight;
                totalWeight += weight;
                minimumSample = min(minimumSample, voxelSample);
                maximumSample = max(maximumSample, voxelSample);
            }
        }
    }
    return clamp(result / max(totalWeight, 0.0001), minimumSample, maximumSample);
}

float4 SampleFancyVolume(float3 worldPosition)
{
    return FIELD_FANCY > 0.5 ? SampleVolumeAtlasTricubic(worldPosition) : SampleVolumeAtlasTrilinear(worldPosition);
}

float OccupancyPreviewValue(float4 sample)
{
    if (Thresholds.w > 0.5 && Thresholds.w < 1.5)
        return sample.r >= 0.0 && sample.r < 0.01 ? 1.0 : max(sample.r, 0.0);
    if (Thresholds.w < 5.5) return sample.r;
    if (Thresholds.w > 12.5) return sample.a;

    if (Thresholds.w < 6.5) return sample.a;
    if (Thresholds.w < 7.5) return sample.r;
    if (Thresholds.w < 8.5) return sample.g;
    if (Thresholds.w < 9.5) return sample.b;
    if (Thresholds.w < 10.5) return max(sample.g, sample.b);
    return max(sample.r, max(sample.g, sample.b));
}

float4 LoadVolumeAtlasVoxel(int x, int y, int z)
{
    int columns = max((int)VolumeGrid.w, 1);
    int column = z % columns;
    int row = z / columns;
    int2 atlasPixel = int2(column * max((int)VolumeGrid.x, 1) + x, row * max((int)VolumeGrid.y, 1) + y);
    return DensityTexture.Load(int3(atlasPixel, 0));
}

[numthreads(4, 4, 4)]
void CSBuildOccupancy(uint3 id : SV_DispatchThreadID)
{
    const int blockSize = 4;
    int blocksX = max(((int)VolumeGrid.x + blockSize - 1) / blockSize, 1);
    int blocksY = max(((int)VolumeGrid.y + blockSize - 1) / blockSize, 1);
    int blocksZ = max(((int)VolumeGrid.z + blockSize - 1) / blockSize, 1);
    if (id.x >= blocksX || id.y >= blocksY || id.z >= blocksZ) return;

    float maximumValue = 0.0;
    [unroll]
    for (int offsetZ = 0; offsetZ < blockSize; offsetZ++)
    {
        int z = (int)id.z * blockSize + offsetZ;
        if (z >= (int)VolumeGrid.z) break;
        [unroll]
        for (int offsetY = 0; offsetY < blockSize; offsetY++)
        {
            int y = (int)id.y * blockSize + offsetY;
            if (y >= (int)VolumeGrid.y) break;
            [unroll]
            for (int offsetX = 0; offsetX < blockSize; offsetX++)
            {
                int x = (int)id.x * blockSize + offsetX;
                if (x >= (int)VolumeGrid.x) break;
                maximumValue = max(maximumValue, OccupancyPreviewValue(LoadVolumeAtlasVoxel(x, y, z)));
            }
        }
    }

    int columns = max((int)VolumeGrid.w, 1);
    int column = (int)id.z % columns;
    int row = (int)id.z / columns;
    int2 atlasPixel = int2(column * blocksX + (int)id.x, row * blocksY + (int)id.y);
    OccupancyOutput[atlasPixel] = maximumValue;
}

#if defined(NUCLEI_VOLUME_FLAT) || defined(NUCLEI_VOLUME_CELL_OCCUPANCY) || defined(NUCLEI_VOLUME_HIERARCHY) || defined(NUCLEI_VOLUME_DISTANCE)
static const int CellBrickSize = 4;

int3 CellBrickGrid()
{
    return max(((int3)VolumeGrid.xyz + CellBrickSize - 2) / CellBrickSize, int3(1, 1, 1));
}

int2 CellBrickAtlasPixel(int3 brick, int3 grid)
{
    int columns = max((int)VolumeGrid.w, 1);
    return int2(brick.z % columns * grid.x + brick.x, brick.z / columns * grid.y + brick.y);
}

int3 CellHierarchyGrid(int3 leafGrid)
{
    return (leafGrid + 3) / 4;
}
#endif

#ifdef NUCLEI_VOLUME_DISTANCE
static const float CellDistanceCap = 8.0;

[numthreads(4, 4, 4)]
void CSInitializeCellDistance(uint3 id : SV_DispatchThreadID)
{
    int3 grid = CellBrickGrid();
    int3 brick = (int3)id;
    if (any(brick >= grid)) return;
    int2 pixel = CellBrickAtlasPixel(brick, grid);
    OccupancyOutput[pixel] = OccupancyTexture.Load(int3(pixel, 0)) > 0.0 ? 0.0 : CellDistanceCap;
}

[numthreads(4, 4, 4)]
void CSPropagateCellDistance(uint3 id : SV_DispatchThreadID)
{
    int3 grid = CellBrickGrid();
    int3 brick = (int3)id;
    if (any(brick >= grid)) return;
    int2 pixel = CellBrickAtlasPixel(brick, grid);
    float nearest = OccupancyTexture.Load(int3(pixel, 0));
    if (nearest > 0.0)
    {
        [unroll]
        for (int z = -1; z <= 1; z++)
        {
            [unroll]
            for (int y = -1; y <= 1; y++)
            {
                [unroll]
                for (int x = -1; x <= 1; x++)
                {
                    if (x != 0 || y != 0 || z != 0)
                    {
                        int3 neighbor = brick + int3(x, y, z);
                        if (all(neighbor >= 0) && all(neighbor < grid))
                            nearest = min(nearest, 1.0 + OccupancyTexture.Load(int3(CellBrickAtlasPixel(neighbor, grid), 0)));
                    }
                }
            }
        }
    }
    OccupancyOutput[pixel] = min(nearest, CellDistanceCap);
}
#endif

#ifdef NUCLEI_VOLUME_HIERARCHY
[numthreads(4, 4, 4)]
void CSBuildCellHierarchy(uint3 id : SV_DispatchThreadID)
{
    int3 leafGrid = CellBrickGrid();
    int3 parentGrid = CellHierarchyGrid(leafGrid);
    int3 parent = (int3)id;
    if (any(parent >= parentGrid)) return;
    int2 output = CellBrickAtlasPixel(parent, parentGrid);
    int3 first = parent * 4;
    int3 end = min(first + 4, leafGrid);
    [loop]
    for (int z = first.z; z < end.z; z++)
    {
        [loop]
        for (int y = first.y; y < end.y; y++)
        {
            [loop]
            for (int x = first.x; x < end.x; x++)
            {
                if (OccupancyTexture.Load(int3(CellBrickAtlasPixel(int3(x, y, z), leafGrid), 0)) > 0.0)
                {
                    OccupancyOutput[output] = 1.0;
                    return;
                }
            }
        }
    }
    OccupancyOutput[output] = 0.0;
}
#endif

#ifdef NUCLEI_VOLUME_CELL_OCCUPANCY
bool CellBrickHasDensity(int3 brick)
{
    int3 first = brick * CellBrickSize;
    int3 last = min(first + CellBrickSize, (int3)VolumeGrid.xyz - 1);
    // Include both boundary faces. Trilinear interpolation and nearest food
    // sampling can select any of the five samples spanning four cells.
    [loop]
    for (int z = first.z; z <= last.z; z++)
    {
        [loop]
        for (int y = first.y; y <= last.y; y++)
        {
            [loop]
            for (int x = first.x; x <= last.x; x++)
            {
                if (OccupancyPreviewValue(LoadVolumeAtlasVoxel(x, y, z)) > 0.0) return true;
            }
        }
    }
    return false;
}

[numthreads(4, 4, 4)]
void CSBuildCellOccupancy(uint3 id : SV_DispatchThreadID)
{
    int3 grid = CellBrickGrid();
    if (any((int3)id >= grid)) return;
    int3 brick = (int3)id;
    OccupancyOutput[CellBrickAtlasPixel(brick, grid)] = CellBrickHasDensity(brick) ? 1.0 : 0.0;
}
#endif

[numthreads(4, 4, 4)]
void CSBuildShadow(uint3 id : SV_DispatchThreadID)
{
    const int blockSize = 4;
    int blocksX = max(((int)VolumeGrid.x + blockSize - 1) / blockSize, 1);
    int blocksY = max(((int)VolumeGrid.y + blockSize - 1) / blockSize, 1);
    int blocksZ = max(((int)VolumeGrid.z + blockSize - 1) / blockSize, 1);
    if (id.x >= blocksX || id.y >= blocksY || id.z >= blocksZ) return;

    int columns = max((int)VolumeGrid.w, 1);
    float opticalDepth = 0.0;
    [loop]
    for (int step = 1; step <= 24; step++)
    {
        int3 sampleBlock = int3((int)id.x - step, (int)id.y - step, (int)id.z + step);
        if (any(sampleBlock < 0) || sampleBlock.x >= blocksX || sampleBlock.y >= blocksY || sampleBlock.z >= blocksZ) break;
        int sampleColumn = sampleBlock.z % columns;
        int sampleRow = sampleBlock.z / columns;
        float density = OccupancyTexture.Load(int3(sampleColumn * blocksX + sampleBlock.x, sampleRow * blocksY + sampleBlock.y, 0));
        opticalDepth += saturate(density * Style.y) * 0.12;
        if (opticalDepth > 4.0) break;
    }

    int column = (int)id.z % columns;
    int row = (int)id.z / columns;
    ShadowOutput[int2(column * blocksX + (int)id.x, row * blocksY + (int)id.y)] = exp(-opticalDepth);
}

float SampleShadow(float3 worldPosition)
{
    if (FIELD_FANCY < 0.5) return 1.0;
    const int blockSize = 4;
    int blocksX = max(((int)VolumeGrid.x + blockSize - 1) / blockSize, 1);
    int blocksY = max(((int)VolumeGrid.y + blockSize - 1) / blockSize, 1);
    int blocksZ = max(((int)VolumeGrid.z + blockSize - 1) / blockSize, 1);
    float3 normalized = saturate(worldPosition / max(VolumeBox.xyz, float3(0.0001, 0.0001, 0.0001)));
    int3 block = clamp((int3)floor(normalized * VolumeGrid.xyz / blockSize), 0, int3(blocksX - 1, blocksY - 1, blocksZ - 1));
    int columns = max((int)VolumeGrid.w, 1);
    int column = block.z % columns;
    int row = block.z / columns;
    return ShadowTexture.Load(int3(column * blocksX + block.x, row * blocksY + block.y, 0));
}

float SampleOccupancy(float3 worldPosition)
{
    if (UnusedTransform.x < 0.5) return 1.0;

    const int blockSize = 4;
    int blocksX = max(((int)VolumeGrid.x + blockSize - 1) / blockSize, 1);
    int blocksY = max(((int)VolumeGrid.y + blockSize - 1) / blockSize, 1);
    int blocksZ = max(((int)VolumeGrid.z + blockSize - 1) / blockSize, 1);
    float3 normalized = saturate(worldPosition / max(VolumeBox.xyz, float3(0.0001, 0.0001, 0.0001)));
    int3 block = clamp((int3)floor(normalized * float3(VolumeGrid.xyz) / blockSize), int3(0, 0, 0), int3(blocksX - 1, blocksY - 1, blocksZ - 1));
    int columns = max((int)VolumeGrid.w, 1);
    int column = block.z % columns;
    int row = block.z / columns;
    return OccupancyTexture.Load(int3(column * blocksX + block.x, row * blocksY + block.y, 0));
}

float4 SampleGradientAtlasSlice(float2 voxelCoord, int z)
{
    int resX = max((int)VolumeGrid.x, 1);
    int resY = max((int)VolumeGrid.y, 1);
    int resZ = max((int)VolumeGrid.z, 1);
    int columns = max((int)VolumeGrid.w, 1);
    int rows = max((int)VolumeAtlas.x, 1);

    z = clamp(z, 0, resZ - 1);
    int column = z % columns;
    int row = z / columns;
    if (row >= rows) return 0.0;

    float2 atlasSize = max(ViewportAndTexture.zw, float2(1.0, 1.0));
    float2 clampedVoxel = clamp(voxelCoord, float2(0.0, 0.0), float2((float)(resX - 1), (float)(resY - 1)));
    float2 atlasPixel = float2((float)(column * resX), (float)(row * resY)) + clampedVoxel + 0.5;
    return GradientTexture.SampleLevel(AtlasSampler, atlasPixel / atlasSize, 0.0);
}

float4 SampleGradientAtlasTrilinear(float3 worldPosition)
{
    int resX = max((int)VolumeGrid.x, 1);
    int resY = max((int)VolumeGrid.y, 1);
    int resZ = max((int)VolumeGrid.z, 1);
    float3 normalized = saturate(worldPosition / max(VolumeBox.xyz, float3(0.0001, 0.0001, 0.0001)));
    float3 coord = normalized * float3((float)max(resX - 1, 0), (float)max(resY - 1, 0), (float)max(resZ - 1, 0));
    int z0 = clamp((int)floor(coord.z), 0, resZ - 1);
    int z1 = min(z0 + 1, resZ - 1);
    return lerp(SampleGradientAtlasSlice(coord.xy, z0), SampleGradientAtlasSlice(coord.xy, z1), frac(coord.z));
}

float3 EstimateVolumeGradient(float3 worldPosition)
{
    int resX = max((int)VolumeGrid.x, 1);
    int resY = max((int)VolumeGrid.y, 1);
    int resZ = max((int)VolumeGrid.z, 1);
    float3 voxelStep = VolumeBox.xyz / max(float3((float)resX, (float)resY, (float)resZ), float3(1.0, 1.0, 1.0));

    float dx = PreviewValue(SampleVolumeAtlasTrilinear(worldPosition + float3(voxelStep.x, 0.0, 0.0)))
        - PreviewValue(SampleVolumeAtlasTrilinear(worldPosition - float3(voxelStep.x, 0.0, 0.0)));
    float dy = PreviewValue(SampleVolumeAtlasTrilinear(worldPosition + float3(0.0, voxelStep.y, 0.0)))
        - PreviewValue(SampleVolumeAtlasTrilinear(worldPosition - float3(0.0, voxelStep.y, 0.0)));
    float dz = PreviewValue(SampleVolumeAtlasTrilinear(worldPosition + float3(0.0, 0.0, voxelStep.z)))
        - PreviewValue(SampleVolumeAtlasTrilinear(worldPosition - float3(0.0, 0.0, voxelStep.z)));

    return float3(dx, dy, dz);
}

float3 EstimateBroadVolumeGradient(float3 worldPosition)
{
    int resX = max((int)VolumeGrid.x, 1);
    int resY = max((int)VolumeGrid.y, 1);
    int resZ = max((int)VolumeGrid.z, 1);
    float3 voxelStep = VolumeBox.xyz / max(float3((float)resX, (float)resY, (float)resZ), float3(1.0, 1.0, 1.0));
    float3 nearStep = voxelStep * 2.5;
    float3 farStep = voxelStep * 5.0;

    float3 nearGradient = float3(
        PreviewValue(SampleVolumeAtlasTrilinear(worldPosition + float3(nearStep.x, 0.0, 0.0)))
            - PreviewValue(SampleVolumeAtlasTrilinear(worldPosition - float3(nearStep.x, 0.0, 0.0))),
        PreviewValue(SampleVolumeAtlasTrilinear(worldPosition + float3(0.0, nearStep.y, 0.0)))
            - PreviewValue(SampleVolumeAtlasTrilinear(worldPosition - float3(0.0, nearStep.y, 0.0))),
        PreviewValue(SampleVolumeAtlasTrilinear(worldPosition + float3(0.0, 0.0, nearStep.z)))
            - PreviewValue(SampleVolumeAtlasTrilinear(worldPosition - float3(0.0, 0.0, nearStep.z))));
    float3 farGradient = float3(
        PreviewValue(SampleVolumeAtlasTrilinear(worldPosition + float3(farStep.x, 0.0, 0.0)))
            - PreviewValue(SampleVolumeAtlasTrilinear(worldPosition - float3(farStep.x, 0.0, 0.0))),
        PreviewValue(SampleVolumeAtlasTrilinear(worldPosition + float3(0.0, farStep.y, 0.0)))
            - PreviewValue(SampleVolumeAtlasTrilinear(worldPosition - float3(0.0, farStep.y, 0.0))),
        PreviewValue(SampleVolumeAtlasTrilinear(worldPosition + float3(0.0, 0.0, farStep.z)))
            - PreviewValue(SampleVolumeAtlasTrilinear(worldPosition - float3(0.0, 0.0, farStep.z))));

    return lerp(nearGradient, farGradient, 0.62);
}

float VolumeTransfer(float normalizedValue)
{
    float visible = smoothstep(0.02, 0.16, normalizedValue);
    return visible * pow(saturate(normalizedValue), 0.82);
}

float3 VolumeTransferV2(float previousValue, float normalizedValue, float gradientMagnitude)
{
    float intervalDensity = saturate((previousValue + normalizedValue) * 0.5);
    float intervalSpan = abs(normalizedValue - previousValue);
    float relativeGradient = max(gradientMagnitude / max(intervalDensity, 0.08), intervalSpan);
    float boundaryCoordinate = smoothstep(0.06, 0.45, relativeGradient);
    float2 transferUv = (float2(saturate(previousValue), saturate(normalizedValue)) * 63.0 + 0.5) / 64.0;
    float4 integrated = TransferTexture.SampleLevel(
        AtlasSampler,
        transferUv,
        0.0);
    float edge = pow(boundaryCoordinate, 1.2);
    float densityContrast = smoothstep(0.025, 0.22, intervalDensity);
    float visual = integrated.r
        * lerp(0.055, 1.85, edge)
        * lerp(0.40, 1.14, densityContrast);
    float emission = (integrated.g + 1.61 * pow(edge, 1.35))
        * lerp(0.90, 1.08, densityContrast);
    float ridge = max(integrated.b, integrated.r) * edge;
    return float3(visual, emission, ridge);
}

float ToneMapVolumeV2(float value)
{
    value = max(value, 0.0);
    return pow(1.0 - exp(-value * 1.50), 0.96);
}

float3 ToneMapVolumeV2(float3 color)
{
    if (Thresholds.z < 0.5 && Thresholds.w > 6.5 && Thresholds.w < 7.5)
    {
        // Preserve the approved slime hue through shading.
        float peak = max(color.r, max(color.g, color.b));
        float exposure = 1.75;
#if NUCLEI_SCULPTURAL_STYLE >= 3
        float rawPeak = ToneMapVolumeV2(peak) * exposure;
        const float knee = 0.60;
        const float headroom = 1.0 - knee;
        float aboveKnee = max(rawPeak - knee, 0.0);
        float mappedPeak = min(rawPeak, knee) + headroom * aboveKnee / (headroom + aboveKnee);
        return color / max(peak, 0.000001) * mappedPeak;
#else
        return color / max(peak, 0.000001) * saturate(ToneMapVolumeV2(peak) * exposure);
#endif
    }
    color = float3(ToneMapVolumeV2(color.r), ToneMapVolumeV2(color.g), ToneMapVolumeV2(color.b));
    float luminance = dot(color, float3(0.2126, 0.7152, 0.0722));
    return saturate(lerp(luminance.xxx, color, 1.42) * 1.13);
}

bool IsInsideVolume(float3 position)
{
    return all(position >= 0.0) && all(position <= VolumeBox.xyz);
}

float3 VolumeBoundaryNormal(float3 position)
{
    float3 boxMaximum = max(VolumeBox.xyz, float3(0.0001, 0.0001, 0.0001));
    float3 minimumDistance = abs(position);
    float3 maximumDistance = abs(boxMaximum - position);
    float closestDistance = min(
        min(minimumDistance.x, minimumDistance.y),
        min(minimumDistance.z, min(maximumDistance.x, min(maximumDistance.y, maximumDistance.z))));

    if (minimumDistance.x <= closestDistance + 0.00001) return float3(-1.0, 0.0, 0.0);
    if (maximumDistance.x <= closestDistance + 0.00001) return float3(1.0, 0.0, 0.0);
    if (minimumDistance.y <= closestDistance + 0.00001) return float3(0.0, -1.0, 0.0);
    if (maximumDistance.y <= closestDistance + 0.00001) return float3(0.0, 1.0, 0.0);
    if (minimumDistance.z <= closestDistance + 0.00001) return float3(0.0, 0.0, -1.0);
    return float3(0.0, 0.0, 1.0);
}

float4 SampleBoundaryCap(float3 boundaryPosition, float3 rayDirection, float voxelSize, float solidityScale)
{
    float3 outwardNormal = VolumeBoundaryNormal(boundaryPosition);
    float3 samplePosition = clamp(
        boundaryPosition - outwardNormal * voxelSize * 0.55,
        float3(0.0, 0.0, 0.0),
        VolumeBox.xyz);
#ifdef NUCLEI_VOLUME_REFERENCE
    float4 sample = SampleVolumeAtlasTrilinear(samplePosition);
#else
    float4 sample = SampleFancyVolume(samplePosition);
#endif
    float value = PreviewValue(sample);
    if (!InPreviewRange(value))
    {
        return float4(0.0, 0.0, 0.0, 0.0);
    }

    bool blockedSample = Thresholds.w > 0.5 && Thresholds.w < 1.5 && value >= 0.0 && value < 0.01;
    float normalizedValue = blockedSample ? 1.0 : saturate(value * Style.y);
    float presence = sqrt(saturate(VolumeTransfer(normalizedValue)));
    if (presence <= 0.0001)
    {
        return float4(0.0, 0.0, 0.0, 0.0);
    }

    float visual = max(VolumeTransfer(normalizedValue), normalizedValue);
    float3 color = PreviewSampleColor(sample, value, visual);
    if (blockedSample) color = float3(0.113725, 0.074510, 0.207843);
    if (Thresholds.z > 0.5 && !IsDynamicColorPreview() && !blockedSample)
    {
        color = CustomColor.rgb * visual;
    }

    float3 surfaceNormal = outwardNormal;
    if (dot(surfaceNormal, rayDirection) > 0.0) surfaceNormal = -surfaceNormal;
    float3 lightDirection = normalize(-rayDirection + float3(-0.32, -0.24, 0.52));
    float diffuse = saturate(dot(surfaceNormal, lightDirection));
    float rim = pow(1.0 - saturate(dot(surfaceNormal, -rayDirection)), 2.2);
    float skyLight = lerp(0.96, 1.04, saturate(surfaceNormal.z * 0.5 + 0.5));
    float lighting = (0.84 + diffuse * 0.14 + rim * 0.02) * skyLight;
    color *= lighting;

    return float4(color, presence * 0.28 * solidityScale);
}

float CoarseVolumeShadow(float3 position, float3 lightDirection, float voxelSize)
{
    float opticalDepth = 0.0;
    [unroll]
    for (int shadowIndex = 0; shadowIndex < 4; shadowIndex++)
    {
        float distanceInVoxels = 2.0 + shadowIndex * 2.5;
        float3 shadowPosition = position + lightDirection * voxelSize * distanceInVoxels;
        if (!IsInsideVolume(shadowPosition))
        {
            break;
        }

        float shadowValue = PreviewValue(SampleVolumeAtlasTrilinear(shadowPosition));
        float shadowDensity = VolumeTransfer(saturate(shadowValue * Style.y));
        opticalDepth += shadowDensity * 0.34;
    }

#if NUCLEI_SCULPTURAL_STYLE == 7
    return lerp(0.52, 1.0, exp(-opticalDepth));
#else
    return lerp(0.82, 1.0, exp(-opticalDepth));
#endif
}

float RayPositionToDepth(float3 nearWorld, float3 farWorld, float3 worldPosition, float2 screen)
{
    float3 ray = farWorld - nearWorld;
    float rayLength = max(length(ray), 0.000001);
    float q = saturate(dot(worldPosition - nearWorld, ray / rayLength) / rayLength);
    float w0 = ScreenToWorld[3][0] * screen.x + ScreenToWorld[3][1] * screen.y + ScreenToWorld[3][3];
    float perspective = ScreenToWorld[3][2];
    float denominator = w0 + perspective * (1.0 - q);
    if (abs(denominator) <= 0.000001)
    {
        return q;
    }

    return saturate((q * w0) / denominator);
}

float3 ShadeVolume(float3 color, float3 worldPosition, float3 rayDirection, float depthAlongRay)
{
    float3 gradient = EstimateVolumeGradient(worldPosition);
    float gradientStrength = length(gradient);
    float depthCue = lerp(1.06, 0.72, saturate(depthAlongRay));
    if (gradientStrength <= 0.00001)
    {
        return color * depthCue;
    }

    float3 normal = normalize(gradient);
    float3 lightDirection = normalize(-rayDirection + float3(-0.25, -0.35, 0.45));
    float diffuse = abs(dot(normal, lightDirection));
    float facing = abs(dot(normal, -rayDirection));
    float lighting = 0.62 + diffuse * 0.34 + pow(1.0 - facing, 2.0) * 0.12;
    return color * lighting * depthCue;
}

#ifdef NUCLEI_VOLUME_REFERENCE
float LatticeSampleT(float startT, float exitT, float stepLength, int index, int steps)
{
    return index == steps ? exitT : min(startT + index * stepLength, exitT);
}
#endif

#ifdef NUCLEI_VOLUME_FLAT
Texture2D<float> TraversalMetadata : register(t7);

float3 CellSampleIndex(float3 position)
{
    return saturate(position / max(VolumeBox.xyz, float3(0.0001, 0.0001, 0.0001))) * (VolumeGrid.xyz - 1.0);
}

int3 CellBrickAt(float3 index, int3 brickGrid)
{
    return min((int3)floor(index / CellBrickSize), brickGrid - 1);
}

float CellBrickExit(float coordinate, float direction, float low, float high)
{
    if (direction == 0.0) return 3.402823e+38;
    return max(0.0, ((direction > 0.0 ? high : low) - coordinate) / direction);
}

int ResumeCellLattice(float3 rayOrigin, float3 direction, float startT, float exitT, float stepLength,
    int index, int steps, float sampleT, float3 coordinates, int3 firstBrick, int3 lastBrick, int3 brickGrid)
{
    float3 indexDirection = direction / max(VolumeBox.xyz, float3(0.0001, 0.0001, 0.0001)) * (VolumeGrid.xyz - 1.0);
    float3 low = firstBrick * CellBrickSize;
    float3 high = min((lastBrick + 1) * CellBrickSize, VolumeGrid.xyz - 1.0);
    float3 exitDistances = float3(
        CellBrickExit(coordinates.x, indexDirection.x, low.x, high.x),
        CellBrickExit(coordinates.y, indexDirection.y, low.y, high.y),
        CellBrickExit(coordinates.z, indexDirection.z, low.z, high.z));
    float boundary = min(exitT, sampleT + min(exitDistances.x, min(exitDistances.y, exitDistances.z)));
    int resume = clamp((int)ceil((boundary - startT) / stepLength), index + 1, steps + 1);
    // Check the last sample skipped with the same coordinate computation as
    // the sampler. This protects ties and any rounding across a brick face.
    float last = LatticeSampleT(startT, exitT, stepLength, resume - 1, steps);
    int3 lastSkipped = CellBrickAt(CellSampleIndex(rayOrigin + direction * last), brickGrid);
    if (any(lastSkipped < firstBrick) || any(lastSkipped > lastBrick))
        return index + 1;
    return resume;
}
#endif

#ifdef NUCLEI_EXPERIMENT_COUNTS
static uint ExperimentInteriorSamples = 0;
#endif

#if NUCLEI_SURFACE > 0
#if NUCLEI_SURFACE_AO > 0
float SurfaceProbe(float3 probePosition)
{
    if (any(probePosition < 0.0) || any(probePosition > VolumeBox.xyz)) return 0.0;
    float density = saturate(PreviewValue(SampleVolumeAtlasTrilinear(probePosition)) * Style.y);
    #if NUCLEI_SURFACE_AO == 5
    return smoothstep(0.06, 0.28, density);
#else
    return smoothstep(0.20, 0.64, density);
#endif
}

float SurfaceVisibility(float3 hit, float3 outward, float3 voxel)
{
    float blocked = 0.60 * SurfaceProbe(hit + outward * voxel * 1.65)
                  + 0.40 * SurfaceProbe(hit + outward * voxel * 3.80);
#if NUCLEI_SURFACE_AO >= 4
    // Select a fixed world-space frame. Its pattern stays with the volume during orbit.
    float3 tangent = normalize(cross(outward, abs(outward.z) < 0.85 ? float3(0,0,1) : float3(0,1,0)));
    float3 bitangent = cross(outward, tangent);
#if NUCLEI_SURFACE_AO == 5
    // Reach sideways across junctions and gaps several voxels wide. Near-normal probes stay short.
    float sides = SurfaceProbe(hit + (1.2 * outward + 5.2 * tangent + 2.3 * bitangent) * voxel)
                + SurfaceProbe(hit + (2.5 * outward - 8.0 * tangent - 3.0 * bitangent) * voxel);
    blocked = 0.24 * blocked + 0.38 * sides;
#else
    float sides = SurfaceProbe(hit + (2.5 * outward + 2.0 * tangent) * voxel)
                + SurfaceProbe(hit + (4.4 * outward - 2.5 * tangent + 1.1 * bitangent) * voxel);
    blocked = 0.60 * blocked + 0.20 * sides;
#endif
#endif
    return 1.0 - 0.92 * blocked;
}
#endif

float3 IlluminateExperimentalSurface(float3 material, float3 gradient, float3 ray, float depth
#if NUCLEI_SURFACE_TONE
    , float3 hit, float3 voxel
#endif
    )
{
    float3 outward = -normalize(gradient);
    const float3 key = normalize(float3(-0.65, -0.48, 0.59));
    float diffuse = saturate((dot(outward, key) + 0.24) / 1.24);
    float facing = saturate(dot(outward, -ray));
    float sky = saturate(0.5 + 0.5 * outward.z);
    float highlight = pow(saturate(dot(outward, normalize(key - ray))), 14.0);
    float lighting = 0.20 + 0.58 * diffuse + 0.13 * sky
        + 0.05 * (1.0 - facing) * (1.0 - facing) + 0.085 * highlight;
#if NUCLEI_SURFACE_TONE
    float visible = 1.0;
#if NUCLEI_SURFACE_AO > 0
    visible = SurfaceVisibility(hit, outward, voxel);
#endif
    float ambient = (0.25 + 0.21 * sky) * visible;
    float direct = 0.47 * diffuse + 0.040 * (1.0 - facing) * (1.0 - facing)
        + 0.040 * highlight;
    float response = 1.0 - exp(-2.10 * (ambient + direct) * lerp(1.0, 0.67, depth));
    return material * response;
#else
    return ToneMapVolumeV2(material * lighting * lerp(1.0, 0.60, depth));
#endif
}

float3 ExperimentalSurfaceMaterial(float4 sample, float value, float density)
{
    if (Thresholds.z > 0.5 && !IsDynamicColorPreview()) return CustomColor.rgb;
    if (Thresholds.z < 0.5 && Thresholds.w > 6.5 && Thresholds.w < 7.5)
    {
#if NUCLEI_SURFACE_MATERIAL == 1
        return float3(0.97, 0.98, 1.0);
#elif NUCLEI_SURFACE_MATERIAL == 2
        return float3(1.0, 0.925, 0.79);
#else
        return float3(1.0, 0.800, 0.219);
#endif
    }
    return PreviewSampleColor(sample, value, max(0.55, density));
}
#endif
#ifdef NUCLEI_VOLUME_REFERENCE
float4 RenderVolume(VSOutput input, out float representativeDepth, out uint4 contributingSamples, float referenceSpacing)
#else
float4 RenderVolume(VSOutput input, out float representativeDepth)
#endif
{
#ifdef NUCLEI_VOLUME_REFERENCE
    contributingSamples = 0;
#endif
    float3 nearWorld = ScreenToWorldPoint(input.Position.xy, 0.0);
    float3 farWorld = ScreenToWorldPoint(input.Position.xy, 1.0);
    float3 viewDirection = normalize(farWorld - nearWorld);
    float volumeDiagonal = length(VolumeBox.xyz);
    bool perspectiveProjection = Unused2.w > 0.5;
    float3 rayOrigin = perspectiveProjection
        ? Unused2.xyz
        : nearWorld - viewDirection * (volumeDiagonal + 1.0);
    float3 direction = perspectiveProjection
        ? normalize(farWorld - rayOrigin)
        : viewDirection;
    representativeDepth = input.Position.z;

    float enterT;
    float exitT;
    if (!IntersectVolumeBox(rayOrigin, direction, enterT, exitT))
    {
#ifdef NUCLEI_VOLUME_REFERENCE
        return 0.0;
#else
        clip(-1.0);
#endif
    }

    float startT = max(enterT, 0.0);
    float travel = max(exitT - startT, 0.0001);
    int configuredSteps = clamp((int)VolumeAtlas.y, 8, 256);
    bool version2 = FIELD_RENDERER_VERSION > 1.5;

    float3 voxelExtent = VolumeBox.xyz / max(VolumeGrid.xyz, float3(1.0, 1.0, 1.0));
    float voxelSize = max(min(voxelExtent.x, min(voxelExtent.y, voxelExtent.z)), 0.0001);
    int maxSteps = clamp(configuredSteps, 24, 256);
    int steps = clamp((int)ceil((travel / voxelSize) * 0.82), 24, maxSteps);
#ifdef NUCLEI_VOLUME_REFERENCE
    if (referenceSpacing > 0.0)
    {
        steps = max(1, (int)ceil(travel / (voxelSize * referenceSpacing)));
    }
#endif
    float baseStepLength = travel / (float)steps;
#ifdef NUCLEI_VOLUME_REFERENCE
    float t = startT;
#else
    float temporalNoise = frac(sin(dot(input.Position.xy, float2(12.9898, 78.233)) + UnusedTransform.z * 37.719) * 43758.5453);
    float t = startT + (FIELD_FANCY > 0.5 ? temporalNoise * baseStepLength : 0.0);
#endif

    float4 accumulated = float4(0.0, 0.0, 0.0, 0.0);
    float strongestContribution = 0.0;
    float3 strongestPosition = rayOrigin + direction * startT;
    float strongestDepth = 0.0;
    float3 representativePositionAccumulator = 0.0;
    float representativeWeight = 0.0;
    float representativeDepthMoment = 0.0;
    float representativeDepthMoment2 = 0.0;
    float ridgePeak = 0.0;
    float3 ridgeColor = 0.0;
    bool firstSurfaceFound = false;
    float3 firstSurfacePosition = 0.0;
    float3 firstSurfaceNormal = 0.0;
    float3 firstSurfaceColor = 0.0;
    float firstSurfaceStrength = 0.0;
    float firstSurfaceDepth = 0.0;
    float3 startPosition = strongestPosition;
    if (enterT >= 0.0)
    {
        float4 entryCap = SampleBoundaryCap(startPosition, direction, voxelSize, 1.0);
        if (entryCap.a > 0.0)
        {
            float entryContribution = entryCap.a;
            accumulated.rgb += entryContribution * entryCap.rgb;
            accumulated.a += entryContribution;
            representativePositionAccumulator += entryContribution * startPosition;
            representativeWeight += entryContribution;
        }
    }
    float previousNormalizedValue = saturate(PreviewValue(SampleVolumeAtlasTrilinear(startPosition)) * Style.y);
#if NUCLEI_SURFACE > 0
    bool adjacentSurfaceSample = true; // Density at startT was read above.
    bool surfaceTerminated = false;
#if NUCLEI_SURFACE < 3
    float3 precedingSurfaceGradient = 0.0;
#endif
#endif
    float nextStepScale = 1.0;
#if (NUCLEI_GRAIN_FLAGS & 4)
    float3 previousGradient = 0.0;
#endif
#if (NUCLEI_GRAIN_FLAGS & 8)
    // Interleaved gradient noise, fixed to the reduced-raster pixel.
    // Jitter the evaluation point, keeping the integration interval intact.
    float samplePhase = 0.20 + 0.60 * frac(52.9829189 *
        frac(dot(floor(input.Position.xy), float2(0.06711056, 0.00583715))));
#elif NUCLEI_GRAIN_DIAG == 15
    const float samplePhase = 0.50;
#elif NUCLEI_GRAIN_DIAG == 16
    const float samplePhase = 0.25;
#endif
#ifdef NUCLEI_STRICT_FAST_SAMPLES
    // Brick lookups skip empty space without spending an interior integration sample.
#if NUCLEI_GRAIN_DIAG == 18
    int interiorSamplesLeft = configuredSteps;
#else
    int interiorSamplesLeft = min(configuredSteps, 128);
#endif
#endif

    [loop]
#ifdef NUCLEI_VOLUME_REFERENCE
    for (int i = 0; i < steps; i++)
    {
        if (accumulated.a > 0.985)
        {
            break;
        }
        // The lattice index sets the sample independently of the preceding
        // step. Round the final sample to the exact exit face.
        float sampleT = LatticeSampleT(startT, exitT, baseStepLength, i + 1, steps);
        float localStepLength = sampleT - t;
        float3 position = rayOrigin + direction * sampleT;
#ifdef NUCLEI_VOLUME_FLAT
        if (previousNormalizedValue == 0.0)
        {
            float3 coordinates = CellSampleIndex(position);
            int3 brickGrid = CellBrickGrid();
            int3 brick = CellBrickAt(coordinates, brickGrid);
            if (OccupancyTexture.Load(int3(CellBrickAtlasPixel(brick, brickGrid), 0)) == 0.0)
            {
                // Zero current and previous density give zero extinction even
                // with a nonzero gradient. A nonzero predecessor is evaluated
                // normally because the transfer integrates across the interval.
                int3 first = brick, last = brick;
                if ((int)ScreenToUv2.z == 1)
                {
                    int3 parent = brick / 4;
                    int3 parentGrid = CellHierarchyGrid(brickGrid);
                    if (TraversalMetadata.Load(int3(CellBrickAtlasPixel(parent, parentGrid), 0)) == 0.0)
                    {
                        first = parent * 4;
                        last = min(first + 3, brickGrid - 1);
                    }
                }
                else if ((int)ScreenToUv2.z == 2)
                {
                    int radius = max(0, (int)TraversalMetadata.Load(int3(CellBrickAtlasPixel(brick, brickGrid), 0)) - 1);
                    first = max(0, brick - radius);
                    last = min(brick + radius, brickGrid - 1);
                }
                int resume = ResumeCellLattice(rayOrigin, direction, startT, exitT, baseStepLength,
                    i + 1, steps, sampleT, coordinates, first, last, brickGrid);
                t = LatticeSampleT(startT, exitT, baseStepLength, resume - 1, steps);
                i = resume - 2;
                continue;
            }
        }
#endif
        float4 sample = SampleVolumeAtlasTrilinear(position);
#else
    for (int i = 0; i < 256; i++)
    {
        if (t >= exitT - 0.000001 || accumulated.a > 0.985)
        {
            break;
        }

        float3 currentPosition = rayOrigin + direction * t;
        float occupancy = SampleOccupancy(currentPosition);
        if (FIELD_FOOD_OVERLAY > 0.5 ? occupancy <= 0.0 : occupancy * Style.y < 0.006)
        {
            float blockWorldSize = voxelSize * 4.0;
            float3 blockCoord = floor(currentPosition / blockWorldSize);
            float3 blockMin = blockCoord * blockWorldSize;
            float3 blockMax = min(blockMin + blockWorldSize, VolumeBox.xyz);
            float3 safeDirection = direction;
            safeDirection.x = abs(safeDirection.x) < 0.000001 ? (safeDirection.x < 0.0 ? -0.000001 : 0.000001) : safeDirection.x;
            safeDirection.y = abs(safeDirection.y) < 0.000001 ? (safeDirection.y < 0.0 ? -0.000001 : 0.000001) : safeDirection.y;
            safeDirection.z = abs(safeDirection.z) < 0.000001 ? (safeDirection.z < 0.0 ? -0.000001 : 0.000001) : safeDirection.z;
            float3 boundary = float3(
                safeDirection.x > 0.0 ? blockMax.x : blockMin.x,
                safeDirection.y > 0.0 ? blockMax.y : blockMin.y,
                safeDirection.z > 0.0 ? blockMax.z : blockMin.z);
            float3 axisDistance = (boundary - currentPosition) / safeDirection;
            float skipDistance = min(axisDistance.x, min(axisDistance.y, axisDistance.z));
            t = min(exitT, t + max(skipDistance, baseStepLength) + voxelSize * 0.001);
            previousNormalizedValue = 0.0;
#if NUCLEI_SURFACE > 0
            adjacentSurfaceSample = false;
#if NUCLEI_SURFACE < 3
            precedingSurfaceGradient = 0.0;
#endif
#endif
#if (NUCLEI_GRAIN_FLAGS & 4)
            previousGradient = 0.0;
#endif
            continue;
        }

        int remainingIterations = max(256 - i, 1);
#ifdef NUCLEI_STRICT_FAST_SAMPLES
        if (interiorSamplesLeft == 0) break;
        remainingIterations = min(remainingIterations, interiorSamplesLeft);
#endif
        float minimumStepToFinish = (exitT - t) / remainingIterations;
        float localStepLength = max(baseStepLength * nextStepScale, minimumStepToFinish);
        float sampleT = min(t + localStepLength, exitT);
#ifdef NUCLEI_STRICT_FAST_SAMPLES
        // Avoid losing the exit to floating-point rounding when this is the last sample.
        if (interiorSamplesLeft == 1) sampleT = exitT;
        interiorSamplesLeft--;
#ifdef NUCLEI_EXPERIMENT_COUNTS
        ExperimentInteriorSamples++;
#endif
#endif
        localStepLength = sampleT - t;
#if (NUCLEI_GRAIN_FLAGS & 8) || NUCLEI_GRAIN_DIAG == 15 || NUCLEI_GRAIN_DIAG == 16
        float3 position = rayOrigin + direction * lerp(t, sampleT, samplePhase);
#else
        float3 position = rayOrigin + direction * sampleT;
#endif
#if NUCLEI_RECON_DIAGNOSTIC == 2
        float3 finiteGrid = max(float3(VolumeGrid.xyz) - 1.0, 1.0);
        float3 lattice = round(saturate(position / max(VolumeBox.xyz, 0.0001)) * finiteGrid);
        float4 sample = SampleFancyVolume(lattice * VolumeBox.xyz / finiteGrid);
#else
        float4 sample = SampleFancyVolume(position);
#endif
#endif
        // Edible food occupies authored voxels; interpolation must not inflate
        // it into rounded blobs. Both Ant Food and combined modes read the same
        // atlas channel and use the same moderately opaque material below.
        if (IsDynamicColorPreview())
        {
            int3 foodVoxel = (int3)round(saturate(position / VolumeBox.xyz) * (VolumeGrid.xyz - 1.0));
            sample.a = LoadVolumeAtlasVoxel(foodVoxel.x, foodVoxel.y, foodVoxel.z).a;
        }
        float value = PreviewValue(sample);
        bool foodSample = FIELD_FOOD_OVERLAY > 0.5 && sample.a > 0.0;
        // Food keeps its own material even when a stronger pheromone occupies
        // the same voxel. Otherwise partially consumed food changes appearance
        // simply by switching between standalone and combined previews.
        if (foodSample) value = sample.a;
        bool blockedSample = Thresholds.w > 0.5 && Thresholds.w < 1.5 && value >= 0.0 && value < 0.01;
        float normalizedValue = blockedSample ? 1.0 : saturate(value * Style.y);
#if NUCLEI_GRAIN_DIAG == 17
        // Diagnostic only. Apply a symmetric spatial low-pass to density while
        // leaving the lighting gradient at the same sample position.
        float3 offset = voxelExtent * 0.8;
        float neighbors =
            PreviewValue(SampleFancyVolume(position + float3(offset.x, 0.0, 0.0))) +
            PreviewValue(SampleFancyVolume(position - float3(offset.x, 0.0, 0.0))) +
            PreviewValue(SampleFancyVolume(position + float3(0.0, offset.y, 0.0))) +
            PreviewValue(SampleFancyVolume(position - float3(0.0, offset.y, 0.0))) +
            PreviewValue(SampleFancyVolume(position + float3(0.0, 0.0, offset.z))) +
            PreviewValue(SampleFancyVolume(position - float3(0.0, 0.0, offset.z)));
        value = 0.5 * value + neighbors / 12.0;
        normalizedValue = saturate(value * Style.y);
#endif
#if NUCLEI_SURFACE == 3
        // At an occupied segment after a skip, recover a real bracket only if
        // the first endpoint could contain a crossing. Use no other extra density reads.
        float before = previousNormalizedValue;
        if (!adjacentSurfaceSample && normalizedValue >= NUCLEI_ISO_THRESHOLD)
            before = saturate(PreviewValue(SampleFancyVolume(currentPosition)) * Style.y);
        float rise = normalizedValue - before;
        [branch] if (!foodSample && !blockedSample && InPreviewRange(value)
            && before < NUCLEI_ISO_THRESHOLD && normalizedValue >= NUCLEI_ISO_THRESHOLD && rise > 0.014)
        {
            float fraction = saturate((NUCLEI_ISO_THRESHOLD - before) / rise);
            float3 hit = rayOrigin + direction * lerp(t, sampleT, fraction);
            float4 gradient = SampleGradientAtlasTrilinear(hit);
            if (dot(gradient.xyz, direction) > 0.012 && gradient.a * Style.y > 0.008)
            {
#ifdef NUCLEI_EXPERIMENT_COUNTS
                return float4((float)ExperimentInteriorSamples, 1.0, 1.0, 1.0);
#else
                float depth = saturate((lerp(t, sampleT, fraction) - startT) / travel);
                representativeDepth = RayPositionToDepth(nearWorld, farWorld, hit, input.Position.xy);
                float confidence = smoothstep(0.018, 0.15, rise);
                float alpha = lerp(0.88, 0.995, confidence);
                float3 color = IlluminateExperimentalSurface(
                    ExperimentalSurfaceMaterial(sample, value, normalizedValue), gradient.xyz, direction, depth
#if NUCLEI_SURFACE_TONE
                    , hit, voxelExtent
#endif
                    );
#if NUCLEI_SURFACE_DEPTH_PROBE
                return float4(color, representativeDepth);
#endif
                float hitWeight = (1.0 - accumulated.a) * alpha;
                float alphaWithCap = accumulated.a + hitWeight;
                return float4((accumulated.rgb + color * hitWeight) / max(alphaWithCap, 0.001), alphaWithCap);
#endif
            }
        }
#else
        float4 gradientSample = version2 ? SampleGradientAtlasTrilinear(position) : 0.0;
#if NUCLEI_SURFACE > 0
        [branch] if (!firstSurfaceFound && adjacentSurfaceSample && !foodSample && !blockedSample
            && InPreviewRange(value) && previousNormalizedValue < NUCLEI_ISO_THRESHOLD
            && normalizedValue >= NUCLEI_ISO_THRESHOLD)
        {
            float rise = normalizedValue - previousNormalizedValue;
            float fraction = saturate((NUCLEI_ISO_THRESHOLD - previousNormalizedValue) / max(rise, 0.001));
            float3 normal = lerp(precedingSurfaceGradient, gradientSample.xyz, fraction);
            if (rise > 0.014 && dot(normal, direction) > 0.012 && gradientSample.a * Style.y > 0.008)
            {
                firstSurfaceFound = true;
                float hitT = lerp(t, sampleT, fraction);
                firstSurfacePosition = rayOrigin + direction * hitT;
                firstSurfaceNormal = normal;
                firstSurfaceColor = ExperimentalSurfaceMaterial(sample, value, normalizedValue);
                firstSurfaceStrength = lerp(0.65, 1.0, smoothstep(0.018, 0.15, rise));
                firstSurfaceDepth = saturate((hitT - startT) / travel);
            }
        }
        precedingSurfaceGradient = gradientSample.xyz;
#endif
        float gradientMagnitude = gradientSample.a * Style.y;
        nextStepScale = 1.0;
        if (InPreviewRange(value))
        {
            float3 transferSample = version2
                ? VolumeTransferV2(previousNormalizedValue, normalizedValue, gradientMagnitude)
                : float3(VolumeTransfer(normalizedValue), 1.0, 0.0);
            if (foodSample) transferSample = float3(sqrt(saturate(sample.a * Style.y)), 1.0, 0.0);
            if (blockedSample) transferSample = float3(1.0, 1.0, 0.0);
            float visual = transferSample.r;
            float emission = transferSample.g;
            float boundary = transferSample.b;
            float extinctionScale = version2 ? 0.076 : 0.075;
            if (foodSample || blockedSample) extinctionScale = 0.25;
            float opticalDepth = visual * VolumeAtlas.z * extinctionScale * (localStepLength / voxelSize);
            float sampleAlpha = 1.0 - exp(-opticalDepth);
            float contribution = (1.0 - accumulated.a) * sampleAlpha;
#ifdef NUCLEI_VOLUME_REFERENCE
            // Four exactly represented 24-bit masks in an RGBA32F diagnostic target.
            if (ScreenToUv2.w > 0.5 && contribution > 0.0 && i < 96)
            {
                uint lane = (uint)i / 24u;
                uint bit = 1u << ((uint)i % 24u);
                contributingSamples |= uint4(lane == 0u ? bit : 0u, lane == 1u ? bit : 0u,
                    lane == 2u ? bit : 0u, lane == 3u ? bit : 0u);
            }
#endif
            float3 color = PreviewSampleColor(sample, value, visual);
            if (foodSample)
                color = Thresholds.w > 12.5 && Thresholds.z > 0.5 ? CustomColor.rgb : float3(0.82, 0.86, 0.90);
            if (blockedSample) color = float3(0.113725, 0.074510, 0.207843);
            if (Thresholds.z > 0.5 && !IsDynamicColorPreview() && !blockedSample)
            {
                color = CustomColor.rgb * visual;
            }

            if (version2 && !foodSample)
            {
                float3 normal = gradientSample.xyz;
#if (NUCLEI_GRAIN_FLAGS & 4)
                // Reuse a nearby previous gradient where both directions agree.
                // Keep the density transfer and the input to confidence independent.
                float continuity = step(0.000001, dot(previousGradient, normal));
                normal = lerp(normal, previousGradient,
                    0.34 * continuity * step(localStepLength, 1.25 * voxelSize)
                    * step(0.015, previousNormalizedValue));
#endif
                float normalLength = length(normal);
#if NUCLEI_SCULPTURAL_STYLE >= 2
                const float3 keyLight = normalize(float3(-0.65, -0.48, 0.59));
                float lighting = 0.43;
                if (normalLength > 0.0001)
                {
                    float3 outward = -normal / normalLength;
                    float keyDot = dot(outward, keyLight);
                    float hemisphere = saturate(outward.z * 0.5 + 0.5);
#if NUCLEI_SCULPTURAL_STYLE == 6
                    const float wrap = 0.10;
                    float diffuse = saturate((keyDot + wrap) / (1.0 + wrap));
                    float rim = 1.0 - saturate(abs(dot(outward, -direction)));
                    float sculptural = 0.19 + 0.19 * hemisphere + 0.88 * diffuse
                        + 0.048 * rim * rim;
#elif NUCLEI_SCULPTURAL_STYLE >= 5
#if NUCLEI_GRAIN_FLAGS || NUCLEI_GRAIN_DIAG == 13 || NUCLEI_GRAIN_DIAG == 14
                    float rim = 1.0 - saturate(abs(dot(outward, -direction)));
#if (NUCLEI_GRAIN_FLAGS & 2)
                    // Wrap the key further and lower the view-dependent rim.
                    const float wrap = 0.36;
                    const float diffuseGain = 0.72;
                    const float rimGain = 0.026;
                    const float ambient = 0.21;
#else
                    const float wrap = 0.22;
                    const float diffuseGain = 0.84;
                    const float rimGain = 0.065;
                    const float ambient = 0.20;
#endif
                    float diffuse = saturate((keyDot + wrap) / (1.0 + wrap));
#if NUCLEI_GRAIN_DIAG == 13
                    diffuse = 0.32;
#elif NUCLEI_GRAIN_DIAG == 14
                    rim = 0.0;
#endif
                    float sculptural = ambient + 0.13 * hemisphere + diffuseGain * diffuse
                        + rimGain * rim;
#else
                    const float wrap = 0.22;
                    float diffuse = saturate((keyDot + wrap) / (1.0 + wrap));
                    float rim = 1.0 - saturate(abs(dot(outward, -direction)));
                    float sculptural = 0.20 + 0.13 * hemisphere + 0.84 * diffuse
                        + 0.065 * rim * rim;
#endif
#else
                    float sculptural = 0.22 + 0.10 * hemisphere + 0.88 * saturate(keyDot);
#endif
#if NUCLEI_SCULPTURAL_STYLE >= 4
#if (NUCLEI_GRAIN_FLAGS & 1)
                    float confidence = smoothstep(0.23, 0.72, normalLength)
                        * smoothstep(0.022, 0.13, gradientMagnitude);
#else
                    float confidence = smoothstep(0.14, 0.57, normalLength);
#endif
                    lighting = lerp(lighting, sculptural, confidence);
#else
                    lighting = sculptural;
#endif
                }
#else
                float3 lightDirection = normalize(-direction + float3(-0.25, -0.35, 0.45));
                float lighting = 0.38;
                if (normalLength > 0.0001)
                {
                    normal /= normalLength;
                    float diffuse = saturate(dot(normal, lightDirection));
                    float backLight = saturate(dot(-normal, lightDirection));
                    float facing = abs(dot(normal, -direction));
                    lighting += diffuse * 0.70 + backLight * 0.16 + pow(1.0 - facing, 2.0) * 0.10;
                }

#endif
#if NUCLEI_RECON_DIAGNOSTIC == 1 || NUCLEI_GRAIN_DIAG == 12
                lighting = 0.54;
#endif
                float sampleDepth = saturate((sampleT - startT) / travel);
#if NUCLEI_SCULPTURAL_STYLE == 6
                // Give near-facing shoulders more definition without changing extinction.
                float depthLight = lerp(1.10, 0.32, sampleDepth * (0.8 + 0.2 * sampleDepth));
                color *= emission * lighting * depthLight;
#else
                color *= emission * lighting * lerp(1.10, 0.38, sampleDepth);
#endif

#ifndef NUCLEI_VOLUME_REFERENCE
                if (FIELD_FANCY > 0.5 && !firstSurfaceFound && normalLength > 0.0001)
                {
                    float probeDistance = voxelSize * 1.75;
                    float densityBefore = saturate(PreviewValue(SampleVolumeAtlasTrilinear(position - direction * probeDistance)) * Style.y);
                    float densityAfter = saturate(PreviewValue(SampleVolumeAtlasTrilinear(position + direction * probeDistance)) * Style.y);
                    float coherentTransition = abs(densityAfter - densityBefore);
                    float surfaceSignal = smoothstep(0.14, 0.48, boundary)
                        * smoothstep(0.055, 0.24, normalizedValue)
                        * smoothstep(0.045, 0.22, coherentTransition);
                    if (surfaceSignal > 0.14)
                    {
                        float3 broadGradient = EstimateBroadVolumeGradient(position) * Style.y;
                        float broadGradientMagnitude = length(broadGradient);
                        surfaceSignal *= smoothstep(0.035, 0.22, broadGradientMagnitude);
                        if (surfaceSignal > 0.14)
                        {
                            firstSurfaceFound = true;
                            firstSurfacePosition = position;
                            firstSurfaceNormal = broadGradient;
                            firstSurfaceColor = Thresholds.z > 0.5 && !IsDynamicColorPreview()
                                ? CustomColor.rgb
                                : PreviewSampleColor(sample, value, max(visual, normalizedValue));
                            firstSurfaceStrength = surfaceSignal;
                            firstSurfaceDepth = sampleDepth;
                        }
                    }
                }
#endif

                if (boundary > 0.12)
                {
                    nextStepScale = 0.72;
                }
                else if (normalizedValue < 0.006 && previousNormalizedValue < 0.006 && gradientMagnitude < 0.006)
                {
                    nextStepScale = 1.35;
                }
            }

            accumulated.rgb += contribution * color;
            accumulated.a += contribution;

            if (version2 && contribution > 0.0)
            {
                representativePositionAccumulator += contribution * position;
                representativeWeight += contribution;
                float normalizedDepth = saturate((sampleT - startT) / travel);
                representativeDepthMoment += contribution * normalizedDepth;
                representativeDepthMoment2 += contribution * normalizedDepth * normalizedDepth;

                float ridgeScore = boundary * normalizedValue;
                if (ridgeScore > ridgePeak)
                {
                    ridgePeak = ridgeScore;
                    ridgeColor = color;
                }
            }

            if (contribution > strongestContribution)
            {
                strongestContribution = contribution;
                strongestPosition = position;
                strongestDepth = saturate((sampleT - startT) / travel);
            }
        }
        else if (version2 && normalizedValue < 0.006 && previousNormalizedValue < 0.006 && gradientMagnitude < 0.006)
        {
            nextStepScale = 1.35;
        }

#if (NUCLEI_GRAIN_FLAGS & 4)
        previousGradient = gradientSample.xyz;
#endif
#endif // Direct surface bypasses volumetric accumulation.
#if NUCLEI_SURFACE > 0
        adjacentSurfaceSample = true;
#endif
#if NUCLEI_SURFACE_EARLY
        // Limit the missing tail to 8% transmittance before adding the surface.
        if (firstSurfaceStrength > 0.78 && accumulated.a >= 0.92)
        {
            surfaceTerminated = true;
            break;
        }
#endif
        previousNormalizedValue = normalizedValue;
        t = sampleT;
    }

#if NUCLEI_SURFACE_EARLY
    if (!surfaceTerminated && accumulated.a < 0.985)
#else
    if (accumulated.a < 0.985)
#endif
    {
        float3 exitPosition = rayOrigin + direction * exitT;
        float4 exitCap = SampleBoundaryCap(exitPosition, direction, voxelSize, 0.60);
        float exitContribution = (1.0 - accumulated.a) * exitCap.a;
        if (exitContribution > 0.0)
        {
            accumulated.rgb += exitContribution * exitCap.rgb;
            accumulated.a += exitContribution;
            representativePositionAccumulator += exitContribution * exitPosition;
            representativeWeight += exitContribution;
            representativeDepthMoment += exitContribution;
            representativeDepthMoment2 += exitContribution;
        }
    }

#ifdef NUCLEI_EXPERIMENT_COUNTS
#if NUCLEI_SURFACE > 0
    return float4((float)ExperimentInteriorSamples, surfaceTerminated ? 1.0 : 0.0,
        firstSurfaceFound ? 1.0 : 0.0, 1.0);
#else
    return float4((float)ExperimentInteriorSamples, 0.0, 0.0, 1.0);
#endif
#endif

    if (accumulated.a <= 0.002)
    {
#ifdef NUCLEI_VOLUME_REFERENCE
        return 0.0;
#else
        clip(-1.0);
#endif
    }

    float3 color = accumulated.rgb / max(accumulated.a, 0.001);
    if (version2)
    {
        float3 representativePosition = representativeWeight > 0.0001
            ? representativePositionAccumulator / representativeWeight
            : strongestPosition;
        representativeDepth = RayPositionToDepth(nearWorld, farWorld, representativePosition, input.Position.xy);
        float weightedDepth = representativeDepthMoment / max(representativeWeight, 0.0001);
        float depthVariance = max(0.0, representativeDepthMoment2 / max(representativeWeight, 0.0001) - weightedDepth * weightedDepth);
#if NUCLEI_RECON_DIAGNOSTIC == 3
        float3 center = VolumeBox.xyz * 0.5;
        float3 forward = normalize(center - rayOrigin);
        float axialDepth = saturate(0.5 + dot(representativePosition-center,forward)/volumeDiagonal);
        return float4(axialDepth,saturate(sqrt(depthVariance)*travel/volumeDiagonal),0.0,
            1.0-pow(1.0-saturate(accumulated.a),1.8));
#endif
        float depthSeparation = lerp(0.92, 1.08, saturate(sqrt(depthVariance) * 3.5));
        float3 lightDirection = normalize(-direction + float3(-0.25, -0.35, 0.45));
        float shadow = CoarseVolumeShadow(representativePosition, lightDirection, voxelSize);
        float ridgeBlend = 0.10 * smoothstep(0.04, 0.32, ridgePeak);
        color = lerp(color, max(color, ridgeColor * 0.82), ridgeBlend);
        color = ToneMapVolumeV2(color * shadow * depthSeparation);
#if NUCLEI_SURFACE > 0 && NUCLEI_SURFACE < 3
        if (firstSurfaceFound)
        {
            float3 surfaceColor = IlluminateExperimentalSurface(firstSurfaceColor,
                firstSurfaceNormal, direction, firstSurfaceDepth);
#if NUCLEI_SURFACE == 1
            color = lerp(color, surfaceColor, 0.35 * firstSurfaceStrength);
#else
            color = lerp(color, surfaceColor, 0.80 * firstSurfaceStrength);
            accumulated.a += (1.0 - accumulated.a) * 0.52 * firstSurfaceStrength;
#endif
        }
#endif
#ifndef NUCLEI_VOLUME_REFERENCE
        if (FIELD_FANCY > 0.5 && firstSurfaceFound)
        {
            float3 surfaceNormal = normalize(firstSurfaceNormal);
            if (dot(surfaceNormal, direction) > 0.0) surfaceNormal = -surfaceNormal;
            float3 surfaceLightDirection = normalize(-direction + float3(-0.32, -0.24, 0.52));
            float diffuse = saturate(dot(surfaceNormal, surfaceLightDirection));
            float rim = pow(1.0 - saturate(dot(surfaceNormal, -direction)), 2.2);
            float skyLight = 0.72 + 0.28 * saturate(surfaceNormal.z * 0.5 + 0.5);
            float surfaceLighting = (0.58 + diffuse * 0.42 + rim * 0.08) * skyLight;
            float3 surfaceColor = ToneMapVolumeV2(firstSurfaceColor * surfaceLighting * 1.10);
            float surfaceBlend = saturate(0.10 + firstSurfaceStrength * 0.24)
                * lerp(1.0, 0.72, firstSurfaceDepth);
            color = lerp(color, surfaceColor, surfaceBlend);
            accumulated.a = saturate(accumulated.a + (1.0 - accumulated.a) * surfaceBlend * 0.16);
        }
#endif
    }
    else
    {
        color = ShadeVolume(color, strongestPosition, direction, strongestDepth);
    }
    if (Thresholds.z < 0.5 && Thresholds.w > 6.5 && Thresholds.w < 7.5)
    {
        // Match the visible brightness of the default slime trail reference.
        accumulated.a = 1.0 - pow(saturate(1.0 - accumulated.a), 1.8);
    }
#if NUCLEI_SURFACE_DEPTH_PROBE
    clip(-1.0); // Store only actual H3 hits in the depth witness.
#endif
    return float4(color, accumulated.a);
}

#ifndef NUCLEI_VOLUME_REFERENCE
float4 PSMain(VSOutput input) : SV_Target
{
    float4 current;
    if (FIELD_VOLUME_MODE > 0.5)
    {
        float representativeDepth;
        current = RenderVolume(input, representativeDepth);
    }
    else
    {
        current = RenderPlane(input);
    }

    if (FIELD_FANCY > 0.5 && UnusedTransform.z > 0.5)
    {
        float4 previous = HistoryTexture.Load(int3((int2)input.Position.xy, 0));
        float blendWeight = 1.0 / min(UnusedTransform.z + 1.0, 24.0);
        return lerp(previous, current, blendWeight);
    }
    return current;
}

float4 PSComposite(VSOutput input) : SV_Target
{
    return HistoryTexture.Load(int3((int2)input.Position.xy, 0));
}
#endif

#ifdef NUCLEI_VOLUME_REFERENCE
float4 PSReference(VSOutput input) : SV_Target
{
    // One deterministic ray per raster pixel. The probe resolves a larger
    // diagnostic raster in linear premultiplied RGBA for subpixel sampling.
    input.Position.xy += float2(ScreenToUv0.w, ScreenToUv1.w);
    float representativeDepth;
    uint4 contributingSamples;
    float4 color = RenderVolume(input, representativeDepth, contributingSamples, UnusedTransform.w);
    if (ScreenToUv2.w > 0.5) return (float4)contributingSamples;
    return float4(color.rgb * color.a, color.a);
}
#endif

// Kept in separate entry points: PSMain and its original constants are unchanged.
cbuffer NewRendererConstants : register(b1)
{
    float4 FullRasterViewport;
    float4 ReducedRayMapping;
#ifdef EXP13_DEPTH_BUFFER
    float4 VolumeDepthAxis;
#endif
#ifdef NUCLEI_VOLUME_ADAPTIVE
    row_major float4x4 AdaptiveWorldToScreen;
    float4 AdaptiveSettings;
#endif
};

#ifdef NUCLEI_VOLUME_ADAPTIVE
Texture2D<uint> AdaptiveTileTexture : register(t6);
RWTexture2D<uint> AdaptiveTileOutput : register(u0);
static const int TileSize = 16;

uint BrickDetailReasons(int3 brick, int3 grid)
{
    uint reasons = 0u;
    [unroll]
    for (int axis = 0; axis < 3; axis++)
    {
        int3 offset = int3(axis == 0, axis == 1, axis == 2);
        int3 low = brick - offset;
        int3 high = brick + offset;
        if (any(low < 0) || any(high >= grid)
            || OccupancyTexture.Load(int3(CellBrickAtlasPixel(clamp(low, 0, grid - 1), grid), 0)) == 0.0
            || OccupancyTexture.Load(int3(CellBrickAtlasPixel(clamp(high, 0, grid - 1), grid), 0)) == 0.0)
            reasons |= 2u;
    }

    int3 first = brick * CellBrickSize;
    int3 last = min(first + CellBrickSize, (int3)VolumeGrid.xyz - 1);
    float4 lowValue = LoadVolumeAtlasVoxel(first.x, first.y, first.z);
    float4 highValue = lowValue;
    [loop]
    for (int z = first.z; z <= last.z; z++)
    {
        [loop]
        for (int y = first.y; y <= last.y; y++)
        {
            [loop]
            for (int x = first.x; x <= last.x; x++)
            {
                float4 value = LoadVolumeAtlasVoxel(x, y, z);
                lowValue = min(lowValue, value);
                highValue = max(highValue, value);
            }
        }
    }
    bool4 variable = lowValue < highValue;
    if (any((variable && lowValue <= Thresholds.x && highValue >= Thresholds.x)
         || (variable && lowValue <= Thresholds.y && highValue >= Thresholds.y)))
        reasons |= 4u;
    if (any(highValue - lowValue > AdaptiveSettings.z)) reasons |= 8u;
    return reasons;
}

[numthreads(4, 4, 4)]
void CSProjectTiles(uint3 id : SV_DispatchThreadID)
{
    int3 grid = CellBrickGrid();
    int3 brick = (int3)id;
    if (any(brick >= grid) || OccupancyTexture.Load(int3(CellBrickAtlasPixel(brick, grid), 0)) == 0.0) return;
    uint reasons = AdaptiveSettings.w > 0.5 ? 1u : BrickDetailReasons(brick, grid);
    if (reasons == 0u) return;

    float3 lastIndex = VolumeGrid.xyz - 1.0;
    float3 indexToWorld = VolumeBox.xyz / max(lastIndex, 1.0);
    float3 minimum = max(0, brick * CellBrickSize - 1) * indexToWorld;
    float3 maximum = min(lastIndex, (brick + 1) * CellBrickSize + 1) * indexToWorld;
    float2 low = 3.402823e+38;
    float2 high = -3.402823e+38;
    bool nearCrossing = false;
    [unroll]
    for (uint corner = 0; corner < 8; corner++)
    {
        float3 position = lerp(minimum, maximum, float3(corner & 1u, (corner >> 1u) & 1u, (corner >> 2u) & 1u));
        float4 screen = mul(AdaptiveWorldToScreen, float4(position, 1.0));
        if (screen.w <= 0.000001 || screen.z < 0.0)
            nearCrossing = true;
        else
        {
            float2 pixel = screen.xy / screen.w;
            low = min(low, pixel);
            high = max(high, pixel);
        }
    }
    int2 tiles = (int2)ceil(FullRasterViewport.zw / TileSize);
    int2 begin = 0, end = tiles - 1;
    if (nearCrossing)
    {
        reasons |= 16u;
    }
    else
    {
        // The extra pixel covers the screen reconstruction footprint.
        float2 localLow = low - FullRasterViewport.xy - 1.0;
        float2 localHigh = high - FullRasterViewport.xy + 1.0;
        if (any(localHigh < 0.0) || any(localLow >= FullRasterViewport.zw)) return;
        begin = (int2)floor(clamp(localLow, 0.0, FullRasterViewport.zw) / TileSize);
        end = min((int2)floor(clamp(localHigh, 0.0, FullRasterViewport.zw) / TileSize), tiles - 1);
    }
    [loop]
    for (int y = begin.y; y <= end.y; y++)
    {
        [loop]
        for (int x = begin.x; x <= end.x; x++)
        {
            InterlockedOr(AdaptiveTileOutput[int2(x, y)], reasons);
        }
    }
}

float4 PSAdaptiveRay(VSOutput input) : SV_Target
{
    input.Position.xy = FullRasterViewport.xy + input.Position.xy * ReducedRayMapping.xy;
    float representativeDepth;
    uint4 contributingSamples;
    float4 color = RenderVolume(input, representativeDepth, contributingSamples, 0.0);
    return float4(color.rgb * color.a, color.a);
}

float4 PSAdaptiveComposite(VSOutput input) : SV_Target
{
    float2 local = input.Position.xy - FullRasterViewport.xy;
    int2 tile = (int2)floor(local / TileSize);
    if (AdaptiveTileTexture.Load(int3(tile, 0)) == 0u)
        return HistoryTexture.SampleLevel(AtlasSampler, local * ReducedRayMapping.zw, 0);

    float2 center = input.Position.xy;
    uint grid = (uint)AdaptiveSettings.x;
    float4 result = 0.0;
    [loop]
    for (uint index = 0; index < grid * grid; index++)
    {
        input.Position.xy = center + (float2(index % grid, index / grid) + 0.5) / grid - 0.5;
        float representativeDepth;
        uint4 contributingSamples;
        float4 color = RenderVolume(input, representativeDepth, contributingSamples, AdaptiveSettings.y);
        result += float4(color.rgb * color.a, color.a);
    }
    return result / (grid * grid);
}
#endif

#ifndef NUCLEI_VOLUME_REFERENCE
float4 PSNewRenderer(VSOutput input) : SV_Target
{
    input.Position.xy = FullRasterViewport.xy + input.Position.xy * ReducedRayMapping.xy;
    float representativeDepth;
    float4 color = RenderVolume(input, representativeDepth);
#if defined(NUCLEI_EXPERIMENT_COUNTS) || NUCLEI_SURFACE_DEPTH_PROBE
    return color;
#else
    return float4(color.rgb * color.a, color.a);
#endif
}

#if NUCLEI_RECONSTRUCTION >= 2
float4 ExperimentCubicWeights(float t, bool spline)
{
    float t2 = t*t;
    float t3 = t2*t;
    if (spline)
    {
        float a = 1.0-t;
        return float4(a*a*a, 4.0-6.0*t2+3.0*t3,
            1.0+3.0*t+3.0*t2-3.0*t3, t3) / 6.0;
    }
    return float4(-0.5*t+t2-0.5*t3, 1.0-2.5*t2+1.5*t3,
        0.5*t+2.0*t2-1.5*t3, -0.5*t2+0.5*t3);
}

float4 ExperimentLoad(int2 ij, int2 size)
{
    return HistoryTexture.Load(int3(clamp(ij, int2(0,0), size-1),0));
}

float4 ExperimentCubic(float2 basePixel,float2 fraction,float2 size,bool spline)
{
    float4 wx = ExperimentCubicWeights(fraction.x, spline);
    float4 wy = ExperimentCubicWeights(fraction.y, spline);
    if (spline)
    {
        float2 sx = float2(wx.x+wx.y,wx.z+wx.w);
        float2 sy = float2(wy.x+wy.y,wy.z+wy.w);
        float2 x = (basePixel.x + float2(-1.0+wx.y/sx.x,1.0+wx.w/sx.y)+0.5)/size.x;
        float2 y = (basePixel.y + float2(-1.0+wy.y/sy.x,1.0+wy.w/sy.y)+0.5)/size.y;
        return HistoryTexture.SampleLevel(AtlasSampler,float2(x.x,y.x),0)*sx.x*sy.x+
            HistoryTexture.SampleLevel(AtlasSampler,float2(x.y,y.x),0)*sx.y*sy.x+
            HistoryTexture.SampleLevel(AtlasSampler,float2(x.x,y.y),0)*sx.x*sy.y+
            HistoryTexture.SampleLevel(AtlasSampler,float2(x.y,y.y),0)*sx.y*sy.y;
    }
    float3 sx = float3(wx.x,wx.y+wx.z,wx.w);
    float3 sy = float3(wy.x,wy.y+wy.z,wy.w);
    float3 x = (basePixel.x + float3(-1.0,wx.z/sx.y,2.0)+0.5)/size.x;
    float3 y = (basePixel.y + float3(-1.0,wy.z/sy.y,2.0)+0.5)/size.y;
    float4 result=0;
    [unroll] for (int j=0;j<3;j++)
        [unroll] for (int i=0;i<3;i++)
            result += HistoryTexture.SampleLevel(AtlasSampler,float2(x[i],y[j]),0)*sx[i]*sy[j];
    return result;
}

float4 ExperimentWeights(float2 f)
{
    return float4((1-f.x)*(1-f.y), f.x*(1-f.y), (1-f.x)*f.y, f.x*f.y);
}

float4 ExperimentBlend(float4 w, float4 a,float4 b,float4 c,float4 d)
{
    return w.x*a+w.y*b+w.z*c+w.w*d;
}

float ExperimentY(float3 c)
{
    return dot(c,float3(0.2126,0.7152,0.0722));
}

#if NUCLEI_RECONSTRUCTION == 8
Texture2D<float4> ExperimentDepthGuide : register(t7);
#endif

float4 ExperimentReconstruct(float2 uv)
{
    uint w, h;
    HistoryTexture.GetDimensions(w,h);
    int2 size = int2(w,h);
    float2 g=uv*float2(size)-0.5;
    int2 p=int2(floor(g));
    float2 f=frac(g);
#if NUCLEI_RECONSTRUCTION == 9
    return ExperimentLoad(int2(floor(g+0.5)),size);
#elif NUCLEI_RECONSTRUCTION == 2
    return ExperimentCubic(float2(p),f,float2(size),true);
#else
#if NUCLEI_RECONSTRUCTION == 10 || NUCLEI_RECONSTRUCTION == 11
    float4 base=HistoryTexture.SampleLevel(AtlasSampler,uv,0);
    [branch] if (base.a == 0.0) return 0.0;
#endif
    float4 a=ExperimentLoad(p,size);
    float4 b=ExperimentLoad(p+int2(1,0),size);
    float4 c=ExperimentLoad(p+int2(0,1),size);
    float4 d=ExperimentLoad(p+int2(1,1),size);
    float4 lo=min(min(a,b),min(c,d));
    float4 hi=max(max(a,b),max(c,d));
    float4 wb=ExperimentWeights(f);
    // Keep hardware bilinear as the exact alpha and color reference.
#if NUCLEI_RECONSTRUCTION != 10 && NUCLEI_RECONSTRUCTION != 11
    float4 base=HistoryTexture.SampleLevel(AtlasSampler,uv,0);
#endif
#if NUCLEI_RECONSTRUCTION == 3
    float4 r=clamp(ExperimentCubic(float2(p),f,float2(size),false),lo,hi);
#elif NUCLEI_RECONSTRUCTION == 4
    float2 dv=float2(abs((b.a+d.a)-(a.a+c.a)),abs((c.a+d.a)-(a.a+b.a)));
    float2 u=lerp(f,f*f*(3-2*f),0.72*saturate(dv*0.8));
    float4 r=ExperimentBlend(ExperimentWeights(u),a,b,c,d);
#elif NUCLEI_RECONSTRUCTION == 5 || NUCLEI_RECONSTRUCTION == 11
#if NUCLEI_RECONSTRUCTION == 11
    // At low alpha the gain is exactly one, but the footprint clamp still applies.
    [branch] if (base.a <= 0.14)
    {
        float alpha = saturate(base.a);
        return float4(clamp(clamp(base.rgb,lo.rgb,hi.rgb),0.0,alpha),alpha);
    }
#endif
    float2 q=1.0/float2(size);
    float4 mean=(HistoryTexture.SampleLevel(AtlasSampler,uv+float2(q.x,0),0)
       +HistoryTexture.SampleLevel(AtlasSampler,uv-float2(q.x,0),0)
       +HistoryTexture.SampleLevel(AtlasSampler,uv+float2(0,q.y),0)
       +HistoryTexture.SampleLevel(AtlasSampler,uv-float2(0,q.y),0))*0.25;
    float detail=ExperimentY(base.rgb-mean.rgb);
    float contrast=ExperimentY(hi.rgb-lo.rgb);
    float k=0.36*smoothstep(0.14,0.46,base.a)*saturate(1.0-contrast*1.25);
    float gain=1.0+k*detail/max(ExperimentY(base.rgb),0.025);
    float4 r=float4(clamp(base.rgb*gain,lo.rgb,hi.rgb),base.a);
#else
    float4 alpha=float4(a.a,b.a,c.a,d.a);
    float4 weights=wb*(0.46+0.54*alpha);
#if NUCLEI_RECONSTRUCTION >= 7
    float4 y=float4(ExperimentY(a.rgb),ExperimentY(b.rgb),ExperimentY(c.rgb),ExperimentY(d.rgb));
    float2 grad=float2(abs((y.y+y.w)-(y.x+y.z)),abs((y.z+y.w)-(y.x+y.y)));
    float2 u=lerp(f,f*f*(3.0-2.0*f),0.55*saturate(grad*5.0)*smoothstep(0.13,0.50,base.a));
    weights=ExperimentWeights(u)*(0.66+0.34*alpha);
#endif
#if NUCLEI_RECONSTRUCTION == 8
    float4 da=ExperimentDepthGuide.Load(int3(clamp(p,int2(0,0),size-1),0));
    float4 db=ExperimentDepthGuide.Load(int3(clamp(p+int2(1,0),int2(0,0),size-1),0));
    float4 dc=ExperimentDepthGuide.Load(int3(clamp(p+int2(0,1),int2(0,0),size-1),0));
    float4 dd=ExperimentDepthGuide.Load(int3(clamp(p+int2(1,1),int2(0,0),size-1),0));
    float4 alphaGuide=max(float4(da.a,db.a,dc.a,dd.a),0.001);
    float4 depth=float4(da.r,db.r,dc.r,dd.r)/alphaGuide;
    float4 spread=float4(da.g,db.g,dc.g,dd.g)/alphaGuide;
    float4 anchorWeights=wb*alpha;
    float strongest=max(max(anchorWeights.x,anchorWeights.y),max(anchorWeights.z,anchorWeights.w));
    float anchor=anchorWeights.x==strongest?depth.x:(anchorWeights.y==strongest?depth.y:
        (anchorWeights.z==strongest?depth.z:depth.w));
    float4 gate=1.0/(1.0+abs(depth-anchor)*18.0);
    float4 confidence=saturate(1.0-spread*7.0)*saturate(alpha*5.0);
    weights*=lerp(1.0,gate,confidence*smoothstep(0.13,0.5,base.a));
#endif
    float4 rgb=ExperimentBlend(weights,a,b,c,d);
    float4 r=float4(rgb.rgb*(base.a/max(rgb.a,0.00001)),base.a);
    r.rgb=clamp(r.rgb,lo.rgb,hi.rgb);
#endif
    // Preserve valid premultiplied samples and common alpha constraints.
    r.a=saturate(r.a);
    r.rgb=clamp(r.rgb,0.0,r.a);
    return r;
#endif
}
#endif

struct DepthProbeOutput
{
    float4 Color : SV_Target;
    float Depth : SV_Depth;
};

DepthProbeOutput PSExperiment8Depth(VSOutput input)
{
    float2 uv = (input.Position.xy - FullRasterViewport.xy) * ReducedRayMapping.zw;
    uint w, h;
    HistoryTexture.GetDimensions(w, h);
    int2 pixel = clamp((int2)(uv * float2(w,h)), 0, int2(w,h)-1);
    float4 hit = HistoryTexture.Load(int3(pixel,0));
    clip(max(hit.r,max(hit.g,hit.b)) - 0.001);
    DepthProbeOutput result;
    result.Color = float4(hit.rgb, 1.0);
    result.Depth = hit.a;
    return result;
}

float4 PSNewComposite(VSOutput input) : SV_Target
{
    float2 uv = (input.Position.xy - FullRasterViewport.xy) * ReducedRayMapping.zw;
#if NUCLEI_RECONSTRUCTION >= 2
    return ExperimentReconstruct(uv);
#else
    return HistoryTexture.SampleLevel(AtlasSampler, uv, 0);
#endif
}
#endif
