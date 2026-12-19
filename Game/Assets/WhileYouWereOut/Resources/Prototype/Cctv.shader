Shader "Hidden/WhileYouWereOut/Cctv"
{
    Properties { _MainTex ("Picture", 2D) = "black" {} _Static ("Static", Range(0, 1)) = 0 }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float _Static, _Clock, _Gain;

            float Noise(float2 p) { return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453); }

            float4 frag(v2f_img i) : SV_Target
            {
                float2 uv = i.uv;
                float tick = fmod(floor(_Clock * 24), 997);
                uv.x += (Noise(float2(floor(uv.y * 240), tick)) - 0.5) * 0.003;
                float3 c = tex2D(_MainTex, uv).rgb;
                float grey = dot(c, float3(0.35, 0.5, 0.15));
                c = lerp(c, grey.xxx * float3(0.86, 1.0, 0.92), 0.75);
                c = pow(saturate(c * _Gain), 0.8);
                float grain = Noise(floor(i.uv * float2(320, 240)) + tick * 0.37);
                c += (grain - 0.5) * 0.06;
                c = lerp(c, grain.xxx * 0.5, _Static);
                c *= 0.88 + 0.12 * sin(i.uv.y * 240 * 6.2832);
                float2 edge = i.uv - 0.5;
                c *= 1 - dot(edge, edge) * 0.8;
                return float4(saturate(c), 1);
            }
            ENDHLSL
        }
    }
}
