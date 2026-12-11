Shader "Arena/Ember Plume"
{
    Properties { [PerRendererData] _LengthFraction ("Clip distance in mesh units", Float) = 100 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _LengthFraction;
            CBUFFER_END
            struct Vertex { float3 pos : POSITION; half4 color : COLOR; };
            struct Varyings { float4 clipPos : SV_POSITION; float3 local : TEXCOORD0; half core : TEXCOORD1; };
            Varyings Vert(Vertex v)
            {
                Varyings o;
                o.clipPos = TransformObjectToHClip(v.pos);
                o.local = v.pos;
                o.core = v.color.r;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                clip(i.core - 0.5h);
                clip(min(i.local.z, _LengthFraction - i.local.z));
                float3 n = normalize(cross(ddx(i.local), ddy(i.local)));
                half facet = abs(dot(n, normalize(float3(0.55,0.8,-0.23))));
                half3 core = lerp(half3(1.15,0.22,0.006), half3(2.2,1.22,0.15),facet);
                return half4(core, 0.69h);
            }
            ENDHLSL
        }
    }
}
