Shader "UI/ChainAttack/Switch"
{
    Properties
    {
        [PerRendererData] _MainTex ("Switch", 2D) = "white" {}
        _Foreground ("Foreground", 2D) = "black" {}
        _Age ("Age", Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "CanUseSpriteAtlas"="False" }
        Pass
        {
            ZWrite Off ZTest Always Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct v2f
            {
                float4 vertex : SV_POSITION;
                float4 screen : TEXCOORD0;
                float2 uv : TEXCOORD1;
                fixed4 color : COLOR;
            };
            sampler2D _MainTex;
            sampler2D _Foreground;
            float _Age;
            float4 _ChainFocus;
            v2f vert(appdata_full v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.screen = ComputeScreenPos(o.vertex);
                o.uv = v.texcoord.xy;
                o.color = v.color;
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float2 uv = i.screen.xy / i.screen.w;
                float2 offset = uv - _ChainFocus.xy;
                float r = length(offset * float2(_ScreenParams.x / _ScreenParams.y, 1));
                uv -= offset * _ChainFocus.z * (1 - smoothstep(.22, .85, r));
                float visible = 1 - tex2D(_Foreground, uv).r;
                fixed4 letter = tex2D(_MainTex, i.uv);
                float flash = max(saturate(1 - _Age * 25), saturate(1 - abs(_Age - .14) * 16));
                float2 shift = float2(.014 * flash, 0);
                float cyan = saturate(tex2D(_MainTex, i.uv - shift).a - letter.a);
                float gold = saturate(tex2D(_MainTex, i.uv + shift).a - letter.a);
                float3 tint = lerp(letter.rgb, float3(1, .75, .26), flash * .55);
                tint = lerp(tint, float3(.06, .97, 1), saturate(cyan * 2));
                tint = lerp(tint, float3(1, .44, .06), saturate(gold * 2));
                float alpha = letter.a * (.23 + .6 * flash) + (cyan + gold) * flash;
                return fixed4(tint, saturate(alpha) * visible) * i.color;
            }
            ENDCG
        }
    }
}
