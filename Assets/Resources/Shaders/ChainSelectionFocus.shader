Shader "Hidden/ChainAttack/SelectionFocus"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            ZTest Always ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            float4 _ChainFocus;
            half4 Frag(Varyings input) : SV_Target
            {
                float2 center = _ChainFocus.xy;
                #if UNITY_UV_STARTS_AT_TOP
                    center.y = 1 - center.y;
                #endif
                float2 offset = input.texcoord - center;
                float r = length(offset * float2(_ScreenParams.x / _ScreenParams.y, 1));
                float2 uv = input.texcoord - offset * _ChainFocus.z * (1 - smoothstep(.22, .85, r));
                float2 smear = offset * smoothstep(.11, .62, r) * _ChainFocus.w;
                half4 color = 0;
                [unroll] for (int i = 0; i < 8; ++i)
                    color += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv - smear * (i / 7.0));
                return color * .125h;
            }
            ENDHLSL
        }
    }
}
