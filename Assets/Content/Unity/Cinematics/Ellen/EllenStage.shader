Shader "ZZZ/Preview/EllenStage"
{
    Properties
    {
        _Seconds ("Timeline seconds", Float) = -1
        _Overlay ("Overlay", Float) = 0
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _Seconds, _Overlay;
            struct Input { float4 vertex : POSITION; };
            struct Varyings { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings vert(Input v)
            {
                Varyings o;
                o.pos = float4(v.vertex.xy * 2, 0.5, 1);
                o.pos.y *= _ProjectionParams.x;
                o.uv = v.vertex.xy;
                return o;
            }
            float hash(float2 p)
            {
                return frac(sin(dot(p, float2(91.3, 21.7))) * 4531.7);
            }
            float4 frag(Varyings i) : SV_Target
            {
                float t = _Seconds;
                float2 p = i.uv * float2(1.77778, 1);
                float2 center = float2(.22 * cos(t * 4), .12 + .18 * sin(t * 3));
                center = lerp(center, float2(.18,.24), smoothstep(2.14,2.38,t));
                float2 d = p - center;
                float r = length(d);
                float3 ice = float3(.18,.52,1);
                float shade = smoothstep(.35,1.08,length(p));
                if (_Overlay < .5)
                {
                    if (t >= 2.9)
                    {
                        // 落地后的空间标尺。按相机射线投射在世界地面上。
                        float3 ray = mul((float3x3)UNITY_MATRIX_I_V,
                            float3(i.uv.x * 2 / UNITY_MATRIX_P._m00, i.uv.y * 2 / abs(UNITY_MATRIX_P._m11), -1));
                        float2 pt = _WorldSpaceCameraPos.xz - ray.xz * _WorldSpaceCameraPos.y / min(ray.y,-.001);
                        float dist = length(pt);
                        float2 edge = abs(frac(pt / 2) - .5) / max(fwidth(pt / 2), .00001);
                        float grid = saturate(1 - min(edge.x,edge.y));
                        float ring = 1 - smoothstep(0,.028,abs(dist-2.8));
                        float3 floorColor = float3(.038,.087,.109) + .062 * exp(-.07 * dist * dist);
                        floorColor += (.048 * grid + .23 * ring) * float3(.3,.83,1);
                        return float4(lerp(floorColor,float3(.042,.107,.162),smoothstep(6,22,dist)),1);
                    }
                    float3 bg = float3(.009,.021,.042);
                    float glow = exp(-7*r*r);
                    bg += ice * glow * (.14 + .5 * smoothstep(2.28,2.42,t));
                    bg += float3(.21,.009,.022) * exp(-8 * length(p+float2(.48,-.32)) - 4*t);
                    float2 star = (p + float2(.06,.03)*t) * 17;
                    float seed = hash(floor(star));
                    bg += ice * step(.79,seed) * exp(-24*length(frac(star)-.5)) * (.7+.3*sin(t*5+seed*60));
                    float angle = atan2(d.y,d.x);
                    float streak = pow(abs(sin(angle*53 + 2*sin(angle*27))),32);
                    bg += ice * .04 * streak * smoothstep(.23,.74,r) * smoothstep(1,1.3,t);
                    return float4(bg * (1 - shade*.66),1);
                }

                if (t < 0 || t > 3.31) return 0;
                if (t >= 2.9)
                {
                    // 起手和主段的骨盆高度存在跳变，切远景后以一道斜向光迹提示入画方向。
                    float k = saturate((t-2.9)/.19);
                    float2 tip = float2(-.26 + .155*k, .32 - .49*k);
                    float2 v = p - tip;
                    float trail = abs(v.x + .31*v.y);
                    float amount = exp(-trail*42) * smoothstep(-.07,.03,v.y) * (1-smoothstep(3.04,3.16,t));
                    float glow = exp(-length(v)*17)*(1-smoothstep(3.06,3.22,t));
                    float ripple = abs(length(v*float2(1,3.6)) - max(0,t-3.08)*2.3);
                    float pulse = exp(-ripple*100)*smoothstep(3.07,3.105,t)*(1-smoothstep(3.12,3.31,t));
                    return float4(.54,.91,1,saturate(.76*amount + glow + .64*pulse));
                }
                if (abs(p.y) > .417) return float4(0,0,0,1);
                // 特效占屏窗口独立于相机曲线，只模拟遮挡节奏。
                if (t >= 2 && t < 2.4)
                {
                    float2 a = p - float2(.17,.04);
                    float u = (t-2)*2.5;
                    float rad = length(a);
                    float zig = abs(a.y - .23*a.x - .118*(abs(frac(a.x*5)-.5)*2-.5));
                    float teeth = exp(-zig*95)*smoothstep(0,.16,.57-abs(a.x));
                    float rays = pow(abs(sin(atan2(a.y,a.x)*43)),5);
                    float crossLight = exp(-abs(a.x*a.y)*950 - rad*6);
                    float wave = 1 - smoothstep(.015,.105,abs(rad - (u-.42)*2 + .04*rays));
                    float fade = exp(-24*u) + exp(-32*(1-u));
                    float light = (1-smoothstep(.31,.48,u))*teeth + wave*.78 + crossLight*smoothstep(.38,.7,u);
                    return float4(float3(.005,.012,.027) + ice * (light * 1.65 + fade*1.45), .98);
                }
                float blue = smoothstep(1.02,1.25,t)*(1-smoothstep(2.35,2.76,t));
                return float4(.034,.096,.18, .035+.19*blue+.23*shade);
            }
            ENDHLSL
        }
    }
}
