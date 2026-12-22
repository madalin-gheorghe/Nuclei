Texture2D<float2> GroundField : register(t10);
RWTexture2D<float2> GroundOutput : register(u2);

static const int GroundPad=22;
int3 GroundGrid() { return max((int3(VolumeGrid.xyz)+3)/4,1); }

[numthreads(8,8,1)]
void GroundProject(uint3 id : SV_DispatchThreadID)
{
    int3 grid=GroundGrid();
    int2 cell=int2(id.xy)-GroundPad;
    if(any(id.xy>=grid.xy+2*GroundPad)) return;
    if(any(cell<0) || any(cell>=grid.xy)) { GroundOutput[id.xy]=0; return; }
    int columns=max(1,(int)VolumeGrid.w);
    float footprint=max(min(VolumeBox.x,VolumeBox.y),.001);
    float2 opacity=0;
    [loop] for(int z=0;z<grid.z;++z)
    {
        int2 uv=cell+int2((z%columns)*grid.x,(z/columns)*grid.y);
        float occupancy=OccupancyTexture.Load(int3(uv,0))*Style.y;
        float hit=smoothstep(.22,.40,occupancy);
        float relativeHeight=(z+.5)*4*VolumeBox.z/max(VolumeGrid.z,1)/footprint;
        opacity.x=max(opacity.x,hit*exp2(-18*relativeHeight));
        opacity.y+=hit*exp2(-5*relativeHeight)*24/(float)grid.z;
    }
    GroundOutput[id.xy]=float2(opacity.x,1-exp2(-opacity.y));
}

void GroundFilter(uint2 at,int2 direction)
{
    int2 size=GroundGrid().xy+2*GroundPad;
    if(any(at>=size)) return;
    float2 acc=0,norm=0;
    [unroll] for(int i=-18;i<=18;++i)
    {
        float2 k=exp2(-i*i*float2(.055,.014));
        int2 p=int2(at)+i*direction;
        if(all(p>=0)&&all(p<size))acc+=k*GroundField.Load(int3(p,0));
        norm+=k;
    }
    GroundOutput[at]=acc/norm;
}
[numthreads(8,8,1)]
void GroundFilterX(uint3 id:SV_DispatchThreadID) { GroundFilter(id.xy,int2(1,0)); }
[numthreads(8,8,1)]
void GroundFilterY(uint3 id:SV_DispatchThreadID) { GroundFilter(id.xy,int2(0,1)); }

float4 GroundReceiver(VSOutput input, out float z : SV_Depth) : SV_Target
{
    float3 origin,ray;
    Experiment9Ray(input.Position.xy,origin,ray);
    if(origin.z<=0 || ray.z>=-.001) discard;
    float travel=-origin.z/ray.z;
    float2 world=origin.xy+ray.xy*travel;
    int2 grid=GroundGrid().xy;
    float2 size=grid+2*GroundPad;
    float2 p=world/VolumeBox.xy*grid+GroundPad;
    if(any(p<2) || any(p>size-2)) discard;
    float2 shade=GroundField.SampleLevel(AtlasSampler,p/size,0);
    float fade=smoothstep(.001,.08,-ray.z);
    float opacity=saturate(dot(shade,float2(.48,.40)))*fade;
    clip(opacity-.001);
    // Sample the shadow at the true floor. Use a world-space tolerance for
    // the depth test so nearly coplanar Rhino ground does not fight it.
    float tolerance = 2.5*VolumeBox.z/max(VolumeGrid.z,1);
    float4 position=float4(world,tolerance,1);
    float projectedDepth=dot(GroundDepthRow,position)/dot(GroundWRow,position);
    if(projectedDepth<0) discard;
    // The projected floor extends into background beyond Rhino's finite far plane.
    z=min(projectedDepth,1);
    return float4(0,0,0,opacity);
}


