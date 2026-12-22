// Grass that sways, leans away from whoever's walking through it, and shrinks into the ground where it's too far off to draw.
// It's drawn a few hundred patches at a time, so none of it is an object of its own. (0.8.9)
Shader "Prototype/Grass"
{
    Properties
    {
        _MainTex ("Palette", 2D) = "white" {}
        _Far ("Drawn this far", Float) = 20
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float _Far;
            CBUFFER_END

            #define FEET 8
            float4 _GrassFeet[FEET]; // where people are standing, and how wide they push it
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);

            struct In { float4 position : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Out { float4 clip : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; float fog : TEXCOORD2; float2 uv : TEXCOORD3; };

            Out Vert(In i)
            {
                UNITY_SETUP_INSTANCE_ID(i);
                Out o;
                float3 at = TransformObjectToWorld(i.position.xyz);
                const float ground = -0.03;
                float h = max(0, at.y - ground);
                float gust = sin(_Time.y * 1.1 + at.x * 0.31 + at.z * 0.23) + 0.4 * sin(_Time.y * 2.7 + at.x * 1.3 - at.z * 0.9);
                at.xz += float2(0.055, 0.03) * gust * h * h * 1.4;
                for (int f = 0; f < FEET; f++)
                {
                    float2 off = at.xz - _GrassFeet[f].xz;
                    float far = length(off), push = _GrassFeet[f].w > 0 ? saturate(1 - far / _GrassFeet[f].w) : 0;
                    at.xz += off / max(far, 0.01) * push * h * 0.7;
                    at.y -= push * h * 0.55;
                }
                float away = distance(_WorldSpaceCameraPos.xz, at.xz);
                at.y = ground + (at.y - ground) * (1 - smoothstep(_Far * 0.7, _Far, away));
                o.clip = TransformWorldToHClip(at);
                o.world = at;
                // Mostly lit like the lawn it's standing on, or every blade glitters.
                o.normal = normalize(lerp(TransformObjectToWorldNormal(i.normal), float3(0, 1, 0), 0.75));
                o.fog = ComputeFogFactor(o.clip.z);
                o.uv = i.uv;
                return o;
            }

            half4 Frag(Out i) : SV_Target
            {
                half3 n = normalize(i.normal), own = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).rgb;
                own *= lerp(0.55, 1, saturate((i.world.y + 0.03) * 4)); // darker down among the roots
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.world));
                half3 light = SampleSH(n) + sun.color * saturate(dot(n, sun.direction)) * sun.shadowAttenuation;
                #if defined(_ADDITIONAL_LIGHTS) || defined(_CLUSTER_LIGHT_LOOP)
                InputData inputData = (InputData)0;
                inputData.positionWS = i.world;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.clip);
                uint count = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(count)
                    Light lamp = GetAdditionalLight(lightIndex, i.world);
                    light += lamp.color * saturate(dot(n, lamp.direction)) * lamp.distanceAttenuation;
                LIGHT_LOOP_END
                #endif
                return half4(MixFog(own * light, i.fog), 1);
            }
            ENDHLSL
        }
    }
}
