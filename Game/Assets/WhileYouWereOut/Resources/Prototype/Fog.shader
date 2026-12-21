// Gas and smoke, as something you're standing in. It's drawn as the inside of a box round the whole house, and looks along each pixel's
// line of sight through it, as far as whatever's in the way. How full each tile is comes from Fog.cs, in _Fill: red for gas, green for
// smoke. Moving noise makes it billow, and the room lamps and the headlamp light it up, so a beam shows where it cuts through.
Shader "WhileYouWereOut/Fog"
{
    SubShader
    {
        Tags { "Queue" = "Transparent+40" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Blend One OneMinusSrcAlpha ZWrite Off ZTest Always Cull Front
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "UnityCG.cginc"

            sampler3D _Fill;
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            float4 _Low, _Size;        // the box, in the house's own space: its low corner, and how big it is
            float4 _Stories;           // x: stories in _Fill, y: how high one is
            float4 _Ambient;
            float4 _LampAt, _LampWay;  // the headlamp, in the house's space. _LampAt.w is 1 when it's on, _LampWay.w is the cosine at its rim
            float4 _LampColor;
            float4 _Lights[8];         // room lamps: xyz where, w how far they reach. 0 for none
            float4 _LightColors[8];
            float _Clock;
            float4 _StirA[16], _StirB[16]; // things pushed through it: a capsule from A to B, A.w its radius, B.w how hard, 0 for none

            struct Seen
            {
                float4 at : SV_POSITION;
                float3 local : TEXCOORD0;
                float4 screen : TEXCOORD1;
            };

            Seen vert(float4 v : POSITION)
            {
                Seen o;
                o.at = UnityObjectToClipPos(v);
                o.local = v.xyz;
                o.screen = ComputeScreenPos(o.at);
                return o;
            }

            // Value noise, from a hash, so there's no texture to ship.
            float Hash(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float Noise(float3 x)
            {
                float3 i = floor(x), f = frac(x);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(lerp(Hash(i + float3(0, 0, 0)), Hash(i + float3(1, 0, 0)), f.x),
                                 lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x), f.y),
                            lerp(lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x),
                                 lerp(Hash(i + float3(0, 1, 1)), Hash(i + float3(1, 1, 1)), f.x), f.y), f.z);
            }

            // Big slow rolls, with smaller curls carried along on them.
            float Billow(float3 p, float rise)
            {
                float t = _Clock;
                float3 warp = float3(Noise(p * 0.35 + float3(0, t * 0.05, 0)), Noise(p * 0.35 + float3(5.2, t * 0.04, 1.3)), Noise(p * 0.35 + float3(2.7, -t * 0.05, 7.1)));
                float3 q = p + (warp - 0.5) * 1.6 + float3(t * 0.06, -t * rise, t * 0.04);
                float n = Noise(q * 0.9) * 0.55 + Noise(q * 2.1 + 3.1) * 0.3 + Noise(q * 4.7 + 7.7) * 0.15;
                return n;
            }

            // How much light is thrown on toward the eye, rather than back the way it came.
            float Forward(float cosine, float g)
            {
                float g2 = g * g;
                return (1 - g2) / (12.566 * pow(max(1e-3, 1 + g2 - 2 * g * cosine), 1.5));
            }

            float3 FillAt(float3 p)
            {
                // Two layers to a story, so nothing leaks through a floor into the one above.
                float story = clamp(floor(p.y / _Stories.y), 0, _Stories.x - 1);
                float within = saturate(p.y / _Stories.y - story);
                float3 uvw = float3((p.x - _Low.x) / _Size.x, (story * 2 + 0.5 + within) / (_Stories.x * 2), (p.z - _Low.z) / _Size.z);
                return tex3Dlod(_Fill, float4(uvw, 0)).rgb; // b is how far in from its edge, out of the last 0.7 m
            }

            float4 frag(Seen i) : SV_Target
            {
                float3 eye = mul(unity_WorldToObject, float4(_WorldSpaceCameraPos, 1)).xyz;
                float3 way = normalize(i.local - eye);

                // Where the line of sight is inside the box.
                float3 low = _Low.xyz, high = _Low.xyz + _Size.xyz;
                float3 a = (low - eye) / way, b = (high - eye) / way;
                float3 near3 = min(a, b), far3 = max(a, b);
                float from = max(0, max(near3.x, max(near3.y, near3.z))), to = min(far3.x, min(far3.y, far3.z));

                // And no further than whatever's in the way.
                float2 uv = i.screen.xy / i.screen.w;
                float depth = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, uv));
                float3 worldWay = normalize(mul((float3x3)unity_ObjectToWorld, way));
                float scale = length(mul((float3x3)unity_ObjectToWorld, way));
                float ahead = dot(worldWay, -UNITY_MATRIX_V[2].xyz);
                to = min(to, depth / max(1e-3, ahead) / scale);
                if (to <= from) discard;

                const int Steps = 48;
                float step = (to - from) / Steps;
                // A different start for each pixel hides the steps; the eye smooths it out.
                float jitter = frac(52.9829189 * frac(dot(i.at.xy, float2(0.06711056, 0.00583715))));
                float t = from + step * jitter;

                // Which stirs this line of sight even goes near, so the rest cost nothing.
                uint near = 0;
                for (int k = 0; k < 16; k++)
                {
                    if (_StirB[k].w < 0.001) continue;
                    float3 middle = (_StirA[k].xyz + _StirB[k].xyz) * 0.5;
                    float reach = _StirA[k].w * 2.2 + length(_StirB[k].xyz - _StirA[k].xyz) * 0.5;
                    float along = clamp(dot(middle - eye, way), from, to);
                    if (length(eye + way * along - middle) < reach) near |= 1u << k;
                }

                float3 light = 0;
                float through = 1;
                float lampOn = _LampAt.w;
                for (int s = 0; s < Steps && through > 0.01; s++, t += step)
                {
                    float3 p = eye + way * t;
                    float3 fill = FillAt(p);
                    if (fill.r + fill.g < 0.004) continue;
                    float height = frac(p.y / _Stories.y);

                    // Pushed aside where something went through, and swirled round it.
                    float carve = 0;
                    float3 swirl = 0;
                    for (int k = 0; k < 16; k++)
                    {
                        if ((near & (1u << k)) == 0) continue;
                        float3 start = _StirA[k].xyz, ab = _StirB[k].xyz - start;
                        float lengthSq = dot(ab, ab);
                        float3 closest = start + ab * (lengthSq > 1e-4 ? saturate(dot(p - start, ab) / lengthSq) : 0);
                        float3 off = p - closest;
                        float r = _StirA[k].w;
                        float w = _StirB[k].w * exp(-dot(off, off) / (r * r));
                        carve += w;
                        float3 axis = lengthSq > 1e-4 ? ab * rsqrt(lengthSq) : float3(0, 1, 0);
                        swirl += cross(axis, off) * w;
                    }
                    float3 q = p + swirl * 0.7;

                    // Smoke fills the room top to bottom, thick and white. Gas hangs low and thin, and sickly green.
                    // Both thin out to ragged edges, eaten away by the same noise that rolls them.
                    float smokeNoise = Billow(q * 1.1, 0.08), gasNoise = Billow(q * 0.8 + 11.0, -0.03);
                    float smokeEdge = smoothstep(0, 1, fill.b * 1.15 + (smokeNoise - 0.55) * 0.8);
                    float gasEdge = smoothstep(0, 1, fill.b * 1.15 + (gasNoise - 0.5) * 0.9);
                    float keep = saturate(1 - carve);
                    keep *= keep;
                    float smoke = fill.g * saturate(smokeNoise * 1.6 - 0.15) * lerp(1.15, 0.8, height) * smokeEdge * keep;
                    float gas = fill.r * saturate(gasNoise * 1.7 - 0.35) * saturate(1.25 - height * 1.1) * gasEdge * keep;
                    float thick = smoke * 2.6 + gas * 0.9;
                    if (thick < 1e-3) continue;

                    float3 color = (smoke * float3(0.86, 0.87, 0.9) * 2.6 + gas * float3(0.5, 0.78, 0.16) * 0.9) / thick;
                    float3 lit = _Ambient.rgb * 1.6 + gas / thick * float3(0.05, 0.09, 0.01); // gas has a faint glow of its own, in the dark

                    for (int l = 0; l < 8; l++)
                    {
                        float4 lamp = _Lights[l];
                        if (lamp.w <= 0) continue;
                        float3 toLamp = lamp.xyz - p;
                        float d2 = dot(toLamp, toLamp);
                        float fade = saturate(1 - d2 / (lamp.w * lamp.w));
                        lit += _LightColors[l].rgb * fade * fade * (0.35 + Forward(dot(normalize(toLamp), -way), 0.45) * 3);
                    }
                    if (lampOn > 0)
                    {
                        float3 fromLamp = p - _LampAt.xyz;
                        float d = length(fromLamp);
                        float3 beam = fromLamp / max(d, 1e-3);
                        float cone = smoothstep(_LampWay.w, lerp(_LampWay.w, 1, 0.55), dot(beam, _LampWay.xyz));
                        lit += _LampColor.rgb * cone / (1 + d * d * 0.18) * (0.25 + Forward(dot(beam, way), 0.7) * 6);
                    }

                    float stepThrough = exp(-thick * step);
                    // What's thrown back in this step, scaled so a thin layer and a thick one come out the right brightness.
                    light += through * (1 - stepThrough) * color * lit;
                    through *= stepThrough;
                }
                return float4(light, 1 - through);
            }
            ENDHLSL
        }
    }
}
