Shader "UMA/Illustrated Fabric"
{
    Properties
    {
        [MainTexture] _BaseMap("Fabric atlas", 2D) = "white" {}
        [Toggle(_PANEL_TILES)] _UsePanelTiles("Recolour fabric panels", Float) = 0
        _PanelTiles("Main and inset tiles (XY, ZW)", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma shader_feature_local_vertex _PANEL_TILES
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _PanelTiles;
            CBUFFER_END
            struct Input {float4 vertex:POSITION;float3 normal:NORMAL;float2 uv:TEXCOORD0;float2 lining:TEXCOORD1;};
            struct Output {float4 clip:SV_POSITION;half3 normal:TEXCOORD1;float2 uv:TEXCOORD0;half lining:TEXCOORD2;};
            Output Vert(Input v)
            {
                Output o; o.clip=TransformObjectToHClip(v.vertex.xyz);
                o.normal=TransformObjectToWorldNormal(v.normal); o.uv=v.uv; o.lining=v.lining.x;
                #if defined(_PANEL_TILES)
                    // Preserve the local textile coordinates within the 4 x 4 atlas.
                    if (v.lining.y > .5)
                    {
                        float2 tile = v.lining.y > 1.5 ? _PanelTiles.zw : _PanelTiles.xy;
                        o.uv = (frac(v.uv * 4) + tile) * .25;
                    }
                #endif
                return o;
            }
            half4 Frag(Output i, FRONT_FACE_TYPE face:FRONT_FACE_SEMANTIC):SV_Target
            {
                half3 n=normalize(i.normal)*IS_FRONT_VFACE(face,1,-1);
                half l=smoothstep(-.45,.9,dot(n,GetMainLight().direction));
                float2 uv=i.uv;
                if (i.lining>.5 && IS_FRONT_VFACE(face,false,true))
                    uv+=float2(.25,.25); // Reverse of the embroidered skirt samples the ivory fabric tile.
                half3 color=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,uv).rgb;
                return half4(color*lerp(half3(.68,.61,.65),half3(1.00,.99,.96),l),1);
            }
            ENDHLSL
        }
    }
}
