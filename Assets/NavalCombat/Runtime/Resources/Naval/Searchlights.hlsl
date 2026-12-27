#ifndef NAVAL_SEARCHLIGHTS_INCLUDED
#define NAVAL_SEARCHLIGHTS_INCLUDED
#include "Sunlight.hlsl"

// Linear warm-white arc light. The bright centre spans about four degrees,
// the soft skirt about thirteen. Range and lamp radius are in world metres.
static const float3 LampTint=float3(1,.926,.76);
float LampProfile(float radial,float along,float radius)
{
    float core=radial/(radius+.035*along);
    float halo=radial/(radius+.117*along);
    return .82*exp2(-1.5*core*core)+.18*saturate(1-halo*halo);
}
float LampTransmission(float along,float fraction)
{
    float haze=along/max(1,_NavalFogRange);
    return (1-smoothstep(.84,1,fraction))*exp2(-2*haze*haze)/(1+.0011*along);
}
float _LampCount;
float4 _LampPosition[12],_LampDirection[12];
float3 SearchlightIrradiance(float3 world,float3 normal,float3 eye,bool ocean)
{
    float light=0;
    [loop] for(int j=0;j<(int)_LampCount;j++)
    {
        float3 delta=world-_LampPosition[j].xyz;
        float3 axis=_LampDirection[j].xyz;
        float d=dot(delta,axis);
        float t=d*_LampDirection[j].w;
        if(t<=0||t>=1)continue;
        float3 offset=delta-d*axis;
        float r=_LampPosition[j].w;
        float extent=r+.117*d;
        float distSq=dot(offset,offset);
        if(distSq>=extent*extent)continue;
        float intensity=LampProfile(sqrt(distSq),d,r)*LampTransmission(d,t);
        if(ocean)
        {
            // Broken reflection along the illuminated strip of water.
            float3 toLight=-normalize(delta);
            float glint=saturate(dot(reflect(-toLight,normal),eye));
            float facet=saturate(dot(normal,toLight));
            light+=intensity*(.009+.12*facet+.64*pow(glint,160));
        }
        else
        {
            // Zero normal denotes scattering in spray or smoke.
            float facing=saturate(dot(-axis,normal));
            light+=intensity*(.08+1.85*facing+.82*(1-dot(normal,normal)));
        }
    }
    return LampTint*light;
}
#endif
