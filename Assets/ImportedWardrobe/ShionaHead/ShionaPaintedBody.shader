Shader "UMA/Shiona Painted Body"
{
    Properties
    {
        [MainTexture] _BaseMap("UMA skin atlas", 2D) = "white" {}
        [Normal] _BumpMap("Skin normal", 2D) = "bump" {}
        _MaskMap("Skin mask and occlusion", 2D) = "white" {}
        _Skinmask("Tint protection", 2D) = "black" {}
        _Base_Color("UMA skin color", Color) = (1,1,1,1)
        _ShionaSkinTint("Shared skin multiplier", Vector) = (1,1,1,1)
        [HideInInspector] _Cull("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "ShionaSkinLighting.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            TEXTURE2D(_MaskMap); SAMPLER(sampler_MaskMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _ShionaSkinTint;
            CBUFFER_END
            struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; float4 tangentOS:TANGENT; float2 uv:TEXCOORD0; };
            struct Varyings { float4 positionCS:SV_POSITION; float3 positionWS:TEXCOORD0; half3 normalWS:TEXCOORD1; half4 tangentWS:TEXCOORD2; float2 uv:TEXCOORD3; };
            Varyings Vert(Attributes i)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                VertexNormalInputs n = GetVertexNormalInputs(i.normalOS,i.tangentOS);
                o.normalWS=n.normalWS; o.tangentWS=half4(n.tangentWS,i.tangentOS.w*GetOddNegativeScale());
                o.uv=TRANSFORM_TEX(i.uv,_BaseMap);
                return o;
            }
            half4 Frag(Varyings i):SV_Target
            {
                half3 local = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap,sampler_BumpMap,i.uv),.27h);
                half3 normal = i.normalWS * local.z + i.tangentWS.xyz * local.x +
                    cross(i.normalWS,i.tangentWS.xyz) * i.tangentWS.w * local.y;
                half3 atlas = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).rgb;
                half ao = SAMPLE_TEXTURE2D(_MaskMap,sampler_MaskMap,i.uv).g;
                half3 skin = ShionaBodyColor(normal,i.positionWS,_ShionaSkinTint.rgb);
                half detail = clamp(.80h + .52h * Luminance(atlas) + .025h * ao, .84h, 1.09h);
                return half4(skin * detail,1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
