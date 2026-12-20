Shader "Naval/ShipyardPreview"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "DeckPlanks.hlsl"
            struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; float4 color:COLOR; };
            struct Varyings { float4 positionCS:SV_POSITION; float3 normal:TEXCOORD0; float4 color:COLOR; float3 local:TEXCOORD1; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.local=v.positionOS.xyz;
                o.positionCS=TransformObjectToHClip(o.local);
                o.normal=TransformObjectToWorldNormal(v.normalOS);
                o.color=v.color;
                return o;
            }
            half4 frag(Varyings i):SV_Target
            {
                float3 n=normalize(i.normal);
                float light=.4+.65*saturate(dot(n,normalize(float3(-.4,.8,-.5))));
                float pixel=max(.01,length(fwidth(i.local)));
                float3 paint=NavalDeckPlanks(i.color.rgb,n.y,i.local.x,pixel);
                return half4(paint*light,1);
            }
            ENDHLSL
        }
    }
}
