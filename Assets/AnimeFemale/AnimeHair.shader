Shader "UMA/Anime Hair"
{
    Properties
    {
        [MainTexture] _BaseMap("Hair color", 2D) = "white" {}
        _CutMap("Face opening", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="AlphaTest" "RenderType"="TransparentCutout" }
        Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_CutMap); SAMPLER(sampler_CutMap);
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; float2 mask : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float2 mask : TEXCOORD1; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                o.mask = v.mask;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                half cut = SAMPLE_TEXTURE2D(_CutMap,sampler_CutMap,i.mask).r;
                if (all(i.mask >= 0) && all(i.mask <= 1)) clip(.5h-cut);
                return SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv);
            }
            ENDHLSL
        }
    }
}
