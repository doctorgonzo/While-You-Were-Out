// Water on a camera's lens. WetLens.cs decides where the drops go. The first pass keeps how deep the water is, the second
// adds the drops that are on the move, and the third looks through it all. Lengths are in screen heights.
Shader "Hidden/WhileYouWereOut/WetLens"
{
    Properties { _MainTex ("Water so far", 2D) = "black" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always

        Pass
        {
            Name "Land, run and dry"
            HLSLPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D_float _MainTex;
            float4 _Stamps[64], _Shape;
            int _StampCount;
            float _Dried;

            float4 frag(v2f_img i) : SV_Target
            {
                float2 p = i.uv * _Shape.xy;
                float deep = max(0, tex2D(_MainTex, i.uv).r - _Dried);
                for (int n = 0; n < _StampCount; n++)
                {
                    float4 s = _Stamps[n];
                    float2 off = p - s.xy;
                    if (dot(off, off) > s.z * s.z * 1.7) continue;
                    float d = length(off) / s.z;
                    if (s.w < 0.5)
                    {
                        // No two are quite round.
                        float turn = atan2(off.y, off.x), odd = s.x * 91.7 + s.y * 57.3;
                        d *= 1 + 0.1 * sin(2 * turn + odd) + 0.06 * sin(3 * turn + odd * 1.7);
                        deep = max(deep, s.z * saturate(1 - d * d));
                        continue;
                    }
                    float x = off.x / (s.z * 0.6);
                    float left = s.w < 1.5 ? s.z * 0.3 * saturate(1 - x * x) * (0.82 + 0.12 * sin(p.y * 47 + s.x * 9) + 0.06 * sin(p.y * 110 + s.x * 23)) : 0;
                    deep = lerp(deep, left, smoothstep(1, 0.7, d));
                }
                return deep;
            }
            ENDHLSL
        }

        Pass
        {
            Name "With the running drops"
            HLSLPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D_float _MainTex;
            float4 _Runners[24], _Shape;
            int _RunnerCount;

            float4 frag(v2f_img i) : SV_Target
            {
                float2 p = i.uv * _Shape.xy;
                float deep = tex2D(_MainTex, i.uv).r;
                for (int n = 0; n < _RunnerCount; n++)
                {
                    float4 s = _Runners[n];
                    float2 off = (p - s.xy) / s.z;
                    if (abs(off.x) > 1.2 || off.y < -1.2 || off.y > 4) continue;
                    // Fat at the bottom, and drawn out to a tail above. More so the faster it goes.
                    float tail = 1.25 + 1.6 * s.w;
                    if (off.y > 0)
                    {
                        float along = off.y / tail;
                        off.x *= 1 + 0.9 * along * along;
                        off.y /= tail;
                    }
                    float drop = s.z * 1.1 * saturate(1 - dot(off, off)), k = 0.004;
                    if (drop <= 0) continue;
                    float mix = saturate(0.5 + 0.5 * (drop - deep) / k);
                    deep = max(deep, lerp(deep, drop, mix) + k * mix * (1 - mix) * saturate(drop / k)); // they pull together where they touch
                }
                return deep;
            }
            ENDHLSL
        }

        Pass
        {
            Name "Look through it"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            TEXTURE2D_FLOAT(_Water);
            float4 _Shape;
            float _Gone, _Film;

            float Deep(float2 uv) { return SAMPLE_TEXTURE2D_LOD(_Water, sampler_LinearClamp, uv, 0).r; }
            float3 See(float2 uv) { return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0).rgb; }

            float4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 uv = i.texcoord, toUv = 1 / _Shape.xy;
                float dry = _Gone * 0.03; // at the end, every drop shrinks away from its edge
                float e = _Shape.z * 1.25;
                float2 ex = float2(e, 0) * toUv, ey = float2(0, e) * toUv;
                float deep = Deep(uv) * 0.4 + (Deep(uv + ex) + Deep(uv - ex) + Deep(uv + ey) + Deep(uv - ey)) * 0.15 - dry;
                float2 slope = float2(Deep(uv + ex) - Deep(uv - ex), Deep(uv + ey) - Deep(uv - ey)) / (2 * e);

                // The glass between the drops has a film on it: everything swims a little, and it's soft.
                float film = _Film * (1 - _Gone);
                float2 p = uv * _Shape.xy;
                float2 swim = float2(sin(p.y * 23 + sin(p.x * 17) * 2), sin(p.x * 19 + sin(p.y * 13) * 2)) * 0.0022 * film * toUv;
                float3 behind = See(uv + swim);
                float soft = 0.0065 * film;
                for (int n = 0; n < 8; n++)
                {
                    float2 way;
                    sincos(n * 2.39996, way.y, way.x);
                    behind += See(uv + swim + way * soft * sqrt((n + 0.5) / 8) * toUv);
                }
                behind /= 9;

                // A drop's a tiny wide lens, so it shows the whole view, small and upside down.
                float bent = min(length(slope), 2.2);
                float2 way = length(slope) > 1e-4 ? normalize(slope) : 0;
                float2 at = uv + way * bent * 0.075 * toUv;
                at = 1 - abs(1 - abs(at)); // past the edge, it folds back
                float3 inside = (See(at) * 2 + See(at + ex * 2) + See(at - ex * 2) + See(at + ey * 2) + See(at - ey * 2)) / 6;

                float3 up = normalize(float3(-slope * 0.9, 1));
                float glint = pow(saturate(dot(up, normalize(float3(-0.45, 0.75, 0.6)))), 60);
                float3 sky = See(float2(uv.x, lerp(uv.y, 1, 0.7))); // what there is to glint with, so they don't glow at night
                inside *= lerp(1.08, 0.5, smoothstep(0.9, 2.1, bent) * saturate(0.75 + up.y * 0.5));
                // Lit from above, a drop is dark at the top and bright at the bottom.
                inside *= 1 - 0.38 * clamp(up.y * 1.5, -1, 1) * smoothstep(0.3, 1.6, bent);
                inside += glint * (sky + inside) * 0.8;

                return float4(lerp(behind, inside, smoothstep(0.0006, 0.0026, deep)), 1);
            }
            ENDHLSL
        }
    }
}
