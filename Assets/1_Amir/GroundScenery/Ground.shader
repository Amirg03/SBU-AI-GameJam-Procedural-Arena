Shader "Arena/Ground Scenery"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            struct Vertex { float3 pos : POSITION; float3 normal : NORMAL; half4 pigment : COLOR; };
            struct Fragment { float4 clipPos : SV_POSITION; float3 world : TEXCOORD0; half3 normal : TEXCOORD1; half4 pigment : COLOR; };
            Fragment Vert(Vertex v)
            {
                Fragment o;
                o.world = TransformObjectToWorld(v.pos);
                half blade = step(0.10h,v.pigment.a) * (1.0h - step(0.6h,v.pigment.a));
                float wind = sin(dot(o.world.xz,float2(1.4,.74)) + _Time.y*2.15);
                o.world.xz += float2(.14,.045) * wind * blade * v.pigment.a;
                o.clipPos = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.pigment = v.pigment;
                return o;
            }
            half4 Frag(Fragment i) : SV_Target
            {
                half3 tint = i.pigment.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                tint = SRGBToLinear(tint);
                #endif
                float2 p = i.world.xz;
                float phase = p.x*2.7 + p.y*7.3 + .8*sin(p.x*1.35 + _Time.y*.55) + .65*sin(p.y*1.85) - _Time.y*1.5;
                float breaks = .52*sin(p.x*1.94 - p.y*1.2 + _Time.y*.57) + .48*sin(p.x*3.13 + p.y*.85 - _Time.y*.41);
                half glint = smoothstep(.78,.99,sin(phase)) * smoothstep(.44,.9,breaks) * step(.9h,i.pigment.a);
                tint += half3(.07,.14,.12) * glint;
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.world));
                half diffuse = abs(dot(normalize(i.normal), sun.direction));
                return half4(tint * (0.63 + 0.47 * diffuse * sun.color * sun.shadowAttenuation), 1);
            }
            ENDHLSL
        }
    }
}

