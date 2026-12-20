Shader "Naval/ShipFire"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+1" "RenderType"="Transparent" }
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
            TEXTURE2D(_DensityNoise);
            SAMPLER(sampler_DensityNoise);
            float _FireTime;
            struct Attributes {float4 positionOS:POSITION; float4 uv:TEXCOORD0;};
            struct Varyings {float4 positionCS:SV_POSITION; float4 uv:TEXCOORD0;};
            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 world=TransformObjectToWorld(v.positionOS.xyz);
                float3 view=TransformWorldToView(world);
                view.xy+=float2(v.uv.x*.54,v.uv.y-.07)*v.uv.z;
                o.positionCS=TransformWViewToHClip(view);
                o.uv=float4(v.uv.xy,v.uv.w,NavalTransmission(world));
                return o;
            }
            half4 frag(Varyings i):SV_Target
            {
                float2 p=i.uv.xy;
                float2 coord=float2(p.x*.28+i.uv.z,p.y*.37-_FireTime*.63);
                half3 warp=SAMPLE_TEXTURE2D(_DensityNoise,sampler_DensityNoise,coord).rgb*2-1;
                float2 uv=coord*2.1+warp.gb*.046+float2(i.uv.z,_FireTime*.27);
                half detail=SAMPLE_TEXTURE2D(_DensityNoise,sampler_DensityNoise,uv).r*2-1;
                float x=p.x+warp.g*.38*p.y;
                float density=.88-abs(x)-.87*p.y+(.13+.36*p.y)*warp.r+.28*detail;
                float mask=saturate(p.y*16)*saturate((1-p.y)*8)*saturate((1-abs(p.x))*6);
                float heat=saturate(density+.25*(1-p.y));
                half3 color=lerp(half3(.92,.045,.003),half3(2.4,.53,.018),smoothstep(.13,.67,heat));
                color=lerp(color,half3(3.1,1.85,.48),smoothstep(.62,1,heat));
                return half4(color,smoothstep(-.08,.28,density)*mask*i.uv.w);
            }
            ENDHLSL
        }
    }
}
