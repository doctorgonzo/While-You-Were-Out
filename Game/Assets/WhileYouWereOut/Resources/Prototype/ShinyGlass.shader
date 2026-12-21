// Window and vehicle glass: see-through face on, and more of a mirror the more side-on you look at it. What it reflects is the
// picture Reflections.cs keeps of everything around you, sky and all, so it moves as you do.
Shader "Prototype/ShinyGlass"
{
    Properties
    {
        _BaseMap ("Palette", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (0.6, 0.75, 0.85, 0.22)
        _Mirror ("Mirrored face on", Range(0, 1)) = 0.08
        _Gloss ("Smoothness", Range(0, 1)) = 0.95
        [Toggle] _ZWrite ("Solid", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite [_ZWrite]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half _Mirror, _Gloss, _ZWrite;
            CBUFFER_END

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURECUBE(_AroundYou); SAMPLER(sampler_AroundYou);
            half _AroundYouIsUp; // 0 until there's a picture

            struct In { float4 position : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; };
            struct Out { float4 clip : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; float fog : TEXCOORD2; float2 uv : TEXCOORD3; };

            Out Vert(In i)
            {
                Out o;
                VertexPositionInputs p = GetVertexPositionInputs(i.position.xyz);
                o.clip = p.positionCS;
                o.world = p.positionWS;
                o.normal = TransformObjectToWorldNormal(i.normal);
                o.fog = ComputeFogFactor(p.positionCS.z);
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                return o;
            }

            // The light off the tint, and the glint off the surface.
            void Shine(Light light, half3 n, half3 v, inout half3 diffuse, inout half3 glint)
            {
                half3 lit = light.color * light.distanceAttenuation;
                half power = exp2(10 * _Gloss + 1);
                diffuse += lit * saturate(dot(n, light.direction));
                glint += lit * min(pow(saturate(dot(n, SafeNormalize(light.direction + v))), power) * (power + 8) / 25, 12) * _Mirror;
            }

            half4 Frag(Out i) : SV_Target
            {
                half3 n = normalize(i.normal), v = SafeNormalize(GetWorldSpaceViewDir(i.world));
                half4 tint = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
                half3 diffuse = SampleSH(n), glint = 0;
                Shine(GetMainLight(), n, v, diffuse, glint);
                #if defined(_ADDITIONAL_LIGHTS) || defined(_CLUSTER_LIGHT_LOOP)
                InputData inputData = (InputData)0; // what the light loop looks things up by
                inputData.positionWS = i.world;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.clip);
                uint count = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(count)
                    Shine(GetAdditionalLight(lightIndex, i.world), n, v, diffuse, glint);
                LIGHT_LOOP_END
                #endif

                half mirrored = (_Mirror + (1 - _Mirror) * pow(1 - saturate(dot(n, v)), 5)) * _AroundYouIsUp;
                half3 around = SAMPLE_TEXTURECUBE_LOD(_AroundYou, sampler_AroundYou, reflect(-v, n), (1 - _Gloss) * 6).rgb;
                half alpha = lerp(tint.a, 1, mirrored);
                half3 color = tint.rgb * diffuse * tint.a * (1 - mirrored) + around * mirrored + glint;
                #if defined(FOG_LINEAR) || defined(FOG_EXP) || defined(FOG_EXP2)
                color = lerp(unity_FogColor.rgb * alpha, color, ComputeFogIntensity(i.fog));
                #endif
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
