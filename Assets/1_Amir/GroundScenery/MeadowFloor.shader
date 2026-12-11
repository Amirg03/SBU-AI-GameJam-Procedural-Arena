Shader "Arena/Meadow Floor"
{
    Properties
    {
        [NoScaleOffset] _HabitatMap ("Cell layout", 2D) = "white" {}
        _MapWindow ("Origin and inverse dimensions", Vector) = (-2,-2,.2,.2)
        _CellSize ("Cell width", Float) = 15
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _MapWindow;
                float _CellSize;
            CBUFFER_END
            TEXTURE2D(_HabitatMap);
            SAMPLER(sampler_HabitatMap);
            struct Fragment { float4 clipPos : SV_POSITION; float3 world : TEXCOORD0; };

            Fragment Vert(float3 position : POSITION)
            {
                Fragment o;
                // The walkable MeshCollider is a flat plane. Use its surface height
                // for the painted floor as well, so low patches cannot be buried.
                o.world = TransformObjectToWorld(float3(position.x, 0, position.z));
                o.clipPos = TransformWorldToHClip(o.world);
                return o;
            }

            float Hash21(float2 p)
            {
                float3 q = frac(p.xyx * float3(.1031,.11369,.13787));
                q += dot(q, q.yzx + 19.19);
                return frac((q.x + q.y) * q.z);
            }
            float Noise(float2 p)
            {
                float2 grid = floor(p);
                float2 f = frac(p);
                f = f*f*(3.0-2.0*f);
                return lerp(lerp(Hash21(grid),Hash21(grid+float2(1,0)),f.x),
                            lerp(Hash21(grid+float2(0,1)),Hash21(grid+1),f.x), f.y);
            }

            half4 Frag(Fragment i) : SV_Target
            {
                float2 p = i.world.xz;
                float2 tile = p / _CellSize;
                float2 mapUV = (floor(tile) - _MapWindow.xy + .5) * _MapWindow.zw;
                float4 spec = SAMPLE_TEXTURE2D(_HabitatMap, sampler_HabitatMap, mapUV);
                float2 rel = frac(tile) - spec.rg;
                float angle = spec.a * (255.0 / 256.0) * 6.2831853;
                float2 axis = float2(cos(angle), -sin(angle));
                float2 local = float2(dot(rel,axis), dot(rel,float2(-axis.y,axis.x)));
                float broad = Noise(p * .14);
                float clumps = Noise(p * .71 + broad);
                float flecks = Noise(p * float2(2.8,4.7));
                float distance = length(local * float2(1.0,1.32)) + .07*(clumps-.5);
                float patch = 1.0 - smoothstep(.19,.44,distance);
                float2 edge = min(frac(tile),1-frac(tile));
                patch *= smoothstep(0,.09,min(edge.x,edge.y));
                float inMap = all(mapUV >= 0.0) && all(mapUV <= 1.0);
                patch *= inMap;
                half3 grass = lerp(half3(.34,.50,.29), half3(.61,.70,.41), .58*broad+.42*clumps);
                half3 meadow = lerp(half3(.23,.425,.26), half3(.54,.68,.32), clumps);
                half3 clay = lerp(half3(.49,.365,.255),half3(.73,.61,.41),.67*clumps+.33*flecks);
                half3 bank = lerp(half3(.44,.49,.32),half3(.66,.62,.40),broad);
                half3 palette = spec.b > .75 ? bank : spec.b > .25 ? clay : meadow;
                half3 tint = lerp(grass,palette,patch);
                tint *= .967 + .058*flecks;
                #ifndef UNITY_COLORSPACE_GAMMA
                tint = SRGBToLinear(tint);
                #endif
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.world));
                return half4(tint * (.64 + .40 * saturate(sun.direction.y) * sun.color * sun.shadowAttenuation),1);
            }
            ENDHLSL
        }
    }
}
