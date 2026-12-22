Texture3D<float> ExtinctionVolume : register(t10);
Texture3D<float4> LightingVolume : register(t9);
RWTexture3D<float> ExtinctionOutput : register(u2);
RWTexture3D<float4> LightingOutput : register(u3);

[numthreads(4,4,4)]
void Experiment10Extinction(uint3 id : SV_DispatchThreadID)
{
    const float resolution=64;
    float3 center=(id+.5)*VolumeBox.xyz/resolution;
    float coverage=0;
    [unroll] for(int i=0;i<8;i++)
    {
        float3 offset=(float3(i&1,(i>>1)&1,(i>>2)&1)-.5)*.57;
        float3 pointInCell=center+offset*VolumeBox.xyz/resolution;
        float d=PreviewValue(SampleVolumeAtlasTrilinear(pointInCell))*Style.y;
        coverage+=smoothstep(.15,.43,d);
    }
    ExtinctionOutput[id]=coverage*.125;
}

float ConeTransmission(float3 uv,float3 direction)
{
    const float ranges[7]={1.3,3.8,7.5,13,22,36,55};
    const float distances[7]={1.6,2.2,3.0,4.2,5.6,7.1,8.7};
    float optical=0;
    [unroll] for(int i=0;i<7;i++)
    {
        float3 p=uv+direction*(ranges[i]/64);
        if(any(p<=0)||any(p>=1)) break;
        float mip=clamp(log2(1+ranges[i]*.32),0,4.5);
        optical+=ExtinctionVolume.SampleLevel(AtlasSampler,p,mip)*distances[i];
    }
    return exp2(-optical*.90);
}

[numthreads(4,4,4)]
void Experiment10Lighting(uint3 id : SV_DispatchThreadID)
{
    float3 uv=(id+.5)/64.;
    float top=ConeTransmission(uv,float3(0,0,1));
    float key=ConeTransmission(uv,float3(-.44,-.40,.80));
    float fill=ConeTransmission(uv,float3(.48,.43,.77));
    float side=ConeTransmission(uv,float3(-.52,.60,.61));
    float other=ConeTransmission(uv,float3(.61,-.59,.53));
    LightingOutput[id]=float4(.28*top+.18*(key+fill+side+other),key,fill,top);
}

float3 Experiment10Material(float3 n,float3 view,float occlusion,float4 visibility,float height)
{
    const float3 key=float3(-.49,-.45,.747);
    const float3 fill=float3(.59,.68,.432);
    float up=n.z*.5+.5;
    float diffusivity=.58+.42*up;
    float broadKey=smoothstep(-.48,.93,dot(n,key));
    float broadFill=smoothstep(-.63,1,dot(n,fill));
    float localVisibility=lerp(.42,1,occlusion);
    float skyVisibility=lerp(.07,1,visibility.x);
    float diffuse = (.12+.53*diffusivity)*skyVisibility*localVisibility;
    diffuse += .25*broadKey*lerp(.13,1,visibility.y)*lerp(.62,1,occlusion);
    diffuse += .09*broadFill*lerp(.30,1,visibility.z)*localVisibility;
    diffuse *= lerp(.92,1.05,saturate(height));
    float3 reflected=reflect(-view,n);
    float fresnel=pow(1-saturate(dot(view,n)),5);
    float studio=pow(saturate(dot(reflected,key)),6) + .36*pow(saturate(dot(reflected,fill)),13);
#if EXP10_MAT == 1
    float3 radiance=float3(.84,.49,.185)*diffuse*.94;
    radiance+=float3(1,.72,.35)*(studio*(.10+.16*fresnel)*lerp(.24,1,visibility.y));
#elif EXP10_MAT == 2
    float3 radiance=float3(.19,.46,.43)*diffuse;
    radiance+=float3(.88,1,.96)*(studio*(.09+.075*fresnel)*lerp(.24,1,visibility.y));
#else
    float3 radiance=diffuse.xxx*.91;
    radiance+=studio*(.032+.043*fresnel)*lerp(.26,1,visibility.y);
#endif
    float3 filmic=radiance/(1+.24*radiance);
    return 1.055*pow(max(filmic,.00001),1/2.4)-.055;
}

float Experiment10Floor(float3 origin,float3 direction)
{
    if(direction.z>=-.03) return 0;
    float t=(-.8*SurfaceVoxel().z-origin.z)/direction.z;
    if(t<0) return 0;
    float2 uv=(origin+t*direction).xy/VolumeBox.xy;
    float2 border=max(max(-uv,uv-1),0);
    if(any(border>.24)) return 0;
    float4 contact=LightingVolume.SampleLevel(AtlasSampler,float3(saturate(uv),.011),0);
    float broad=0;
    const float2 offsets[8]={float2(1,0),float2(.7,.7),float2(0,1),float2(-.7,.7),
      float2(-1,0),float2(-.7,-.7),float2(0,-1),float2(.7,-.7)};
    [unroll] for(int i=0;i<8;i++)
    {
        float2 at=uv+.055*offsets[i];
        if(all(at>=0)&&all(at<=1))
            broad+=1-LightingVolume.SampleLevel(AtlasSampler,float3(at,.012),0).x;
    }
    float inside=1-smoothstep(0,.034,length(border));
    return (.24*(1-contact.w)*inside+.35*broad/8)*(1-smoothstep(.04,.18,length(border)));
}

float3 Experiment11Material(float3 n,float3 view,float ao,float4 vis,float height)
{
    const float3 key=float3(-.44,-.40,.80);
    const float3 fill=float3(.48,.43,.77);
    float open=smoothstep(.04,.77,vis.x);
    float hemi=.42+.58*sqrt(saturate(.5+.5*n.z));
    float contact=lerp(.48,1,sqrt(saturate(ao)));
    float sky=(.09+.47*open)*hemi;
    // Diffuse fill comes back from surrounding branches and the floor.
    float bounce=(.11+.045*(1-hemi))*lerp(.66,1,saturate(vis.x*1.6));
    float direct=.27*smoothstep(-.4,.99,dot(n,key))*lerp(.14,1,sqrt(saturate(vis.y)));
    float cross=.10*smoothstep(-.55,.97,dot(n,fill))*lerp(.22,1,sqrt(saturate(vis.z)));
    float diffuse=(sky+bounce+direct+cross)*lerp(.96,1.04,height)*contact;
#if EXP12_DIFFUSE_AO
    diffuse*=.54+.46*sqrt(saturate(ao));
#endif
    float lobe=pow(saturate(dot(reflect(-view,n),key)),7);
    float fresnel=pow(1-saturate(dot(n,view)),5);
#if EXP10_MAT == 1
    float3 radiance11=float3(.86,.53,.23)*diffuse;
    radiance11+=float3(1,.74,.43)*lobe*(.095+.12*fresnel)*lerp(.25,1,vis.y);
#else
    float3 radiance11=diffuse.xxx*.93;
    radiance11+=lobe*(.021+.025*fresnel)*lerp(.25,1,vis.y);
#endif
    float3 roll=radiance11/(1+.24*radiance11);
    return saturate(1.055*pow(max(roll,.00001),1/2.4)-.055);
}


float3 Experiment12Material(float3 n,float3 view,float ao
#if EXP14_SHELTER
    ,float sheltered
#endif
)
{
    const float3 key=float3(-.44,-.40,.80);
    const float3 fill=float3(.48,.43,.77);
    float hemispheric=sqrt(saturate(.5+.5*n.z));
    float exposure=saturate(ao);
    float keyLight=smoothstep(-.30,.98,dot(n,key));
    float fillLight=smoothstep(-.55,.97,dot(n,fill));
    float diffuse = (.12+.36*hemispheric)*lerp(.20,1,exposure)
                  + .25*keyLight*lerp(.28,1,sqrt(exposure))
                  + .11*fillLight*lerp(.42,1,exposure) + .064;
#if EXP14_SHELTER
    // Remove diffuse fill in low, already sheltered regions. Keep the key and highlights.
#if EXP14_SHELTER >= 2
    diffuse -= sheltered*(.048+.100*hemispheric);
#else
    diffuse -= sheltered*(.10+.17*hemispheric);
#endif
#endif
    float3 mirror=reflect(-view,n);
    float sheen=pow(saturate(dot(mirror,key)),7);
    float fresnel=pow(1-saturate(dot(n,view)),5);
#if EXP12_ART
    // Directional horizons reserve more light for exposed, upward-facing lobes.
    float softbox=pow(saturate(dot(mirror,key)),4)+.25*pow(saturate(dot(mirror,fill)),9);
    diffuse = (.13+.36*hemispheric)*lerp(.13,1,exposure)
            + .32*keyLight*lerp(.15,1,sqrt(exposure))
            + .12*fillLight*lerp(.29,1,exposure) + .054;
    sheen=softbox*lerp(.22,1,sqrt(exposure));
#endif
#if EXP10_MAT == 1
    float3 radiance=float3(.86,.53,.23)*diffuse;
    radiance+=float3(1,.74,.43)*sheen*(.09+.13*fresnel);
#else
    float3 radiance=diffuse.xxx*.94;
    radiance+=sheen*(.040+.044*fresnel);
#endif
    float3 roll=radiance/(1+.24*radiance);
    return saturate(1.055*pow(max(roll,.00001),1/2.4)-.055);
}
