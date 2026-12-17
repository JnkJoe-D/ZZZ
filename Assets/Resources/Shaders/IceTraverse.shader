Shader "ZZZ/Effects/IceTraverse"
{
    Properties
    {
        _Progress ("Progress", Range(0,1)) = 0
        _Ghost ("Afterimage", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent+10" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Progress;
                float _Ghost;
            CBUFFER_END
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 ws : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
            };
            Varyings Vert(float4 vertex : POSITION, float3 normal : NORMAL, float2 uv : TEXCOORD0)
            {
                Varyings o;
                o.ws = TransformObjectToWorld(vertex.xyz);
                o.positionCS = TransformWorldToHClip(o.ws);
                o.uv = uv;
                o.normalWS = TransformObjectToWorldNormal(normal);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float t = _Progress;
                if (_Ghost > .5)
                {
                    float edge = 1 - saturate(abs(dot(normalize(i.normalWS), GetWorldSpaceNormalizeViewDir(i.ws))));
                    float shards = frac(sin(floor(i.ws.y * 42) * 67.73) * 1453.1);
                    clip(shards + .12 - 2.7 * t);
                    return half4(.22, .76, 1, (.08 + .48 * edge * edge) * saturate(1 - t * 2.5));
                }
                float x = i.uv.x;
                float y = i.uv.y * 2 - 1;
                float k = y - .15 * sin(x * 4.4 + t * 3);
                float core = exp2(-abs(k) * 46);
                float glint = exp2(-abs(k - .44 + .6*x) * 58) + exp2(-abs(k + .58 - .7*x) * 72);
                float pulse = pow(saturate(.5 + .5 * cos(18.85*t - x*4)), 4);
                float glow = exp2(-k*k * 11);
                float envelope = smoothstep(0, .24, x) * (1 - smoothstep(.87, 1, x)) * (1 - smoothstep(.82, 1, t));
                return half4(half3(.04,.42,1) + half3(.86,.65,.35) * (core + glint),
                    saturate((core + glint*.8 + glow*(.29 + .55*pulse)) * envelope));
            }
            ENDHLSL
        }
    }
}
