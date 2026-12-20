Shader "Naval/Searchlight"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-10" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            // Draw only the back of the closed cone, even with the eye inside.
            // Depth is tested against the visible part of the ray below.
            Cull Front
            ZWrite Off
            ZTest Always
            Blend One One, Zero One
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Sunlight.hlsl"
            #include "Searchlights.hlsl"
            float3 BeamScale()
            {
                float radius=length(TransformObjectToWorldDir(float3(1,0,0),false));
                float range=length(TransformObjectToWorldDir(float3(0,0,1),false));
                return float3(radius,radius,range);
            }
            struct Attributes {float3 p:POSITION;float2 uv:TEXCOORD0;};
            struct Varyings
            {
                float4 pos:SV_POSITION;
                float3 ray:TEXCOORD0;
                float4 glare:TEXCOORD1;
            };
            Varyings vert(Attributes i)
            {
                Varyings o=(Varyings)0;
                if(unity_OrthoParams.w>.5){o.pos=float4(2,2,0,1);return o;}
                float3 lamp=TransformObjectToWorld(0);
                float3 scale=BeamScale();
                float3 world;
                if(any(i.uv))
                {
                    float3 view=TransformWorldToView(lamp);
                    float pixel=2*abs(view.z)/(_ScreenParams.y*UNITY_MATRIX_P._m11);
                    float size=max(12*scale.x,23*pixel);
                    view.xy+=size*i.uv;
                    o.pos=TransformWViewToHClip(view);
                    o.glare=float4(i.uv*size,scale.x,pixel);
                }
                else
                {
                    float d=i.p.z*scale.z;
                    world=lamp+TransformObjectToWorldDir(i.p,false)
                        +TransformObjectToWorldDir(float3(i.p.xy,0))*(d*.125);
                    o.ray=world-_WorldSpaceCameraPos;
                    o.pos=TransformWorldToHClip(world);
                }
                return o;
            }
            half4 frag(Varyings i):SV_Target
            {
                float3 lamp=TransformObjectToWorld(0);
                float3 offset=_WorldSpaceCameraPos-lamp;
                float3 axis=TransformObjectToWorldDir(float3(0,0,1));
                float depth=LinearEyeDepth(SampleSceneDepth(GetNormalizedScreenSpaceUV(i.pos)),_ZBufferParams);
                if(i.glare.z>0)
                {
                    float z=-TransformWorldToView(lamp).z;
                    clip(depth-z+.025);
                    float facing=dot(axis,normalize(offset));
                    float headOn=pow(saturate(facing),96);
                    float rho=length(i.glare.xy)/max(i.glare.z,i.glare.w*(1.15+.95*headOn));
                    float lens=1-smoothstep(.65,1.12,rho);
                    float halo=exp2(-rho*.85)*(1-smoothstep(7,11,rho));
                    float glare=(.035+.28*saturate(facing)+1.8*headOn)*halo;
                    glare+=lens*(.42+2.5*saturate(facing));
                    glare*=smoothstep(-.14,.2,facing)*NavalTransmission(lamp);
                    return half4(LampTint*glare,0);
                }
                float3 scale=BeamScale();
                float len=length(i.ray);
                float3 ray=i.ray/max(len,.001);
                float end=min(len,depth/max(.001,-TransformWorldToViewDir(ray).z));
                float along=dot(offset,axis);
                float cosine=dot(ray,axis);
                float3 radial=offset-along*axis;
                float3 slope=ray-cosine*axis;
                // Solve |radial + t*slope| = radius + t*growth for the entry
                // into the cone, bounded by the two caps and the camera.
                float radius=scale.x+.125*along,growth=.125*cosine;
                float a=dot(slope,slope)-growth*growth;
                float b=dot(radial,slope)-radius*growth;
                float c=dot(radial,radial)-radius*radius;
                float start=0;
                if(cosine>.00001)start=max(0,-along/cosine);
                if(cosine<-.00001)start=max(0,(scale.z-along)/cosine);
                if(a>.00001 || (a<-.00001 && cosine>0))
                    start=max(start,(-b-sqrt(max(0,b*b-a*c)))/a);
                clip(end-start);
                // Integrate only through the visible segment. A single closest
                // point would jump from eye to lamp on near-parallel rays.
                float stepSize=(end-start)/8;
                float sum=0;
                [unroll] for(int k=0;k<8;k++)
                {
                    float at=start+(k+.5)*stepSize;
                    float d=max(0,along+cosine*at);
                    float dist=length(radial+slope*at);
                    float profile=LampProfile(dist,d,scale.x);
                    float transmission=NavalTransmission(_WorldSpaceCameraPos+at*ray)*LampTransmission(d,d/scale.z);
                    sum+=profile*transmission/(scale.x+.035*d);
                }
                float scatter=lerp(.014,.075,NavalMist())*lerp(1,.16,_NavalDaylight);
                return half4(LampTint*(.16*(1-exp(-scatter*sum*stepSize/.16))),0);
            }
            ENDHLSL
        }
    }
}
