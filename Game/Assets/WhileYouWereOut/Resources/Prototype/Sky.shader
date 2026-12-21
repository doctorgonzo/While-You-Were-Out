// The sky over the street: a gradient that meets the fog at the horizon, and clouds that drift with the wind. Sky.cs sets the
// colors for the hour, so the clouds go gold at dusk and dark at night, and there are more of them, grayer, when it rains.
// The clouds are made up as they're drawn, from noise, on a ceiling high over everything, so they cost nothing but the pixels.
Shader "WhileYouWereOut/Sky"
{
    Properties
    {
        _Horizon ("Horizon", Color) = (0.55, 0.7, 0.83, 1)
        _Zenith ("Overhead", Color) = (0.3, 0.48, 0.72, 1)
        _CloudLit ("Cloud, sunny side", Color) = (1, 1, 1, 1)
        _CloudShade ("Cloud, underneath", Color) = (0.6, 0.64, 0.7, 1)
        _SunDir ("Toward the sun", Vector) = (0.3, 0.6, 0.2, 0)
        _SunColor ("Sun", Color) = (1, 0.95, 0.85, 1)
        _Cover ("How much is cloud", Range(0, 1)) = 0.45
        _Wind ("Wind, xz", Vector) = (0.012, 0, 0.005, 0)
        _Stars ("Stars", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "UnityCG.cginc"

            float4 _Horizon, _Zenith, _CloudLit, _CloudShade, _SunDir, _SunColor, _Wind;
            float _Cover, _Stars;

            struct Piece { float4 at : POSITION; };
            struct Seen { float4 at : SV_POSITION; float3 look : TEXCOORD0; };

            Seen vert(Piece v)
            {
                Seen o;
                o.at = UnityObjectToClipPos(v.at);
                o.look = v.at.xyz;
                return o;
            }

            float Hash(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }

            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                float2 u = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), u.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), u.x), u.y);
            }

            // Bumps on bumps: big soft shapes with ragged edges.
            float Billows(float2 p)
            {
                float sum = 0, size = 0.5;
                float2x2 turn = float2x2(1.6, 1.2, -1.2, 1.6);
                for (int i = 0; i < 5; i++) { sum += size * Noise(p); p = mul(turn, p); size *= 0.5; }
                return sum;
            }

            float4 frag(Seen i) : SV_Target
            {
                float3 look = normalize(i.look);
                float up = look.y;
                float3 sky = lerp(_Horizon.rgb, _Zenith.rgb, pow(saturate(up), 0.55));
                // A brighter haze toward the sun.
                float toSun = saturate(dot(look, normalize(_SunDir.xyz)));
                sky += _SunColor.rgb * pow(toSun, 8) * 0.25 * saturate(_SunDir.y + 0.3);

                if (up > 0.01)
                {
                    // Where the look meets a flat ceiling of cloud. Near the horizon that's far away, so the clouds get small and thin out.
                    float2 at = look.xz / (up + 0.22) * 2.6; // the higher the ceiling, the smaller the clouds look
                    float t = _Time.y;
                    float big = Billows(at + _Wind.xz * t * 5);
                    float wisps = Billows(at * 2.3 + _Wind.xz * t * 9 + 17.3);
                    float cloud = big * 0.75 + wisps * 0.35;
                    float edge = 1.05 - _Cover * 0.75;
                    float thick = smoothstep(edge - 0.12, edge + 0.22, cloud);
                    // Lit from the sun's side: the shapes are a little brighter where the noise climbs toward it.
                    float lit = saturate(0.55 + (Billows(at + _Wind.xz * t * 5 + normalize(_SunDir.xz + 1e-4) * 0.08) - big) * -6);
                    float3 color = lerp(_CloudShade.rgb, _CloudLit.rgb, lit * 0.8 + 0.2 * (1 - thick));
                    color += _SunColor.rgb * pow(toSun, 3) * 0.35 * (1 - thick) * saturate(_SunDir.y + 0.3); // a bright rim near the sun
                    float fade = smoothstep(0.0, 0.25, up); // into the haze at the horizon
                    sky = lerp(sky, color, thick * fade * 0.92);

                    // Stars where it's clear.
                    float2 grid = look.xz / (up + 0.3) * 160;
                    float star = step(0.9975, Hash(floor(grid))) * (0.6 + 0.4 * sin(t * 2 + Hash(floor(grid) + 3) * 40));
                    sky += star * _Stars * (1 - thick) * smoothstep(0.05, 0.3, up);
                }
                return float4(sky, 1);
            }
            ENDHLSL
        }
    }
}
