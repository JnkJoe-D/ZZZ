Shader "UI/ZZZ_QingYiVoltage"
{
    Properties
    {
        [PerRendererData] _MainTex ("Fill Sprite", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _FillAmount ("Voltage", Range(0,1)) = 0
        _PulseHz ("Pulse Frequency", Range(0,4)) = 1.8
        _PulseDepth ("Pulse Depth", Range(0,1)) = 0.2
        _GlowStrength ("Glow", Range(0,1)) = 0.3
        _FlowStrength ("Sweep", Range(0,1)) = 0.5
        _FlowSpeed ("Sweep Speed", Range(0,2)) = 0.6
        [Header(Wave Edge)]
        _WaveSpeed ("Wave Speed", Range(0,50)) = 1.8
        _WaveFreq ("Wave Frequency", Range(0,50)) = 2.1
        _WaveAmp ("Wave Amplitude", Range(0,0.1)) = 0.0115
        _EdgeSlant ("Edge Slant", Range(-2,2)) = 0
        _EdgeWidth ("Edge Width", Range(0.001,0.1)) = 0.0089
        [HDR] _EdgeColor ("Edge Color", Color) = (0.5,1,0.8,0)
        [HideInInspector] _FlashStart ("Ready Time", Float) = -10
        [HideInInspector] _PreviewTime ("Editor Time", Float) = -1

        [HideInInspector] _StencilComp ("Stencil Comparison", Float) = 8
        [HideInInspector] _Stencil ("Stencil ID", Float) = 0
        [HideInInspector] _StencilOp ("Stencil Operation", Float) = 0
        [HideInInspector] _StencilWriteMask ("Stencil Write Mask", Float) = 255
        [HideInInspector] _StencilReadMask ("Stencil Read Mask", Float) = 255
        [HideInInspector] _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        // 依赖完整 0～1 UV。Fill 使用独立 Full Rect Sprite 和 Simple Image。
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "CanUseSpriteAtlas"="False" }
        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            sampler2D _MainTex;
            half4 _Color;
            float4 _ClipRect;
            float _FillAmount, _PulseHz, _PulseDepth, _GlowStrength, _FlowStrength, _FlowSpeed;
            float _WaveSpeed, _WaveFreq, _WaveAmp, _EdgeSlant, _EdgeWidth;
            half4 _EdgeColor;
            float _FlashStart, _PreviewTime;

            struct Vertex
            {
                float4 position : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Interpolator
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 tint : COLOR;
                float2 localPosition : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Interpolator vert(Vertex v)
            {
                Interpolator o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.position = UnityObjectToClipPos(v.position);
                o.localPosition = v.position.xy;
                o.uv = v.uv;
                o.tint = v.color * _Color;
                return o;
            }

            half4 frag(Interpolator i) : SV_Target
            {
                float t = _PreviewTime < 0 ? _Time.y : _PreviewTime;
                float x = i.uv.x;
                float y = (i.uv.y - 0.5) * 4.0;
                float edge = max(fwidth(x), 0.0001);
                // 与 HP、MP 的波动边缘一致。排除上下留给光晕的空间，波形沿实体条的高度采样。
                float barY = saturate(y + 0.5);
                float pad = 0.5 * abs(_EdgeSlant) + _WaveAmp;
                float mapped = lerp(-pad, 1.0 + pad, _FillAmount);
                float damp = smoothstep(0.0, 0.01, _FillAmount) * (1.0 - smoothstep(0.99, 1.0, _FillAmount));
                float wave = sin(barY * _WaveFreq + t * _WaveSpeed) * _WaveAmp * damp;
                float remaining = mapped + wave - (x + (barY - 0.5) * _EdgeSlant);
                float distanceToEnd = min(x, remaining);
                float cover = _FillAmount <= 0 ? 0 : saturate(distanceToEnd / edge + 0.5);
                // 同一张色带只采样一次。24 单位高的画布，中间 6 单位为实体，其余留给柔光。
                half4 texel = tex2D(_MainTex, float2(x, barY));
                float core = saturate((0.5 - abs(y)) / max(fwidth(y), 0.0001) + 0.5);
                float pulse = 0.5 + 0.5 * sin(t * _PulseHz * 6.2831853);
                float elapsed = t - _FlashStart;
                float flash = step(0.0, elapsed) * (1.0 - smoothstep(0.0, 0.18, elapsed));
                float sweepX = frac(t * _FlowSpeed) * 1.6 - 0.3;
                float sweep = _FlowStrength * (1.0 - smoothstep(0.0, 0.22, abs(x - sweepX)));
                float gain = pulse * _PulseDepth + sweep;
                float falloff = 1.0 - smoothstep(0.35, 2.0, abs(y));
                float halo = saturate((_GlowStrength * (0.55 + gain) + flash * 0.42) * falloff * falloff);
                half3 rgb = texel.rgb * (1.0 + gain * 0.5);
                rgb = lerp(rgb, half3(1,1,1), saturate(core * (gain * 0.32 + flash * 0.68)));
                float edgeGlow = 1.0 - smoothstep(0.0, _EdgeWidth, remaining);
                float edgeTail = 1.0 - smoothstep(0.0, _EdgeWidth * 2.5, remaining);
                rgb += _EdgeColor.rgb * _EdgeColor.a * (edgeGlow + edgeTail * 0.3) * damp * core * texel.a;
                // 光晕沿端点衰减。实色条单独裁切，空槽时不留余光。
                float fade = smoothstep(-0.045, 0.045, distanceToEnd) * smoothstep(0.0, 0.045, min(x, 1.0 - x));
                float alpha = _FillAmount <= 0 ? 0 : max(halo * fade, cover * core);
                half4 result = half4(rgb, texel.a * alpha) * i.tint;
                #ifdef UNITY_UI_CLIP_RECT
                result.a *= UnityGet2DClipping(i.localPosition, _ClipRect);
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                clip(result.a - 0.001);
                #endif
                return result;
            }
            ENDCG
        }
    }
}
