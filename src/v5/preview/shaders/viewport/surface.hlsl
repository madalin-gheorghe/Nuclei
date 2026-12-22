#ifndef EXP9_STEP
#define EXP9_STEP 0.76
#define EXP9_REFINE 3
#define EXP9_NORMAL 2
#define EXP9_FIELD 0
#define EXP9_AO 0
#define EXP9_DIRECTIONS 8
#define EXP9_STEPS 4
#define EXP9_GOLD 0
#define EXP9_CLAY 1
#endif

Texture2D<float> ContactTexture : register(t8);

// The existing offscreen RGBA16F target becomes a geometry buffer in these modes.
// XY is an octahedral world normal, Z is linear distance along the camera ray,
// W is zero for a miss and 1 + directional field visibility for a hit.
float2 EncodeSurfaceNormal(float3 n)
{
    n /= abs(n.x) + abs(n.y) + abs(n.z);
    return n.z >= 0 ? n.xy : (1 - abs(n.yx)) * (step(0.0, n.xy) * 2 - 1);
}

float3 DecodeSurfaceNormal(float2 e)
{
    float3 n = float3(e, 1 - abs(e.x) - abs(e.y));
    n.xy -= (step(0.0, e) * 2 - 1) * saturate(-n.z);
    return normalize(n);
}

float3 SurfaceVoxel()
{
    return VolumeBox.xyz / max(VolumeGrid.xyz - 1, 1);
}

float WallDistance(float3 p)
{
    float3 d = min(p,VolumeBox.xyz-p) / SurfaceVoxel();
    return min(d.x,min(d.y,d.z));
}

float IsoDensity(float3 p)
{
    float density=PreviewValue(SampleVolumeAtlasTrilinear(p))*Style.y;
    float wall=saturate(WallDistance(p)*.78);
    return density*wall*wall*(3-2*wall);
}

// A 4-voxel atlas brick is a bound only inside its sampled core.
// A one-voxel interpolation seam must be sampled or bounded by its neighbor.
float CoreAdvance(float3 p,float3 direction)
{
    float3 cell=p/SurfaceVoxel();
    float3 brick=floor(cell*.25)*4;
    float3 f=cell-brick;
    if(any(f>2.98)) return 0;
    float3 goal=brick+step(0,direction)*2.98;
    float3 v=direction/SurfaceVoxel();
    float3 distance=(goal-cell)/((2*step(0,v)-1)*max(abs(v),.00001));
    distance=lerp(1e8,distance,step(.00001,abs(v)));
    return min(distance.x,min(distance.y,distance.z));
}

float ExactCoreMaximum(float3 p)
{
    if(UnusedTransform.x<.5) return 1;
    int3 grid=(int3(VolumeGrid.xyz)+3)/4;
    int3 cell=clamp((int3)floor(p/SurfaceVoxel()*.25),0,grid-1);
    int columns=max(1,(int)VolumeGrid.w);
    return OccupancyTexture.Load(int3((cell.z%columns)*grid.x+cell.x,(cell.z/columns)*grid.y+cell.y,0));
}
float SurfaceStepPastBrick(float3 p, float3 direction)
{
    float3 brickSize = 4*VolumeBox.xyz/max(VolumeGrid.xyz,1);
    float3 cell = floor(p / brickSize);
    float3 next = (cell + step(0, direction)) * brickSize;
    float3 signs = step(0, direction) * 2 - 1;
    float3 delta = (next - p) / (signs * max(abs(direction), 0.00001));
    delta = lerp(1e8, delta, step(0.00001, abs(direction)));
    return min(delta.x, min(delta.y, delta.z));
}

float3 StableSurfaceNormal(float3 p, float3 ray)
{
    float3 g = SampleGradientAtlasTrilinear(p).xyz;
    bool atWall = WallDistance(p) < 1.8;
#if EXP9_NORMAL == 2
    {
#else
    if (atWall)
    {
#endif
    float3 spacing = SurfaceVoxel() * 0.86;
    float3 finite = float3(
        IsoDensity(p + float3(spacing.x,0,0)) - IsoDensity(p - float3(spacing.x,0,0)),
        IsoDensity(p + float3(0,spacing.y,0)) - IsoDensity(p - float3(0,spacing.y,0)),
        IsoDensity(p + float3(0,0,spacing.z)) - IsoDensity(p - float3(0,0,spacing.z)));
    if (dot(finite,finite) > 0.000001)
    {
        if (atWall) g=finite;
        else if (dot(g,finite)>0) g=lerp(normalize(g),normalize(finite),0.46);
    }
    }
#if EXP9_NORMAL == 1
    else
    {
    float3 side = abs(ray.z) < 0.90 ? normalize(cross(ray,float3(0,0,1))) : normalize(cross(ray,float3(0,1,0)));
    float3 offset = side * SurfaceVoxel() * 0.55;
    g = 2*g + SampleGradientAtlasTrilinear(p+offset).xyz + SampleGradientAtlasTrilinear(p-offset).xyz;
    }
#endif
    float3 n = dot(g,g) > 0.000001 ? -normalize(g) : -ray;
    return normalize(n - ray * max(0.0, dot(n,ray)+0.04));
}

float DirectionalFieldVisibility(float3 p, float3 n, float voxel)
{
#if EXP9_FIELD
    // Trace short, contiguous segments toward a broad key and sky. This can
    // see surfaces off-screen and behind the primary depth buffer.
    const float3 key = float3(-0.49,-0.45,0.747);
    float3 u = normalize(cross(key,float3(0,0,1)));
    float3 v = cross(key,u);
    float shadow = 0;
    [unroll] for (int i=0; i<EXP9_FIELD; ++i)
    {
        float2 offset = float2((i&1) ? 0.42 : -0.42, (i&2) ? 0.35 : -0.35);
        if (EXP9_FIELD == 1) offset = 0;
        float3 direction = normalize(key + offset.x*u + offset.y*v);
        float hit = 0;
        float t = 1.35;
        [loop] for (int j=0; j<10 && t < 17; ++j)
        {
            float3 q = p + n * (0.82 * voxel) + direction * (t * voxel);
            if (any(q < 0) || any(q > VolumeBox.xyz)) break;
            if (SampleOccupancy(q) * Style.y < 0.018)
            {
                t += max(1.05, SurfaceStepPastBrick(q,direction)/voxel+0.02);
                continue;
            }
            hit = max(hit, smoothstep(0.16,0.43,IsoDensity(q)) * (1.0 - 0.024*t));
            if (hit > 0.81) break;
            t += 1.22;
        }
        shadow += hit;
    }
    return 1 - shadow / EXP9_FIELD;
#else
    return 1;
#endif
}

void Experiment9Ray(float2 pixel,out float3 origin,out float3 ray)
{
    float3 a=ScreenToWorldPoint(pixel,0);
    float3 b=ScreenToWorldPoint(pixel,1);
    if (Unused2.w>.5) { origin=Unused2.xyz; ray=normalize(b-origin); }
    else { ray=normalize(b-a); origin=a-ray*(length(VolumeBox.xyz)+1); }
}

#if EXP9_PACKED_H3
float4 PackExistingH3(float3 p,float3 g,float2 pixel)
{
    float3 origin,ray;
    Experiment9Ray(pixel,origin,ray);
    return float4(EncodeSurfaceNormal(-normalize(g)),dot(p-origin,ray),2);
}

float4 Experiment9PackedH3(VSOutput input) : SV_Target
{
    input.Position.xy=FullRasterViewport.xy+input.Position.xy*ReducedRayMapping.xy;
    float depth;
    return RenderVolume(input,depth);
}
#endif

float4 Experiment9Surface(VSOutput input) : SV_Target
{
    float2 pixel = FullRasterViewport.xy + input.Position.xy * ReducedRayMapping.xy;
    float3 origin,ray;
    Experiment9Ray(pixel,origin,ray);
    float enter, leave;
    if (!IntersectVolumeBox(origin,ray,enter,leave)) return 0;
    float3 spacing = SurfaceVoxel();
    float voxel = min(spacing.x,min(spacing.y,spacing.z));
    float t = max(0.0,enter) + voxel * 0.001;
    float3 p = origin + t*ray;
    float old = IsoDensity(p);
    bool known=true;
    int remaining=EXP9_BUDGET;
    [loop] for (int i=0; i<260 && remaining>0 && t < leave-.0001; ++i)
    {
        p = origin + ray*t;
#if EXP9_SEAMS
        float brickMax=ExactCoreMaximum(p)*Style.y;
#else
        float brickMax=SampleOccupancy(p)*Style.y;
#endif
        if (old < 0.27 && brickMax < 0.235)
        {
            float advance=CoreAdvance(p,ray);
            if (advance > voxel*.52)
            {
                t=min(leave,t+advance);
#if EXP9_SEAMS
                old=IsoDensity(origin+ray*t);
                known=true;
#else
                known=false;
                old=0;
#endif
                continue;
            }
        }
        float stride = (old > .16 && known) ? .78 : 1.15;
        float stepLength = max(EXP9_STEP*voxel*stride, (leave-t)/remaining);
        float next = min(t + stepLength,leave);
        float density = IsoDensity(origin+ray*next);
        remaining--;
        if (!known && density >= .28) old=IsoDensity(p);
        if (!known && old>=.28 && density>=.28)
        {
            // Recover only a true descending segment to the last certified empty brick.
            float lower=max(t-voxel*.76,max(0,enter));
            old=IsoDensity(origin+ray*lower);
            if(old<.28) t=lower;
        }
        if (old < .28 && density >= .28)
        {
            float lo=t, hi=next, vlo=old, vhi=density;
            [unroll] for(int j=0;j<EXP9_REFINE;++j)
            {
                float middle=lerp(lo,hi,clamp((.28-vlo)/max(vhi-vlo,.00001),.18,.82));
                float a=IsoDensity(origin+ray*middle);
                if (a < .28) { lo=middle; vlo=a; }
                else { hi=middle; vhi=a; }
            }
            float hit=lerp(lo,hi,saturate((.28-vlo)/max(vhi-vlo,.00001)));
            p=origin+ray*hit;
            float4 gradient=SampleGradientAtlasTrilinear(p);
#if EXP9_SEAMS
            float3 n=StableSurfaceNormal(p,ray);
            // The test follows the local inward gradient. At grazing views a
            // forward ray probe can exit a real branch and create false gaps.
            if (IsoDensity(p-n*.76*voxel) > .301 || WallDistance(p) < 1.60)
                return float4(EncodeSurfaceNormal(n),hit,1+DirectionalFieldVisibility(p,n,voxel));
#else
            if ((density > .315 || IsoDensity(p+ray*.68*voxel) > .312) &&
                (gradient.a*Style.y > .012 || WallDistance(p) < 1.65))
            {
                float3 n=StableSurfaceNormal(p,ray);
                return float4(EncodeSurfaceNormal(n),hit,1+DirectionalFieldVisibility(p,n,voxel));
            }
#endif
        }
        t=next;
        old=density;
        known=true;
    }
    return 0;
}

float3 PositionFromHit(float2 gPixel, float distance)
{
    float2 at = FullRasterViewport.xy + (gPixel+0.5)*ReducedRayMapping.xy;
    float3 origin,ray;
    Experiment9Ray(at,origin,ray);
    return origin+ray*distance;
}

static const float2 AODirections[8] = {
    float2(1,0), float2(.707107,.707107),float2(0,1),float2(-.707107,.707107),
    float2(-1,0),float2(-.707107,-.707107),float2(0,-1),float2(.707107,-.707107)
};

float Experiment9Contact(VSOutput input) : SV_Target
{
    uint w, h;
    HistoryTexture.GetDimensions(w,h);
    int2 size = int2(w,h);
    float2 outputSize = ceil(float2(size)/EXP9_AO);
    int2 center = min(int2(input.Position.xy*size/outputSize),size-1);
    float4 hit=HistoryTexture.Load(int3(center,0));
    if (hit.w < .5) return 1;
    float3 p=PositionFromHit(center,hit.z);
    float3 n=DecodeSurfaceNormal(hit.xy);
    float voxel=min(SurfaceVoxel().x,min(SurfaceVoxel().y,SurfaceVoxel().z));
    float pixelWorld=max(.035,length(PositionFromHit(center+int2(2,0),hit.z)-p)*.5);
#if EXP10_SCALE
    const float range=EXP10_SCALE==1 ? 6 : EXP10_SCALE==2 ? 24 : EXP10_SCALE==3 ? 88 : 88;
    float radius=clamp(range*voxel/pixelWorld,4,180);
#else
    float radius=clamp(23.0*voxel/pixelWorld,5,104);
#endif
    float occlusion=0;
    [unroll] for(int i=0;i<EXP9_DIRECTIONS;++i)
    {
        float2 direction=AODirections[i*8/EXP9_DIRECTIONS];
        float farHorizon=0, nearHorizon=0;
        [unroll] for(int j=1;j<=EXP9_STEPS;++j)
        {
            float f=(float)j/EXP9_STEPS;
            int2 at=center+(int2)round(direction*(1.1+radius*f*f*.86));
            if (any(at<0) || any(at>=size)) continue;
            float4 sampleHit=HistoryTexture.Load(int3(at,0));
            if (sampleHit.w<.5) continue;
            float3 d=PositionFromHit(at,sampleHit.z)-p;
            float ds=length(d)/voxel;
            float angle=saturate((dot(n,d)/max(length(d),.001)-.14)*1.25);
#if EXP10_SCALE
            float influence=smoothstep(.40,1.50,ds)*(1-smoothstep(range*.58,range,ds));
#if EXP10_SCALE == 3
            influence*=smoothstep(15,35,ds);
#endif
#else
            float influence=smoothstep(.35,1.30,ds)*(1-smoothstep(12,24,ds));
#endif
            farHorizon=max(farHorizon,angle*influence);
            nearHorizon=max(nearHorizon,angle*influence*(1-smoothstep(3,10,ds)));
        }
        occlusion += 0.62*farHorizon+0.38*nearHorizon;
    }
    float contact=clamp(1-2.68*occlusion/EXP9_DIRECTIONS,.23,1);
#if EXP11_PROJECTED
    // A second screen footprint observes the surrounding branch assembly.
    // Nearby coplanar surface, silhouette pixels and distant background cannot occlude.
    float broad=0;
    [unroll] for(int axis=0;axis<6;++axis)
    {
        float2 heading=AODirections[(axis+axis/3)%8];
        float horizon=0;
        [unroll] for(int tap=1;tap<=3;++tap)
        {
            float radiusScreen=(.024+.044*tap)*min(size.x,size.y);
            int2 at=center+(int2)round(heading*radiusScreen);
            if(any(at<0)||any(at>=size)) continue;
            float4 sampleHit=HistoryTexture.Load(int3(at,0));
            if(sampleHit.w<.5) continue;
            float3 d=PositionFromHit(at,sampleHit.z)-p;
            float voxels=length(d)/voxel;
            float directions=saturate((dot(n,d)/max(length(d),.01)-.09)*1.22);
            float differentBranch=smoothstep(2.0,12.0,voxels)*(1-smoothstep(90.0,170.0,voxels));
#if EXP12_ART
            float keyVisibility=saturate(.52+.70*dot(d/max(length(d),.01),float3(-.44,-.40,.80)));
            directions*=lerp(.42,1.34,keyVisibility);
#endif
            horizon=max(horizon,directions*differentBranch);
        }
        broad+=horizon;
    }
    contact*=1-.77*saturate(broad*(.57));
#endif
    return max(.10,contact);
}

float FilterSurfaceContact(int2 pixel,float4 center,int2 size)
{
#if EXP9_AO
    float2 uv=(pixel+.5)/size;
    uint w,h;
    ContactTexture.GetDimensions(w,h);
    int2 aoSize=int2(w,h);
    float2 src=uv*aoSize-.5;
    float result=0, weightSum=0;
#if EXP12_ART
    [unroll] for(int y=0;y<=1;++y)
    [unroll] for(int x=0;x<=1;++x)
    {
        int2 t=clamp((int2)floor(src)+int2(x,y),0,aoSize-1);
#else
    [unroll] for(int y=-1;y<=1;++y)
    [unroll] for(int x=-1;x<=1;++x)
    {
        int2 t=clamp((int2)round(src)+int2(x,y),0,aoSize-1);
#endif
        int2 original=min((int2)((t+.5)*size/aoSize),size-1);
        float4 other=HistoryTexture.Load(int3(original,0));
        float value=ContactTexture.Load(int3(t,0));
        float delta=abs(center.z-other.z)/max(.2,SurfaceVoxel().x);
        float spatial=max(0.05, 1.8-length(t-src));
        float wgt=other.w>.5 ? spatial * exp2(-0.65*delta) : 0;
        result+=value*wgt;
        weightSum+=wgt;
    }
    return weightSum>0.001 ? result/weightSum : 1;
#else
    return 1;
#endif
}

#if EXP10_MODE
Texture3D<float4> LightingVolume : register(t9);
float3 Experiment10Material(float3 n,float3 view,float occlusion,float4 visibility,float height);
float3 Experiment11Material(float3 n,float3 view,float occlusion,float4 visibility,float height);
#if EXP14_SHELTER
float3 Experiment12Material(float3 n,float3 view,float ao,float sheltered);
#else
float3 Experiment12Material(float3 n,float3 view,float ao);
#endif
float Experiment10Floor(float3 origin,float3 direction);
#endif

float3 ShadeSurface(float3 n,float3 view,float occlusion,float shadow)
{
    float3 key=normalize(float3(-.50,-.46,.74));
    float3 fill=normalize(float3(.65,.72,.26));
    float sky=.5+.5*n.z;
    float keyDiffuse=smoothstep(-.30,.98,dot(n,key));
    float fillDiffuse=.5+.5*dot(n,fill);
    float sheen=pow(saturate(dot(n,normalize(key+view))),8.5);
#if EXP9_CLAY
    float ambient=(.23+.32*sky)*lerp(.23,1,occlusion);
    float direct=.43*keyDiffuse*lerp(.42,1,shadow) + .10*fillDiffuse;
    float brightness=1-exp(-2.10*(ambient+direct+.040*sheen));
#if EXP9_GOLD
    float3 gold=float3(1,.70,.285);
    float3 neutral=float3(1,.90,.70);
    return gold*brightness*.93 + neutral*(.115*sheen*shadow);
#else
    return brightness.xxx*.985;
#endif
#else
    float tone=1-exp(-2.1*(.24+.19*sky+.44*keyDiffuse+.035*sheen));
    return tone.xxx;
#endif
}

float StudioGround(float3 origin,float3 direction)
{
#if EXP9_GROUND
    if(direction.z>=-.03) return 0;
    float voxel=SurfaceVoxel().z;
    float distance=(-.75*voxel-origin.z)/direction.z;
    if(distance<=0) return 0;
    float3 p=origin+distance*direction;
    float2 outer=max(max(-p.xy,p.xy-VolumeBox.xy),0);
    if(any(outer>22*voxel)) return 0;
    const float levels[7]={1.15,2.35,4.1,7.0,12.0,20.0,32.0};
    float total=0;
    [unroll] for(int i=0;i<5;++i)
    {
        float2 spread=i==4 ? float2(0,0) : .59*AODirections[1+2*(i&3)];
        float shadow=0;
        [loop] for(int j=0;j<7;++j)
        {
            float height=levels[j]*voxel;
            float3 q=float3(p.xy+height*(spread+float2(-.18,-.11)),height);
            if(all(q>=0)&&all(q<=VolumeBox.xyz))
            {
                float density=IsoDensity(q);
                shadow=max(shadow,smoothstep(.115,.47,density)*exp2(-.052*levels[j]));
            }
        }
        total+=shadow;
    }
    return .50*total/5*(1-smoothstep(12,22,length(outer)/voxel));
#else
    return 0;
#endif
}

#if EXP13_MODE
float3 DepthHierarchy(float3 color, float depth, float ao, float3 n, float3 view)
{
    float luma = dot(color,float3(.2126,.7152,.0722));
#if EXP13_MODE <= 3
    float near = 1-smoothstep(.20,.80,depth);
    float tone = luma+EXP13_STRENGTH*(near*(1-luma)-(1-near)*luma*.57);
#elif EXP13_MODE == 4
    float tone = luma + 2.15*luma*(1-luma)*(luma-.65);
#elif EXP13_MODE == 5
    float near = 1-smoothstep(.22,.80,depth);
    float tone = luma+lerp(-.52,.88,near)*(luma-.67);
#elif EXP13_MODE == 6 || EXP13_MODE == 9
    float near = 1-smoothstep(.22,.78,depth);
    float tone = luma+lerp(-.28,.75,near)*(luma-.66);
    tone += .27*near*(1-tone)-.10*(1-near)*tone;
#else
    float near = 1-smoothstep(.24,.76,depth);
    float broad = saturate(dot(n,normalize(view+float3(-.25,-.28,.46))));
    float key = broad*broad*smoothstep(.43,.88,ao);
    float tone = lerp(.62+(luma-.62)*.56,luma+1.6*luma*(1-luma)*(luma-.63),near);
    tone += (.38*near*key+.12*near)*(1-tone)-.14*(1-near)*tone;
#endif
    // Preserve material hue, with increasing neutral fill as highlights brighten.
    float3 shaded = color * (max(tone, .015)/max(luma,.015));
#if EXP10_MAT == 1
    return saturate(lerp(shaded,tone.xxx,.24*smoothstep(.44,.80,tone)));
#else
    return saturate(shaded);
#endif
}
#endif

float4 Experiment9Composite(VSOutput input) : SV_Target
{
    uint w,h;
    HistoryTexture.GetDimensions(w,h);
    int2 size=int2(w,h);
    float2 at=(input.Position.xy-FullRasterViewport.xy)*ReducedRayMapping.zw*size-.5;
    int2 base=(int2)floor(at);
    float2 f=frac(at);
    float3 origin,ray;
    Experiment9Ray(input.Position.xy,origin,ray);
    float3 view=-ray;
#if EXP14_SHELTER == 3 || OPAQUE_FINAL_STRENGTH || STUDIO_CONTRAST >= 2
    float3 rayDx=ddx(ray);
    float3 originDx=ddx(origin);
#endif
#if EXP13_MODE && EXP13_MODE != 4
    float hitOffset=.5+dot(origin,VolumeDepthAxis.xyz)-VolumeDepthAxis.w;
    float hitSlope=dot(ray,VolumeDepthAxis.xyz);
#endif
    float4 result=0;
    [unroll] for(int y=0;y<=1;++y)
    [unroll] for(int x=0;x<=1;++x)
    {
        int2 g=clamp(base+int2(x,y),0,size-1);
        float4 hit=HistoryTexture.Load(int3(g,0));
        float2 weights=lerp(1-f,f,float2(x,y));
        float weight=weights.x*weights.y;
        [branch] if(hit.w>.5 && weight>.002)
        {
#if EXP13_MODE == 10
            float3 color=saturate(hitOffset+hitSlope*hit.z).xxx;
#else
            float ao=FilterSurfaceContact(g,hit,size);
            float3 n=DecodeSurfaceNormal(hit.xy);
#if EXP10_MODE
#if EXP12_CACHE_FREE
#if EXP14_SHELTER
            float height = saturate((origin.z+ray.z*hit.z) / VolumeBox.z);
#if EXP14_SHELTER >= 2
            float visibility=1-smoothstep(.40,.81,ao);
            float sheltered=visibility*(.68+.32*(1-smoothstep(.25,.91,height)));
#if EXP14_SHELTER == 3
            // Filter-scale response. The extra fill approaches zero as the field is resolved.
            float3 footprint=(originDx+hit.z*rayDx)*ReducedRayMapping.x/SurfaceVoxel();
            float footprintSquared=dot(footprint,footprint);
            sheltered *= 1.65*(1-exp2(-2*footprintSquared*footprintSquared));
#endif
#else
            float sheltered = (1-smoothstep(.35,.82,ao))*(1-smoothstep(.12,.95,height));
#endif
            float3 color=Experiment12Material(n,view,ao,sheltered);
#else
            float3 color=Experiment12Material(n,view,ao);
#endif
#else
            float3 p=PositionFromHit(g,hit.z);
            float3 uv=(p+n*.8*SurfaceVoxel())/VolumeBox.xyz;
#if EXP10_SKY
            float4 visibility=LightingVolume.SampleLevel(AtlasSampler,saturate(uv),0);
#else
            float4 visibility=1;
#endif
#if EXP11_LIGHT
            float3 offset=n*SurfaceVoxel()/VolumeBox.xyz;
            float4 mid=LightingVolume.SampleLevel(AtlasSampler,saturate(uv+2.7*offset),0);
            float4 open=LightingVolume.SampleLevel(AtlasSampler,saturate(uv+6.0*offset),0);
            // Recover small exposed lobes while preserving darkness inside enclosed regions.
            float4 visibilityExit=lerp(visibility,max(mid,open),.61);
#if EXP11_FEATURE == 1
            float3 color=float3(visibility.x,visibilityExit.x,ao);
#elif EXP11_FEATURE == 2
            float3 color=float3(visibilityExit.y,visibilityExit.z,n.z*.5+.5);
#elif EXP11_FEATURE == 3
            float3 color=saturate(p/VolumeBox.xyz);
#elif EXP11_CALIBRATED
            float3 color=CalibratedClay(visibility.x,visibilityExit,ao,n.z);
#else
            float3 color=Experiment11Material(n,view,ao,visibilityExit,saturate(uv.z));
#endif
#else
            float3 color=Experiment10Material(n,view,ao,visibility,saturate(uv.z));
#endif
#endif
#else
            float3 color=ShadeSurface(n,view,ao,saturate(hit.w-1));
#endif
#if EXP13_MODE == 4
            color=DepthHierarchy(color,0,ao,n,view);
#elif EXP13_MODE
            color=DepthHierarchy(color,saturate(hitOffset+hitSlope*hit.z),ao,n,view);
#endif
#endif
#if OPAQUE_FINAL_STRENGTH
            // Object depth isolates the middle layers. Existing AO distinguishes
            // rounded exposed surfaces from contacts within those layers.
            float3 footprint = (originDx + hit.z * rayDx) * ReducedRayMapping.x / SurfaceVoxel();
            float footprintSquared = dot(footprint, footprint);
            float distanceWeight = 1 - exp2(-2 * footprintSquared * footprintSquared);
            float depth = saturate(hitOffset + hitSlope * hit.z);
            float body = smoothstep(.16,.42,depth) * (1 - smoothstep(.57,.84,depth));
            float openness = smoothstep(.40,.81,ao);
            float luminance = dot(color,float3(.2126,.7152,.0722));
            float bodyLight = openness * (.115 * (1 - luminance)) - (1 - openness) * (.075 * luminance);
            float edgeLight = -.08 * (luminance - .63);
            color += OPAQUE_FINAL_AMOUNT * distanceWeight * lerp(edgeLight,bodyLight,body);
#endif
#if STUDIO_CONTRAST
            float luminance = dot(color,float3(.2126,.7152,.0722));
#if STUDIO_CONTRAST == 1
            // A neutral tone curve with vanishing adjustment at black and white.
            float adjustment = 1.65 * luminance * (1-luminance) * (luminance-.63);
#else
            // Increase separation between exposed lobes and contacts in the central layers.
            float depth = saturate(hitOffset+hitSlope*hit.z);
            float center = smoothstep(.12,.43,depth)*(1-smoothstep(.57,.87,depth));
            float exposed = smoothstep(.48,.89,ao);
            float lit = smoothstep(-.30,.76,dot(n,float3(-.44,-.40,.80)));
            float recess = (1-smoothstep(.34,.72,ao))*(1-.45*lit);
            float3 footprint = (originDx + hit.z*rayDx) / SurfaceVoxel();
            float closeView = exp2(-2*dot(footprint,footprint));
#if STUDIO_CONTRAST == 3
            // Match the broad light on exposed surfaces at inspection scale.
            float distant = (.54+.24*center) *
                ((.08+.32*exposed)*lit*(1-luminance)-.24*recess*luminance);
            float inspectionFill = (.52+.48*exposed) * .34 * (1-luminance) - .035*recess*luminance;
            float adjustment = lerp(distant, inspectionFill, closeView);
#else
            float adjustment = .24*closeView*exposed*(1-luminance) + (.68+.32*center) *
                ((.08+.32*exposed)*lit*(1-luminance)-.24*(1-.74*closeView)*recess*luminance);
#endif
#endif
            color = saturate(color+adjustment);
#endif
            if (OpaqueOutputOptions.x > .5)
            {
                // Rhino applies the display transfer after this pass in Arctic and Rendered.
                color = lerp(color / 12.92, pow((color + .055) / 1.055, 2.4), step(.04045, color));
            }
            result+=float4(color,1)*weight;
        }
    }
#if EXP14_CONTROL
    if (result.a < .999 && origin.z>0 && ray.z<-.001)
    {
        float t = -origin.z/ray.z;
        float3 nearWorld=ScreenToWorldPoint(input.Position.xy,0);
        float3 farWorld=ScreenToWorldPoint(input.Position.xy,1);
        float rayLength=dot(farWorld-nearWorld,ray);
        float depth=dot(origin+ray*t-nearWorld,ray);
#if EXP14_CONTROL == 1 || EXP14_CONTROL == 2
        float start,end;
        bool inside=IntersectVolumeBox(origin,ray,start,end);
#if EXP14_CONTROL == 1
        if(inside) depth=-1;
#else
        if(!inside) depth=-1;
#endif
#endif
        if (depth>=0)
        {
            float2 q=(origin.xy+ray.xy*t-.5*VolumeBox.xy)/max(VolumeBox.xy,.001);
            float strength=(109.5/255.0)*exp(-dot(q,q)/(2*.435*.435));
            result.a += strength*(1-result.a);
        }
    }
#endif
#if EXP9_GROUND
    if (result.a < .999)
    {
        float shadow=StudioGround(origin,ray)*(1-result.a);
        result += float4(.10,.10,.10,1)*shadow;
    }
#endif
#if EXP10_FLOOR
    if(result.a<.999)
    {
        float ground=Experiment10Floor(origin,ray)*(1-result.a);
        result+=float4(.17,.17,.17,1)*ground;
    }
#endif
    return result;
}





