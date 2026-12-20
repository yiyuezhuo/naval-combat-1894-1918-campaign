Shader "UMA/Shiona Painted Face"
{
    Properties
    {
        [MainTexture] _BaseMap("Shiona atlas", 2D) = "white" {}
        _SkinRegion("Skin region", 2D) = "black" {}
        _ShionaSkinTint("Shared skin multiplier", Vector) = (1,1,1,1)
        _AnimeIrisEnabled("Use painted iris mask", Float) = 0
        _AnimeIrisTint("Iris color", Vector) = (0.035,0.26,0.76,1)
        _LeftBlink("Left eyelid", Range(0,1)) = 0
        _RightBlink("Right eyelid", Range(0,1)) = 0
        _ClosedFaceMap("Closed mouth portrait", 2D) = "white" {}
        _ClosedMouth("Closed resting mouth", Range(0,1)) = 0
        _UseEyeStyle("Use selected portrait outside the mouth", Float) = 0
        _SpeechOpen("Mouth expression", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "ShionaSkinLighting.hlsl"
            TEXTURE2D(_SkinRegion); SAMPLER(sampler_SkinRegion);
            TEXTURE2D(_ClosedFaceMap);
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                half4 _ShionaSkinTint;
                half4 _AnimeIrisTint;
                float _AnimeIrisEnabled;
                float _ClosedMouth;
                float _UseEyeStyle;
                float _SpeechOpen;
                float _LeftBlink;
                float _RightBlink;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 neck : TEXCOORD2; float2 uv : TEXCOORD0; float2 face : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 neck : TEXCOORD2; float3 posWS : TEXCOORD3; half3 normalWS : TEXCOORD4; float2 uv : TEXCOORD0; float2 face : TEXCOORD1; };
            Varyings Vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.uv = input.uv;
                o.face = input.face;
                o.neck = input.neck;
                o.posWS = TransformObjectToWorld(input.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 color = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                bool mouthRegion = input.uv.y < .24 && input.uv.y > .17 && abs(input.uv.x-.5) < .052;
                float closed = _ClosedMouth * (1 - _SpeechOpen);
                float portraitWeight = input.neck.y < -.5 ? 0 : (mouthRegion ? closed : _UseEyeStyle);
                half paintedLid = 0;
                if (portraitWeight > 0)
                {
                    half4 portrait = SAMPLE_TEXTURE2D(_ClosedFaceMap,sampler_BaseMap,input.uv);
                    color.rgb = lerp(color.rgb, portrait.rgb, portraitWeight);
                    paintedLid = portrait.a * portraitWeight;
                }
                float blink = input.face.x > 0 ? _LeftBlink : _RightBlink;
                float2 eye = float2((abs(input.face.x) - .052) / .036, (input.face.y - .746) / .046);
                float region = 1 - smoothstep(.82, 1.09, pow(abs(eye.x), 4) + pow(abs(eye.y), 4));
                // Lower the painted upper lid over the baked iris; retain the warm
                // blonde fringe at the top edge of the eye.
                float lid = smoothstep(1 - 2.25 * blink - .09, 1 - 2.25 * blink, eye.y);
                float fringe = smoothstep(.12, .28, color.r - color.b) * smoothstep(.06, .58, eye.y);
                float crease = -.21 + .32 * eye.x * eye.x;
                float lashMask = (1 - smoothstep(.055, .12, abs(eye.y - crease))) * (1 - smoothstep(.72, .98, abs(eye.x)));
                half3 skin = half3(.995, .895, .844);
                half3 lash = half3(.30, .19, .17);
                #ifndef UNITY_COLORSPACE_GAMMA
                    skin = SRGBToLinear(skin);
                    lash = SRGBToLinear(lash);
                #endif
                float opacity = region * lid * (1 - fringe) * smoothstep(.03, .45, blink);
                float ink = saturate((max(color.b - color.r, 0) + max(.64 - color.r, 0)) * 5);
                float3 regions = SAMPLE_TEXTURE2D(_SkinRegion,sampler_SkinRegion,input.uv).rgb;
                if (_AnimeIrisEnabled > 0 && regions.b > 0)
                {
                    half3 originalIris = half3(52,139,226) / 255;
                    half3 pigment = color.rgb;
                    half3 tint = _AnimeIrisTint.rgb;
                    #ifndef UNITY_COLORSPACE_GAMMA
                        pigment = LinearToSRGB(pigment);
                        tint = LinearToSRGB(tint);
                    #endif
                    // Keep the achromatic ink and white glints. Replace the blue
                    // pigment across the full painted ramp, including its cyan end.
                    half neutral = min(pigment.r, min(pigment.g, pigment.b));
                    half chroma = max(pigment.b - neutral, 0);
                    half3 recolored = saturate(neutral + chroma * tint / originalIris.b);
                    half amount = saturate(length(tint - originalIris) * 2.5h);
                    #ifndef UNITY_COLORSPACE_GAMMA
                        recolored = SRGBToLinear(recolored);
                    #endif
                    color.rgb = lerp(color.rgb, recolored, regions.b * amount * (1-paintedLid));
                }
                float mask = max(paintedLid, max(regions.r,input.neck.y));
                if (mouthRegion)
                    mask = lerp(mask, 1, closed);
                // Cover the original sclera up to the lash edge at full closure.
                float blonde = smoothstep(.07,.21,color.r-color.b) * smoothstep(.2,.64,eye.y);
                opacity = max(opacity,regions.g * (1-blonde) * lid * smoothstep(.04,.85,blink));
                half3 tint = _ShionaSkinTint.rgb;
                color.rgb *= lerp(half3(1,1,1),tint,mask);
                half3 body = ShionaBodyColor(input.normalWS,input.posWS,tint);
                color.rgb = lerp(color.rgb,body,.26h * _AnimeIrisEnabled * mask * (1-input.neck.x));
                color.rgb = lerp(color.rgb,body,input.neck.x);
                skin *= tint;
                half3 lidColor = lerp(color.rgb, skin, lerp(.15, 1, max(ink,1-mask)));
                color.rgb = lerp(color.rgb, lerp(lidColor, lash, lashMask * smoothstep(.40,.88,blink)), opacity);
                // The bald base has a dedicated lid mask extending past the antialiased lash.
                half3 cleanLid = half3(1,.9255,.8863);
                #ifndef UNITY_COLORSPACE_GAMMA
                    cleanLid = SRGBToLinear(cleanLid);
                #endif
                cleanLid = lerp(cleanLid*tint,body,.26h);
                half closure = _AnimeIrisEnabled * regions.g * smoothstep(.8h,.98h,blink);
                color.rgb = lerp(color.rgb,lerp(cleanLid,lash,lashMask),closure);
                return color;
            }
            ENDHLSL
        }
    }
}
