#ifndef SHIONA_SKIN_LIGHTING_INCLUDED
#define SHIONA_SKIN_LIGHTING_INCLUDED
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

// Neutral shoulder highlight, sampled from the dressed reference under white light.
half3 ShionaBodyColor(half3 normalWS, float3 positionWS, half3 skinTint)
{
    Light light = GetMainLight(TransformWorldToShadowCoord(positionWS));
    half diffuse = smoothstep(-.45h, 1.0h, dot(normalize(normalWS), light.direction));
    half lit = diffuse * light.shadowAttenuation * saturate(Luminance(light.color));
    half3 warmSkin = lerp(half3(.865,.685,.615), half3(.985,.855,.79), lit);
#ifndef UNITY_COLORSPACE_GAMMA
    warmSkin = SRGBToLinear(warmSkin);
#endif
    return warmSkin * skinTint * lerp(half3(1,1,1), saturate(light.color), lit * .18h);
}
#endif
