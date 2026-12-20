Shader "Naval/GunneryParticle"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Sunlight.hlsl"
            #include "Searchlights.hlsl"
            #include "Firelight.hlsl"
            TEXTURE2D(_DensityNoise);
            SAMPLER(sampler_DensityNoise);
            float _Emissive,_Heat;
            struct Attributes { float4 positionOS:POSITION; half4 color:COLOR; float2 uv:TEXCOORD0; };
            struct Varyings { float4 positionCS:SV_POSITION; half4 color:COLOR; float2 uv:TEXCOORD0; float height:TEXCOORD1; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 world=TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS=TransformWorldToHClip(world);
                o.height=world.y;o.uv=v.uv;
                float3 light=NavalSurfaceLight(float3(0,1,0))+SearchlightIrradiance(world,0,0,false)+FireIrradiance(world,0,0,false);
                o.color=half4(v.color.rgb*lerp(light,1,_Emissive),v.color.a*NavalTransmission(world));
                return o;
            }
            half4 frag(Varyings i):SV_Target
            {
                clip(i.height);
                float2 p=i.uv*2-1;
                float r=dot(p,p);
                float noise=SAMPLE_TEXTURE2D(_DensityNoise,sampler_DensityNoise,i.uv*.73).r-.5;
                float falloff=saturate(1-r);
                float alpha=falloff*saturate(falloff+noise*1.9*(1-_Emissive));
                if(_Heat>.5)
                {
                    float detail=SAMPLE_TEXTURE2D(_DensityNoise,sampler_DensityNoise,i.uv*1.85+noise*.14).r-.5;
                    float edge=falloff+noise*1.32+detail*.84;
                    float heat=saturate(edge*.76+noise+detail*.54);
                    float3 color=lerp(float3(.34,.052,.006),float3(2.2,.48,.03),smoothstep(.08,.65,heat));
                    color=lerp(color,float3(3.2,1.95,1.12),smoothstep(.61,1,heat));
                    return half4(color*i.color.rgb,i.color.a*smoothstep(.1,.93,edge)*saturate(falloff*4));
                }
                return half4(i.color.rgb,i.color.a*alpha);
            }
            ENDHLSL
        }
    }
}
