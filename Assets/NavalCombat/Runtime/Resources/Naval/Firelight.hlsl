#ifndef NAVAL_FIRELIGHT_INCLUDED
#define NAVAL_FIRELIGHT_INCLUDED
float _FireCount;
float4 _FirePosition[8],_FireColor[8];
float3 FireIrradiance(float3 world,float3 normal,float3 eye,bool ocean)
{
    float3 light=0;
    [loop] for(int j=0;j<(int)_FireCount;j++)
    {
        float3 delta=_FirePosition[j].xyz-world;
        float d2=dot(delta,delta);
        float r2=d2*_FirePosition[j].w*_FirePosition[j].w;
        if(r2>=1)continue;
        float3 L=delta*rsqrt(max(.001,d2));
        float falloff=(1-r2)*(1-r2)/(1+7*r2);
        float facing=saturate(dot(L,normal));
        float amount=.17+facing+.42*(1-dot(normal,normal));
        if(ocean)
        {
            float glint=saturate(dot(reflect(-L,normal),eye));
            amount=.024+.073*facing+2.4*pow(glint,58);
        }
        light+=_FireColor[j].rgb*(amount*falloff);
    }
    return light;
}
#endif
