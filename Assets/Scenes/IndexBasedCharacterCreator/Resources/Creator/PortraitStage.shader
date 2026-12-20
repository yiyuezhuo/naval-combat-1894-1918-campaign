Shader "Creator/PortraitStage"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-100" "RenderType"="Transparent" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            // Aspect (zero for deck contact), projected feet Y, shadow scale, projected feet X.
            float4 _Stage, _LeftFoot, _RightFoot;
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings vert(float3 positionOS : POSITION)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(positionOS);
                o.uv = positionOS.xy + .5;
                return o;
            }

            float falloff(float2 offset, float2 radius)
            {
                float2 p = offset / radius;
                return exp(-dot(p, p));
            }

            half4 frag(Varyings i) : SV_Target
            {
                if (_Stage.x == 0)
                {
                    float2 deckPos = (i.uv - .5) * 2;
                    float shadow = .35 * falloff(deckPos, float2(.49, .39));
                    float l = _LeftFoot.z * falloff(deckPos - _LeftFoot.xy, float2(.12, .16));
                    float r = _RightFoot.z * falloff(deckPos - _RightFoot.xy, float2(.12, .16));
                    return half4(0, 0, 0, shadow + .52 * max(l, r));
                }
                float2 p = float2((i.uv.x - .5) * _Stage.x, i.uv.y);
                float2 floorPoint = (i.uv - _Stage.wy) * float2(_Stage.x, 1);
                float light = falloff(p - float2(0, .68), float2(.53, .65));
                float floorGlow = falloff(floorPoint, float2(.76, .15));
                float contact = falloff(floorPoint, float2(.225, .028) * _Stage.z);
                float3 rgb = float3(17, 26, 39) + light * float3(56, 62, 65) + floorGlow * float3(31, 35, 37);
                rgb *= 1 - .65 * contact;
                // Dither the dark gradient without a noise texture or temporal shimmer.
                rgb += frac(52.982 * frac(dot(i.positionCS.xy, float2(.06711, .00584)))) - .5;
                rgb /= 255;
                #ifndef UNITY_COLORSPACE_GAMMA
                    rgb = SRGBToLinear(rgb);
                #endif
                return half4(rgb, 1);
            }
            ENDHLSL
        }
    }
}
