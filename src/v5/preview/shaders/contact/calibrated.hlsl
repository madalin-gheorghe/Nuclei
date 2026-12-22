
float3 CalibratedClay(float near,float4 far,float ao,float normalZ)
{
    ao=sqrt(saturate(ao));
    float up=.5+.5*normalZ;
    float lighting = 0.11505028*(1) +
        0.13715106*(near) +
        0.08001275*(far.x) +
        0.07902141*(ao) +
        0.00666109*(up) +
        0.20366182*(far.y) +
        0.02673522*(far.z);
#if EXP10_MAT == 1
    float3 radiance=float3(.95,.61,.27)*lighting;
#else
    float3 radiance=lighting.xxx;
#endif
    float3 low=12.92*radiance;
    float3 high=1.055*pow(max(radiance,.00001),1/2.4)-.055;
    return saturate(lerp(high,low,step(radiance,.0031308)));
}
