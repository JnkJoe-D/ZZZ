Shader "ZZZ/Preview/QingYiStage"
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
            float arc(float x, float phase)
            {
                float a = x * 15 + phase;
                float b = x * 42 - phase;
                return lerp(hash(floor(a).xx), hash((floor(a)+1).xx), frac(a)) * .067
                     + lerp(hash(floor(b).xx), hash((floor(b)+1).xx), frac(b)) * .02 - .043;
            }

            float flare(float2 p)
            {
                return exp(-42 * length(p)) + exp(-52 * abs(p.x) - 310 * abs(p.y))
                     + exp(-11 * abs(p.x) - 490 * abs(p.y)) + exp(-330 * abs(p.x) - 21 * abs(p.y));
            }

            float4 frag(Varyings i) : SV_Target
            {
                float f = _Seconds * 60;
                float2 p = i.uv * float2(1.77778, 1);
                float3 cyan = float3(.075,.35,1);
                float3 gold = float3(1,.32,.045);
                float2 d = p - float2(.1,-.13);
                float r = length(d);
                float theta = atan2(d.y, d.x + .00001);
                float phase = floor(f * .44);
                if (f >= 153)
                {
                    // 仅预览时标出地面和落点。实战在这一帧交还战斗相机。
                    if (_Overlay > .5) return 0;
                    float3 ray = mul((float3x3)UNITY_MATRIX_I_V,
                        float3(i.uv.x * 2 / UNITY_MATRIX_P._m00, i.uv.y * 2 / abs(UNITY_MATRIX_P._m11), -1));
                    float2 pt = _WorldSpaceCameraPos.xz - ray.xz * _WorldSpaceCameraPos.y / min(ray.y,-.001);
                    float2 edge = abs(frac(pt / 2) - .5) / max(fwidth(pt / 2), .00001);
                    float3 floorColor = float3(.024,.071,.086) + .055 * saturate(1 - min(edge.x,edge.y));
                    float radius = length(pt - float2(0,3.7));
                    float ring = exp(-5 * abs(radius - (f-224)*.31)) * saturate((252-f)/22);
                    return float4(lerp(floorColor + cyan * ring, float3(.012,.048,.074),smoothstep(6,22,radius)),1);
                }

                float rayIndex = floor(theta * 65);
                float speed = hash(float2(rayIndex, 5));
                float beam = pow(saturate(1-abs(frac(theta*65)-.5)*2), 3);
                float burst = smoothstep(94,101,f) * (1-smoothstep(109,118,f));
                float trail = saturate(1-abs(frac(r*.9 - f*.047 + speed)-.5)*6);
                float3 mist = float3(.003,.009,.015) + float3(.022,.084,.132)
                    * exp(-3 * (p.y+.42)*(p.y+.42)) * (.54+.46*smoothstep(38,76,f));
                if (_Overlay < .5)
                {
                    float stripes = sin(theta*19+f*.16)+sin(theta*7-f*.06);
                    mist += (.02+.009*stripes)*exp(-3*r*r)*smoothstep(32,48,f);
                    mist *= 1-.57*smoothstep(.27,1,r);
                    mist += cyan * (beam*speed*.003 + burst * (.72*beam+.19) * trail) * smoothstep(30,48,f);
                    return float4(mist,1);
                }
                if (abs(p.y) > .419) return float4(0,0,0,1);
                // 以拍点控制扫光与电弧，暂停、拖动时间轴时保持确定性。
                float3 light = 0;
                float gaze = smoothstep(20,29,f) * (1-smoothstep(30,33,f));
                float2 eye = float2(lerp(.033,.12,smoothstep(24,30,f)),lerp(.017,-.023,smoothstep(24,30,f)));
                light += gaze * float3(.26,.86,.84) * flare(p-eye);
                float sweep = exp(-.32*(f-46)*(f-46));
                float slash = abs(p.y+.39+.16*p.x-(f-46)*.067);
                light += sweep * (cyan * 2 * exp(-9*slash) + 3 * exp(-80*slash));
                float voltage = smoothstep(36,65,f) * (1-smoothstep(80,95,f));
                float bolt = abs(p.y+.31-.13*sin(p.x*7+phase) - arc(p.x,phase)*1.9);
                light += voltage * (.56+.44*cos(f*1.5)) * saturate(1-abs(p.x-.25))
                    * (cyan*1.4*exp(-36*bolt) + exp(-256*bolt));
                float2 grid = p * float2(15,9) - float2(f*.012,f*.022);
                float2 cell = floor(grid);
                float2 speck = frac(grid)-.2-.6*float2(hash(cell),hash(cell.yx+15));
                float spark = exp(-length(speck * float2(26,58))) * step(.88,hash(cell+17));
                light += (cyan+float3(.1,.1,0)) * spark * (voltage + smoothstep(98,114,f)) * 2;
                light += burst * (cyan+.15) * beam * trail * speed * 1.32 * smoothstep(.07,.54,r);
                float pulse = exp(-.34*(f-103)*(f-103));
                light += pulse * (gold*exp(-8*abs(d.y-.078*p.x))*2.6 + 2*exp(-96*abs(d.y)));
                float shock = exp(-.13*(f-108)*(f-108));
                light += shock*(cyan+.24)*(.54+.12*sin(theta*11)+.13*cos(theta*25)-.32*r+.23*beam);
                // 定势的电弧先游走，随后露出棍身上的金色反光。
                if (f > 106)
                {
                    float lineY = p.y+.042-.38*p.x;
                    float energy = smoothstep(106,113,f)*(1-smoothstep(121,146,f));
                    float lineDist = abs(lineY - arc(p.x,phase)*1.4);
                    light += energy * (.48+.5*sin(14*p.x+phase)) *
                        (cyan*2*exp(-29*lineDist) + exp(-220*lineDist));
                    float glint = smoothstep(111,119,f);
                    light += glint * gold * .97 * exp(-53*abs(lineY)) * saturate(1-abs(p.x-.15)*1.55);
                    light += glint * (gold+.55) * flare(float2(p.x-.72+(f-111)*.043,lineY));
                }
                float alpha = saturate(max(light.x, max(light.y, light.z)));
                float fade = smoothstep(0,16,f);
                return float4(light * fade / max(.001, alpha), 1-(1-alpha)*fade);
            }
            ENDHLSL
        }
    }
}
