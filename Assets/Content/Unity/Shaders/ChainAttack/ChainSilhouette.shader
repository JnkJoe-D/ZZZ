Shader "Hidden/ChainAttack/Silhouette"
{
    SubShader
    {
        Pass
        {
            ZWrite Off ZTest Always Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4x4 _ChainVP;
            float4 vert(float4 vertex : POSITION) : SV_POSITION
            {
                return mul(_ChainVP, mul(unity_ObjectToWorld, vertex));
            }
            fixed4 frag() : SV_Target { return 1; }
            ENDCG
        }
    }
}
