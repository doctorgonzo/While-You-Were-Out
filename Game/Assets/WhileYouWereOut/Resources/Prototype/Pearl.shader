// Pearl paint, for the shiny car out front of a rich house (0.8). The color shifts with the angle you look at it from,
// green face on, through teal, to violet at the edges, under a glossy clear coat that reflects the sky and the street lights.
Shader "Prototype/Pearl"
{
    Properties
    {
        _Base ("Face-on color", Color) = (0.2, 0.62, 0.38, 1)
        _Mid ("Middle color", Color) = (0.3, 0.8, 0.72, 1)
        _Edge ("Edge color", Color) = (0.5, 0.45, 0.95, 1)
        _MainTex ("Palette", 2D) = "white" {}
        _BodyCell ("Body's square on the palette", Vector) = (-1, -1, 0, 0)
        _Gloss ("Clear coat smoothness", Range(0, 1)) = 0.92
        _Shine ("Reflection strength", Range(0, 2)) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Base, _Mid, _Edge;
                half _Gloss, _Shine;
                float4 _MainTex_TexelSize, _BodyCell;
            CBUFFER_END

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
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
                o.uv = i.uv;
                return o;
            }

            half3 Shade(Light light, half3 n, half3 v, half3 paint, half smooth)
            {
                half3 h = SafeNormalize(light.direction + v);
                half lit = light.distanceAttenuation * light.shadowAttenuation;
                half diffuse = saturate(dot(n, light.direction)) * lit;
                half power = exp2(10 * smooth + 1);
                half spec = pow(saturate(dot(n, h)), power) * (power + 8) / 25 * lit;
                return light.color * (paint * diffuse + spec);
            }

            half4 Frag(Out i) : SV_Target
            {
                half3 n = normalize(i.normal), v = SafeNormalize(GetWorldSpaceViewDir(i.world));
                half facing = saturate(dot(n, v));
                // Only the body's paint is pearl: rims, bumpers, lights, and glass keep their palette color.
                half3 own = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).rgb;
                bool body = _BodyCell.x < 0 || all(floor(saturate(i.uv) * 7.999) == _BodyCell.xy); // the palette is 8 squares by 8
                if (!body)
                {
                    half3 plain = own * SampleSH(n) * 0.6 + Shade(GetMainLight(TransformWorldToShadowCoord(i.world)), n, v, own, 0.4);
                    #if defined(_ADDITIONAL_LIGHTS)
                    uint lights = GetAdditionalLightsCount();
                    for (uint m = 0; m < lights; m++) plain += Shade(GetAdditionalLight(m, i.world), n, v, own, 0.4);
                    #endif
                    return half4(MixFog(plain, i.fog), 1);
                }
                // The pearl: the paint's color depends on how side-on you're seeing it.
                half edge = 1 - facing;
                half3 paint = lerp(_Base.rgb, _Mid.rgb, smoothstep(0.15, 0.55, edge));
                paint = lerp(paint, _Edge.rgb, smoothstep(0.5, 0.95, edge));

                half3 color = paint * SampleSH(n) * 0.6;
                color += Shade(GetMainLight(TransformWorldToShadowCoord(i.world)), n, v, paint, _Gloss);
                #if defined(_ADDITIONAL_LIGHTS)
                uint count = GetAdditionalLightsCount();
                for (uint k = 0; k < count; k++) color += Shade(GetAdditionalLight(k, i.world), n, v, paint, _Gloss);
                #endif
                // The clear coat: a mirror at the edges, a hint face on.
                half fresnel = 0.04 + 0.96 * pow(edge, 5);
                half3 sky = GlossyEnvironmentReflection(reflect(-v, n), (1 - _Gloss) * 6, 1);
                color += sky * fresnel * _Shine * lerp(1, paint, 0.3);
                color = MixFog(color, i.fog);
                return half4(color, 1);
            }
            ENDHLSL
        }
        // Throws a shadow like anything else.
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
    FallBack "Universal Render Pipeline/Lit"
}
