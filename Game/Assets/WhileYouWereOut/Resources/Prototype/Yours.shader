// Goes over something that was stolen from you, so it can't be missed.
Shader "WhileYouWereOut/Yours"
{
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" }
        Blend One One ZWrite Off Offset -1, -1
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct Seen { float4 at : SV_POSITION; float3 normal : TEXCOORD0; float3 view : TEXCOORD1; };

            Seen vert(appdata_base v)
            {
                Seen o;
                o.normal = UnityObjectToWorldNormal(v.normal);
                float3 world = mul(unity_ObjectToWorld, v.vertex).xyz + o.normal * 0.004;
                o.view = _WorldSpaceCameraPos - world;
                o.at = mul(UNITY_MATRIX_VP, float4(world, 1));
                return o;
            }

            float4 frag(Seen i) : SV_Target
            {
                float rim = 1 - saturate(dot(normalize(i.normal), normalize(i.view)));
                float pulse = 0.75 + 0.25 * sin(_Time.y * 3);
                return float4(float3(0.12, 1, 0.4) * pulse * (0.22 + 1.1 * rim * rim), 1);
            }
            ENDHLSL
        }
    }
}
