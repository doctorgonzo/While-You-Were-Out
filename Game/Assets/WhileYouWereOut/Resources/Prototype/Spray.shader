// Spray paint on a wall. It's lit like the wall it's on, and it goes on a bit at a time, in the order the second picture says: dark
// parts first. The same shader draws the mist coming off the can. (0.9)
Shader "Prototype/Spray"
{
    Properties
    {
        _MainTex ("Piece", 2D) = "white" {}
        _Reveal ("What goes on first", 2D) = "black" {}
        _Progress ("How much of it's there", Range(0, 1)) = 1
        _Color ("Tint", Color) = (1, 1, 1, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-60" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite Off
            Offset -1, -1
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Color;
                float _Progress;
            CBUFFER_END

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            TEXTURE2D(_Reveal); SAMPLER(sampler_Reveal);

            struct In { float4 position : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Out { float4 clip : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; float fog : TEXCOORD2; float2 uv : TEXCOORD3; half4 color : COLOR; };

            Out Vert(In i)
            {
                Out o;
                o.world = TransformObjectToWorld(i.position.xyz);
                o.clip = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(i.normal);
                o.fog = ComputeFogFactor(o.clip.z);
                o.uv = i.uv;
                o.color = i.color * _Color;
                return o;
            }

            half4 Frag(Out i) : SV_Target
            {
                half4 paint = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv) * i.color;
                float when = SAMPLE_TEXTURE2D(_Reveal, sampler_Reveal, i.uv).r;
                const float soft = 8.0 / 255;
                paint.a *= saturate((_Progress * (1 + soft) - when) / soft);
                clip(paint.a - 0.004);
                half3 n = normalize(i.normal);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.world));
                half3 light = SampleSH(n) + sun.color * saturate(dot(n, sun.direction)) * sun.shadowAttenuation;
                #if defined(_ADDITIONAL_LIGHTS) || defined(_CLUSTER_LIGHT_LOOP)
                InputData inputData = (InputData)0;
                inputData.positionWS = i.world;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.clip);
                uint count = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(count)
                    Light lamp = GetAdditionalLight(lightIndex, i.world, half4(1, 1, 1, 1));
                    light += lamp.color * saturate(dot(n, lamp.direction)) * lamp.distanceAttenuation * lamp.shadowAttenuation;
                LIGHT_LOOP_END
                #endif
                return half4(MixFog(paint.rgb * light, i.fog), paint.a);
            }
            ENDHLSL
        }
    }
}
