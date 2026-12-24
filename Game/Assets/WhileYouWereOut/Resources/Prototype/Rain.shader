// Rain and its splashes, or snow, around whoever's looking. Rain.cs keeps a picture of how high the highest thing is everywhere nearby,
// and nothing falls past that. So it's dry indoors, and it can be seen through the windows.
Shader "WhileYouWereOut/Rain"
{
    SubShader
    {
        Tags { "Queue" = "Transparent+50" "RenderType" = "Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha ZWrite Off Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "UnityCG.cginc"

            sampler2D_float _Tops;
            sampler2D _Flakes; // two across and two down
            float4 _Middle, _Wind, _Tint; // the middle's w is how wide the picture of the tops is
            float _Clock, _Amount, _Snow;

            struct Piece { float4 seed : POSITION; float4 corner : TEXCOORD0; }; // corner's z is 0 for a drop and 1 for a splash, and w is when it joins in
            struct Seen { float4 at : SV_POSITION; float2 uv : TEXCOORD0; float3 look : TEXCOORD1; };

            float TopAt(float2 at) { return tex2Dlod(_Tops, float4(frac(at / _Middle.w), 0, 0)).r; }
            float2 Around(float2 at, float wide) { return (frac((at - _Middle.xz) / wide + 0.5) - 0.5) * wide + _Middle.xz; }

            Seen vert(Piece v)
            {
                Seen o;
                o.uv = v.corner.xy;
                float3 world = 0;
                float fade = 0;
                if (v.corner.w < _Amount)
                {
                    if (_Snow > 0.5)
                    {
                        // Down slowly, and from side to side on the way. Splashes sit it out.
                        const float wide = 24, high = 13;
                        float own = frac(v.seed.x * 57.3 + v.seed.z * 13.1), speed = 0.9 + 0.7 * own;
                        float fallen = frac(v.seed.y + _Clock * speed / high), y = _Middle.y + high * 0.6 - fallen * high;
                        float2 sway = float2(sin(_Clock * (0.7 + own) + own * 40), cos(_Clock * (0.9 - 0.4 * own) + own * 23)) * 0.22;
                        float2 xz = Around(v.seed.xz * wide + _Wind.xz * fallen * high / speed + sway, wide);
                        world = float3(xz.x, y, xz.y);
                        float3 eye = world - _WorldSpaceCameraPos;
                        float away = length(eye);
                        if (v.corner.z < 0.5 && y > TopAt(xz)) fade = saturate((wide * 0.5 - length(xz - _Middle.xz)) / 3) * saturate((away - 0.4) * 1.5);
                        float size = 0.014 + 0.014 * frac(own * 7.7), shown = max(size, away * 1.3 / (_ScreenParams.y * abs(UNITY_MATRIX_P._m11)));
                        float3 side = normalize(cross(float3(0, 1, 0), eye) + 1e-5), up = normalize(cross(eye, side));
                        world += (side * v.corner.x + up * (v.corner.y * 2 - 1)) * shown;
                        fade *= lerp(0.4, 1, size / shown);
                        o.uv = (float2(v.corner.x * 0.5 + 0.5, v.corner.y) + floor(frac(own * float2(13.7, 31.3)) * 2)) * 0.5;
                    }
                    else if (v.corner.z < 0.5)
                    {
                        const float wide = 28, high = 15;
                        float speed = 8.5 + 2.5 * frac(v.seed.x * 57.3 + v.seed.z * 13.1);
                        float fallen = frac(v.seed.y + _Clock * speed / high);
                        float y = _Middle.y + high * 0.6 - fallen * high;
                        float2 xz = Around(v.seed.xz * wide + _Wind.xz * fallen * high / speed, wide);
                        world = float3(xz.x, y, xz.y);
                        float3 eye = world - _WorldSpaceCameraPos;
                        float away = length(eye);
                        if (y > TopAt(xz)) fade = saturate((wide * 0.5 - length(xz - _Middle.xz)) / 4) * saturate((away - 0.5) * 1.5);
                        float3 falls = normalize(float3(_Wind.x, -speed, _Wind.z));
                        float3 side = normalize(cross(falls, eye) + 1e-5);
                        // Never thinner than a pixel, and fainter instead, or it would twinkle.
                        float thin = 0.0035, shown = max(thin, away * 1.1 / (_ScreenParams.y * UNITY_MATRIX_P._m11) * sign(UNITY_MATRIX_P._m11));
                        world += side * v.corner.x * shown - falls * v.corner.y * 0.42;
                        fade *= lerp(0.45, 1, thin / shown);
                    }
                    else
                    {
                        const float wide = 18;
                        float turn = _Clock * 2.6 + v.seed.y, age = frac(turn), n = floor(turn);
                        float2 xz = Around(frac(v.seed.xz + n * float2(0.7549, 0.5698)) * wide, wide);
                        float top = TopAt(xz);
                        float size = 0.008 + 0.038 * age;
                        world = float3(xz.x + v.corner.x * size, top + 0.02, xz.y + (v.corner.y * 2 - 1) * size);
                        fade = (1 - age) * 0.65 * saturate((wide * 0.5 - length(xz - _Middle.xz)) / 3) * (top > _Middle.y - 12);
                    }
                }
                o.look = float3(fade, v.corner.z, _Snow);
                o.at = fade > 0.001 ? mul(UNITY_MATRIX_VP, float4(world, 1)) : float4(0, 0, -10, 1);
                return o;
            }

            float4 frag(Seen i) : SV_Target
            {
                float a;
                if (i.look.z > 0.5) a = tex2D(_Flakes, i.uv).a;
                else if (i.look.y < 0.5) a = (1 - i.uv.x * i.uv.x) * sin(saturate(i.uv.y) * 3.14159);
                else
                {
                    float r = length(float2(i.uv.x, i.uv.y * 2 - 1));
                    a = saturate(1 - abs(r - 0.75) * 5);
                }
                return float4(_Tint.rgb, _Tint.a * a * i.look.x);
            }
            ENDHLSL
        }
    }
}
