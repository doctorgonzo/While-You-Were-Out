Shader "Hidden/WhileYouWereOut/NewsOverlay"
{
    Properties { _MainTex ("Picture", 2D) = "black" {} _Overlay ("Overlay", 2D) = "black" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex, _Overlay;

            // The station's lettering on top of the tape, left as sharp as it was drawn.
            float4 frag(v2f_img i) : SV_Target
            {
                float4 o = tex2D(_Overlay, i.uv);
                return float4(lerp(tex2D(_MainTex, i.uv).rgb, o.rgb, o.a), 1);
            }
            ENDHLSL
        }
    }
}
