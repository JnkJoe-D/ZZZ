Shader "Hidden/Game/CharacterOutline"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        ENDHLSL
        Pass
        {
            Name "VisibleSilhouette"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            struct Surface
            {
                float4 position : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 viewWS : TEXCOORD1;
            };
            Surface Vert(float3 positionOS : POSITION, float3 normalOS : NORMAL)
            {
                Surface o;
                o.position = TransformObjectToHClip(positionOS);
                o.normalWS = TransformObjectToWorldNormal(normalOS);
                o.viewWS = GetWorldSpaceViewDir(TransformObjectToWorld(positionOS));
                return o;
            }
            half4 Frag(Surface input) : SV_Target
            {
                float4 position = input.position;
                float scene = SampleSceneDepth(GetNormalizedScreenSpaceUV(position.xy));
                #if UNITY_REVERSED_Z
                    clip(position.z - scene + 0.000001);
                #else
                    clip(scene - position.z + 0.000001);
                #endif
                float facing = abs(dot(SafeNormalize(input.normalWS), SafeNormalize(input.viewWS)));
                return half4(1, pow(saturate(1 - facing), 2.3), 0, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "OuterEdge"
            Blend SrcAlpha OneMinusSrcAlpha
            ColorMask RGB
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            TEXTURE2D(_ActorOutlineMask);
            SAMPLER(sampler_ActorOutlineMask);
            float4 _ActorOutlinePixel;
            half4 _ActorOutlineTint;
            float4 Vert(uint id : SV_VertexID) : SV_POSITION
            {
                return GetFullScreenTriangleVertexPosition(id);
            }
            half Mask(float2 uv)
            {
                return SAMPLE_TEXTURE2D_LOD(_ActorOutlineMask, sampler_ActorOutlineMask, saturate(uv), 0).r;
            }
            half4 Frag(float4 position : SV_POSITION) : SV_Target
            {
                float2 uv = position.xy * _ActorOutlinePixel.xy;
                half2 surface = SAMPLE_TEXTURE2D_LOD(_ActorOutlineMask, sampler_ActorOutlineMask, uv, 0).rg;
                half inside = surface.r;
                if (inside >= .999h)
                    return half4(_ActorOutlineTint.rgb, saturate(surface.g * _ActorOutlinePixel.w * _ActorOutlineTint.a));
                half edge = 0;
                [unroll] for (int i = 0; i < 12; i++)
                {
                    float angle = i * 0.5235987756;
                    float2 delta = float2(cos(angle), sin(angle)) * _ActorOutlinePixel.xy * _ActorOutlinePixel.z;
                    edge = max(edge, Mask(uv + delta));
                    edge = max(edge, Mask(uv + delta * 0.5));
                }
                return half4(_ActorOutlineTint.rgb, _ActorOutlineTint.a * saturate(edge - inside));
            }
            ENDHLSL
        }
        Pass
        {
            Name "CombatScreen"
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            float4 _CombatScreen;
            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord;
                float2 d = uv - .5;
                float radial = smoothstep(.08, .75, length(d * float2(1.4, 1)));
                float amount = _CombatScreen.w * radial;
                half4 color = 0;
                [unroll] for (int i = 0; i < 5; ++i)
                    color += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv - d * (_CombatScreen.z * amount * i * .25));
                color *= .2h;
                half grey = dot(color.rgb, half3(.2126, .7152, .0722));
                color.rgb = lerp(color.rgb, grey.xxx, _CombatScreen.y * _CombatScreen.w);
                color.rgb *= (1 - amount * _CombatScreen.x) * lerp(half3(1,1,1), half3(.88,.96,1), _CombatScreen.w);
                return color;
            }
            ENDHLSL
        }
        Pass
        {
            Name "SparkBurst"
            ZTest LEqual
            Blend SrcAlpha One
            ColorMask RGB
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex SparkVert
            #pragma fragment SparkFrag
            float4 _OutlineBurst;
            half4 _ActorOutlineTint;
            struct Spark { float4 position : SV_POSITION; float2 uv : TEXCOORD0; };
            Spark SparkVert(uint id : SV_VertexID)
            {
                uint corner = id % 6;
                float2 uv = float2(corner == 1 || corner == 2 || corner == 4 ? 1 : -1,
                                   corner == 2 || corner == 4 || corner == 5 ? 1 : -1);
                float seed = floor(id / 6.0) + 1;
                float angle = seed * 2.39996;
                float speed = frac(seed * .618);
                float t = _OutlineBurst.w;
                float3 ray = normalize(float3(cos(angle), frac(seed * .37) * 2 - 1, sin(angle)));
                float3 sparkPosition = _OutlineBurst.xyz + ray * (.15 + (1 - (1-t)*(1-t)) * (.55 + speed * .95));
                sparkPosition.y -= t * t * .6;
                float3 side = SafeNormalize(cross(ray, GetWorldSpaceViewDir(sparkPosition)));
                sparkPosition += (side * uv.x * .013 + ray * uv.y * .095) * (1 - t);
                Spark o;
                o.position = TransformWorldToHClip(sparkPosition);
                o.uv = uv;
                return o;
            }
            half4 SparkFrag(Spark i) : SV_Target
            {
                return half4(_ActorOutlineTint.rgb * 2, _ActorOutlineTint.a *
                    saturate(1 - dot(i.uv, i.uv)) * (1 - _OutlineBurst.w));
            }
            ENDHLSL
        }
    }
}
