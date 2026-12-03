# Unity 2022.3 URP：全屏十字闪光特效实现方案

## 1. 目标

实现类似《绝区零》战斗中怪物攻击/危险提示出现的**屏幕空间十字闪光**：

- 以指定世界坐标作为十字中心。
- 始终显示在玩家相机屏幕空间。
- 从中心向屏幕四个边缘延伸。
- 不使用固定十字贴图。
- 不使用世界空间超长 Quad。
- 不依赖 Particle System。
- 使用 URP Full Screen Pass + 自定义 Shader。
- C# 负责将世界坐标转换为 Viewport 坐标，并控制播放动画。
- Shader 负责根据屏幕 UV 程序化生成十字线、中心闪光、柔边和距离衰减。

目标效果：

```text
┌──────────────────────────────┐
│              │               │
│              │               │
│              │               │
│──────────────●───────────────│
│              │               │
│              │               │
│              │               │
└──────────────────────────────┘
               ↑
          目标世界坐标
```

---

# 2. 技术方案

整体结构：

```text
怪物攻击事件
      │
      ▼
CrossScreenFlashController.Play(worldPosition)
      │
      ├── Camera.WorldToViewportPoint()
      │
      ▼
Center = (0~1, 0~1)
      │
      ├── Intensity
      ├── Progress
      ├── LineWidth
      └── Color
      │
      ▼
URP Full Screen Pass Renderer Feature
      │
      ▼
CrossScreenFlash.shader
      │
      ├── 根据 UV 与 Center 的距离生成横线
      ├── 根据 UV 与 Center 的距离生成竖线
      ├── 生成中心闪光
      ├── 根据距离做边缘衰减
      └── Additive 叠加到当前画面
      │
      ▼
最终屏幕
```

核心思想：

> Shader 不计算“线应该有多长”，而是直接对整个屏幕进行计算。因此线天然可以延伸到屏幕边缘。

---

# 3. 为什么采用 Full Screen Shader

普通十字贴图存在一个根本问题。

如果使用固定贴图：

```text
        │
────────┼────────
        │
```

那么目标位于屏幕不同位置时，需要动态改变四个方向的长度。

例如目标靠近左边：

```text
┌──────────────────────────┐
│                          │
│  ●───────────────────────│
│  │                       │
│  │                       │
└──────────────────────────┘
```

目标靠近右边：

```text
┌──────────────────────────┐
│                          │
│───────────────────────●  │
│                       │  │
│                       │  │
└──────────────────────────┘
```

固定 Quad/贴图需要不断调整尺寸和位置。

Full Screen Shader 不存在这个问题。

Shader 对屏幕上的每个像素执行：

```text
当前像素距离横线中心轴有多远？
当前像素距离竖线中心轴有多远？
```

只要距离足够近，就让该像素发光。

因此：

```text
horizontalLine = abs(uv.y - center.y)
verticalLine   = abs(uv.x - center.x)
```

天然得到贯穿整个屏幕的十字。

---

# 4. Unity 版本

本方案针对：

```text
Unity 2022.3 LTS
Universal Render Pipeline
```

不依赖 Unity 6 新增的 Full Screen Shader Graph 工作流。

推荐直接使用：

```text
Universal Renderer Data
    ↓
Full Screen Pass Renderer Feature
    ↓
CrossScreenFlash Material
    ↓
CrossScreenFlash Shader
```

---

# 5. 项目文件结构

建议：

```text
Assets/
└── VFX/
    └── CrossScreenFlash/
        ├── CrossScreenFlash.shader
        ├── CrossScreenFlash.mat
        └── CrossScreenFlashController.cs
```

如果项目有统一 Runtime/VFX 目录，也可以调整，但建议 Shader、Material、Controller 放在同一功能目录下，方便维护。

---

# 6. Shader 参数设计

第一版建议使用以下参数：

| 参数 | 类型 | 作用 |
|---|---|---|
| `_Center` | Vector4 | 十字中心的 Viewport 坐标 |
| `_LineWidth` | Float | 十字线宽 |
| `_LineSoftness` | Float | 线边缘柔化 |
| `_Color` | Color | 闪光颜色 |
| `_Intensity` | Float | HDR 发光强度 |
| `_CenterRadius` | Float | 中心闪光半径 |
| `_CenterSoftness` | Float | 中心闪光柔化 |
| `_DistanceFadeStart` | Float | 远离中心后开始衰减的位置 |
| `_DistanceFadeEnd` | Float | 远离中心后完全衰减的位置 |
| `_Progress` | Float | 0~1 的播放进度 |

---

# 7. Shader 核心算法

## 7.1 横线

当前屏幕像素 UV：

```hlsl
float2 uv;
```

中心：

```hlsl
float2 center;
```

横线距离：

```hlsl
float horizontalDistance = abs(uv.y - center.y);
```

使用 `smoothstep` 生成柔边：

```hlsl
float horizontal =
    1.0 - smoothstep(
        _LineWidth,
        _LineWidth + _LineSoftness,
        horizontalDistance
    );
```

结果：

```text
────────────────────────────
```

---

## 7.2 竖线

同理：

```hlsl
float verticalDistance = abs(uv.x - center.x);

float vertical =
    1.0 - smoothstep(
        _LineWidth,
        _LineWidth + _LineSoftness,
        verticalDistance
    );
```

结果：

```text
            │
            │
            │
            │
            │
```

---

## 7.3 合并十字

不要相加，否则交叉中心会产生过度叠加。

使用：

```hlsl
float lineMask = max(horizontal, vertical);
```

得到：

```text
            │
            │
────────────●────────────
            │
            │
```

---

# 8. 中心闪光

中心需要一个小型高亮区域。

首先计算当前像素到中心的距离：

```hlsl
float centerDistance = distance(uv, center);
```

然后：

```hlsl
float centerGlow =
    1.0 - smoothstep(
        _CenterRadius,
        _CenterRadius + _CenterSoftness,
        centerDistance
    );
```

最终：

```hlsl
float mask = max(lineMask, centerGlow);
```

这样可以得到：

```text
            │
            │
────────────●────────────
            │
            │
```

中心 `●` 比普通线条更加明亮。

---

# 9. 四条线的远端衰减

如果四条线从中心一直到屏幕边缘都保持完全相同亮度，会比较像 UI 线条。

建议增加距离衰减。

计算：

```hlsl
float distanceFromCenter =
    max(
        abs(uv.x - center.x),
        abs(uv.y - center.y)
    );
```

然后：

```hlsl
float distanceFade =
    1.0 - smoothstep(
        _DistanceFadeStart,
        _DistanceFadeEnd,
        distanceFromCenter
    );
```

最终：

```hlsl
lineMask *= distanceFade;
```

视觉效果：

```text
中心
 ●████████▒▒░░░░░░░░░░░→
```

中心亮，越远越淡。

注意：

> 如果希望完全符合截图中的“贯穿屏幕”的视觉效果，`DistanceFadeEnd` 不应该设置得太小，否则远端会在到达屏幕边缘之前消失。

---

# 10. 动画设计

不要让 `_Progress` 直接做简单线性 Alpha。

建议整个特效持续约：

```text
0.20 ~ 0.30 秒
```

推荐第一版：

```text
0.00s       0.04s       0.12s       0.25s
 │-----------│------------│------------│
 出现         爆亮         衰减          消失
```

---

# 11. 推荐动画曲线

可以将 `_Progress` 看作：

```text
0 → 1
```

然后 C# 控制。

推荐视觉：

```text
Intensity

      ███
     █████
    ███████
   █████████
      ███
       █
────────────────────
0    0.05  0.12  0.25
```

也就是说：

1. 前几十毫秒快速达到高亮。
2. 中间保持极短时间。
3. 快速衰减。
4. 完全消失。

不要让它慢慢淡出，否则会失去“攻击瞬间闪光”的感觉。

---

# 12. C# Controller

建议 Controller 负责：

- 播放/停止。
- 世界坐标转 Viewport。
- 设置 Shader 参数。
- 驱动 `_Progress`。
- 处理目标在摄像机后方的情况。
- 避免材质实例污染。

核心接口设计：

```csharp
public void Play(Vector3 worldPosition)
```

调用：

```csharp
crossScreenFlash.Play(enemy.transform.position);
```

---

# 13. 推荐 Controller 实现

```csharp
using UnityEngine;

public sealed class CrossScreenFlashController : MonoBehaviour
{
    [SerializeField]
    private Material _material;

    [SerializeField]
    private Camera _camera;

    [Header("Duration")]
    [SerializeField]
    private float _duration = 0.25f;

    [Header("Visual")]
    [SerializeField]
    private float _lineWidth = 0.003f;

    [SerializeField]
    private float _lineSoftness = 0.002f;

    [SerializeField]
    private float _intensity = 8.0f;

    [SerializeField]
    private Color _color = new Color(1.0f, 0.65f, 0.05f, 1.0f);

    [SerializeField]
    private float _centerRadius = 0.012f;

    [SerializeField]
    private float _centerSoftness = 0.01f;

    [SerializeField]
    private float _distanceFadeStart = 0.35f;

    [SerializeField]
    private float _distanceFadeEnd = 0.8f;

    private static readonly int CenterID =
        Shader.PropertyToID("_Center");

    private static readonly int ProgressID =
        Shader.PropertyToID("_Progress");

    private static readonly int LineWidthID =
        Shader.PropertyToID("_LineWidth");

    private static readonly int LineSoftnessID =
        Shader.PropertyToID("_LineSoftness");

    private static readonly int ColorID =
        Shader.PropertyToID("_Color");

    private static readonly int IntensityID =
        Shader.PropertyToID("_Intensity");

    private static readonly int CenterRadiusID =
        Shader.PropertyToID("_CenterRadius");

    private static readonly int CenterSoftnessID =
        Shader.PropertyToID("_CenterSoftness");

    private static readonly int DistanceFadeStartID =
        Shader.PropertyToID("_DistanceFadeStart");

    private static readonly int DistanceFadeEndID =
        Shader.PropertyToID("_DistanceFadeEnd");

    private float _time;
    private bool _playing;

    private void Awake()
    {
        if (_camera == null)
            _camera = Camera.main;

        ApplyStaticProperties();

        SetProgress(1.0f);
    }

    private void Update()
    {
        if (!_playing)
            return;

        _time += Time.deltaTime;

        float progress = Mathf.Clamp01(_time / _duration);

        SetProgress(progress);

        if (progress >= 1.0f)
        {
            _playing = false;
        }
    }

    public void Play(Vector3 worldPosition)
    {
        if (_camera == null)
            _camera = Camera.main;

        Vector3 viewport =
            _camera.WorldToViewportPoint(worldPosition);

        // 目标在摄像机后方时不播放。
        if (viewport.z <= 0.0f)
        {
            _playing = false;
            SetProgress(1.0f);
            return;
        }

        viewport.x = Mathf.Clamp01(viewport.x);
        viewport.y = Mathf.Clamp01(viewport.y);

        _material.SetVector(
            CenterID,
            new Vector4(
                viewport.x,
                viewport.y,
                0.0f,
                0.0f
            )
        );

        _time = 0.0f;
        _playing = true;

        SetProgress(0.0f);
    }

    private void ApplyStaticProperties()
    {
        _material.SetFloat(LineWidthID, _lineWidth);
        _material.SetFloat(LineSoftnessID, _lineSoftness);
        _material.SetColor(ColorID, _color);
        _material.SetFloat(IntensityID, _intensity);
        _material.SetFloat(CenterRadiusID, _centerRadius);
        _material.SetFloat(CenterSoftnessID, _centerSoftness);
        _material.SetFloat(
            DistanceFadeStartID,
            _distanceFadeStart
        );
        _material.SetFloat(
            DistanceFadeEndID,
            _distanceFadeEnd
        );
    }

    private void SetProgress(float progress)
    {
        _material.SetFloat(ProgressID, progress);
    }
}
```

---

# 14. Material 实例问题

如果场景里只有一个全局十字闪光：

```text
一个 Material
```

可以直接使用。

但如果以后需要：

```text
同时显示多个十字闪光
```

就不要继续让所有效果共用一个 `_Center`。

因为：

```text
十字 A
_Center = A

十字 B
_Center = B
```

B 会覆盖 A。

如果需要多实例同时播放，应该升级成：

```text
多个 Render Pass
```

或者更适合：

```text
一次 Shader 计算多个 Center
```

例如：

```text
_Center0
_Center1
_Center2
_Center3
```

第一版不需要考虑这个问题。

---

# 15. Shader 示例

下面给出第一版可以直接使用的基础 Shader。

```hlsl
Shader "Custom/CrossScreenFlash"
{
    Properties
    {
        _MainTex ("Main Texture", 2D) = "white" {}

        _Color ("Flash Color", Color) = (1, 0.65, 0.05, 1)

        _Intensity ("Intensity", Float) = 8

        _LineWidth ("Line Width", Range(0, 0.02)) = 0.003

        _LineSoftness ("Line Softness", Range(0, 0.02)) = 0.002

        _CenterRadius ("Center Radius", Range(0, 0.1)) = 0.012

        _CenterSoftness ("Center Softness", Range(0, 0.1)) = 0.01

        _DistanceFadeStart ("Distance Fade Start", Range(0, 1)) = 0.35

        _DistanceFadeEnd ("Distance Fade End", Range(0, 1)) = 0.8

        _Progress ("Progress", Range(0, 1)) = 1

        _Center ("Center", Vector) = (0.5, 0.5, 0, 0)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
        }

        Pass
        {
            Name "CrossScreenFlash"

            ZWrite Off
            ZTest Always
            Cull Off
            Blend SrcAlpha One

            HLSLPROGRAM

            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D_X(_BlitTexture);
            SAMPLER(sampler_LinearClamp);

            float4 _Color;
            float _Intensity;

            float _LineWidth;
            float _LineSoftness;

            float _CenterRadius;
            float _CenterSoftness;

            float _DistanceFadeStart;
            float _DistanceFadeEnd;

            float _Progress;

            float4 _Center;

            struct Attributes
            {
                uint vertexID : SV_VertexID;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;

                output.positionCS =
                    GetFullScreenTriangleVertexPosition(
                        input.vertexID
                    );

                output.uv =
                    GetFullScreenTriangleTexCoord(
                        input.vertexID
                    );

                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float2 center = _Center.xy;

                // ----------------------------
                // 1. Horizontal line
                // ----------------------------

                float horizontalDistance =
                    abs(uv.y - center.y);

                float horizontal =
                    1.0 - smoothstep(
                        _LineWidth,
                        _LineWidth + _LineSoftness,
                        horizontalDistance
                    );

                // ----------------------------
                // 2. Vertical line
                // ----------------------------

                float verticalDistance =
                    abs(uv.x - center.x);

                float vertical =
                    1.0 - smoothstep(
                        _LineWidth,
                        _LineWidth + _LineSoftness,
                        verticalDistance
                    );

                float lineMask =
                    max(horizontal, vertical);

                // ----------------------------
                // 3. Center glow
                // ----------------------------

                float centerDistance =
                    distance(uv, center);

                float centerGlow =
                    1.0 - smoothstep(
                        _CenterRadius,
                        _CenterRadius + _CenterSoftness,
                        centerDistance
                    );

                // ----------------------------
                // 4. Distance fade
                // ----------------------------

                float distanceFromCenter =
                    max(
                        abs(uv.x - center.x),
                        abs(uv.y - center.y)
                    );

                float distanceFade =
                    1.0 - smoothstep(
                        _DistanceFadeStart,
                        _DistanceFadeEnd,
                        distanceFromCenter
                    );

                lineMask *= distanceFade;

                float mask =
                    max(lineMask, centerGlow);

                // ----------------------------
                // 5. Flash animation
                // ----------------------------

                float flash;

                // 快速亮起，然后衰减。
                if (_Progress < 0.12)
                {
                    flash =
                        smoothstep(
                            0.0,
                            0.12,
                            _Progress
                        );
                }
                else
                {
                    flash =
                        1.0 -
                        smoothstep(
                            0.12,
                            1.0,
                            _Progress
                        );
                }

                mask *= flash;

                // ----------------------------
                // 6. HDR additive color
                // ----------------------------

                float3 color =
                    _Color.rgb *
                    _Intensity *
                    mask;

                return float4(
                    color,
                    mask
                );
            }

            ENDHLSL
        }
    }
}
```

注意：

> 上面的 Shader 是“基础实现版本”，实际项目中应根据你的 URP 2022.3 具体小版本验证 `_BlitTexture` 与 Full Screen Pass 的输入约定。如果项目已有自定义 Renderer Feature，则应优先复用项目现有的 Blit/FullScreen 基础代码。

---

# 16. Renderer Feature 配置

找到：

```text
Assets
    └── Settings
        └── Universal Renderer Data
```

打开。

添加：

```text
Add Renderer Feature
    ↓
Full Screen Pass Renderer Feature
```

设置：

```text
Pass Material
    = CrossScreenFlash.mat
```

Injection Point：

```text
After Rendering Post Processing
```

Requirements：

```text
Color
```

如果项目没有这个 Renderer Feature，则需要使用一个自定义 `ScriptableRendererFeature` + `ScriptableRenderPass` 来执行同一个全屏 Material。

---

# 17. 为什么选择 After Rendering Post Processing

推荐：

```text
场景渲染
    ↓
透明物体
    ↓
Post Processing
    ↓
CrossScreenFlash
    ↓
最终画面
```

这样：

- Bloom 等后处理已经完成。
- 十字可以作为最终画面上的攻击提示。
- 不会因为场景中的深度关系被怪物模型遮挡。
- 不需要处理目标模型与十字之间的遮挡。

如果希望十字本身也受到 Bloom 影响，可以改为在 Post Processing 之前执行，并调整 Bloom 配置。

第一版建议保持：

```text
After Rendering Post Processing
```

先把效果做出来。

---

# 18. HDR/Bloom

为了接近截图中的黄色发光效果，建议：

```text
_Color = 黄白色
_Intensity = 5 ~ 10
```

如果项目启用了 Bloom，可以进一步测试：

```text
Intensity = 8 ~ 15
```

视觉结构：

```text
中心
白色高亮
   ↓
黄色核心
   ↓
黄色柔和光晕
   ↓
正常场景
```

不要直接把 `_Color` 设置成特别深的纯黄色。

推荐：

```text
RGB ≈ (1.0, 0.65, 0.05)
```

中心通过高强度 HDR 产生偏白的视觉效果。

---

# 19. 第一版推荐参数

建议从下面开始：

```text
Duration
0.25

Line Width
0.003

Line Softness
0.002

Intensity
8

Color
(1.0, 0.65, 0.05, 1)

Center Radius
0.012

Center Softness
0.010

Distance Fade Start
0.35

Distance Fade End
0.80
```

如果线太细：

```text
Line Width
0.003 → 0.005
```

如果线太硬：

```text
Line Softness
0.002 → 0.004
```

如果不够亮：

```text
Intensity
8 → 12
```

如果远端消失太早：

```text
Distance Fade Start
0.35 → 0.60

Distance Fade End
0.80 → 1.00
```

---

# 20. World Position 到 Screen Position

攻击时：

```csharp
crossScreenFlash.Play(enemy.transform.position);
```

内部：

```csharp
Vector3 viewport =
    camera.WorldToViewportPoint(worldPosition);
```

Viewport 坐标范围：

```text
左下 = (0, 0)
右上 = (1, 1)
```

例如：

```text
(0.5, 0.5)
```

就是屏幕中央。

```text
(0.1, 0.8)
```

就是左上区域。

Shader 直接使用：

```hlsl
_Center.xy
```

即可。

---

# 21. 是否需要根据 Camera Rect 修正

如果项目 Camera 使用：

```text
Viewport Rect = (0, 0, 1, 1)
```

不需要额外处理。

如果使用分屏、特殊 Camera Rect，则不能简单假定：

```text
WorldToViewportPoint()
```

就是最终屏幕 UV。

普通单 Camera 游戏通常不需要考虑。

---

# 22. 目标出屏幕

目标可能出现：

```text
viewport.x < 0
```

或者：

```text
viewport.x > 1
```

这意味着目标已经离开屏幕。

第一版可以直接：

```csharp
viewport.x = Mathf.Clamp01(viewport.x);
viewport.y = Mathf.Clamp01(viewport.y);
```

这样会产生：

```text
目标在屏幕左边
      ↓
十字中心贴在屏幕左边
```

视觉上可能仍然合理。

如果你的实际需求是：

> 只有目标进入屏幕以后才显示。

则改成：

```csharp
if (viewport.x < 0 ||
    viewport.x > 1 ||
    viewport.y < 0 ||
    viewport.y > 1)
{
    return;
}
```

建议战斗攻击提示第一版使用“屏幕内显示”策略。

---

# 23. 目标在 Camera 后面

必须处理：

```csharp
if (viewport.z <= 0.0f)
{
    return;
}
```

否则世界坐标投影到相机后方可能产生反向屏幕坐标。

---

# 24. 为什么不需要深度

这个效果不是：

```text
世界空间激光
```

而是：

```text
屏幕空间攻击提示
```

因此不需要：

```text
Depth Texture
Depth Test
Scene Normal
Motion Vector
```

也就是说：

```text
怪物
玩家
墙壁
地面
```

都不影响这四条线。

它始终是最终画面上的提示。

这反而符合你提供的截图。

---

# 25. 如果未来要增加“扫描感”

可以增加沿四条线的亮度变化。

例如：

```text
●████████▒▒░░░░░
```

甚至可以让亮点从中心向屏幕边缘快速移动：

```text
●───★────────────→
```

Shader 可以增加：

```text
_LineTravelSpeed
_LineTravelPosition
```

但第一版不要做。

---

# 26. 如果未来要增加中心星爆

可以增加：

```text
CenterFlash
```

例如：

```text
        ✦
        │
───────●───────
        │
        ✦
```

或者增加 4 条短斜线：

```text
       \ │ /
        \│/
     ────●────
        /│\
       / │ \
```

同样可以完全程序化生成，不需要贴图。

但第一版也不需要。

---

# 27. 与 Particle System 的关系

本方案**不需要 Particle System**。

推荐职责：

```text
Particle System
    ❌ 不负责四条无限延伸线

Fullscreen Shader
    ✅ 负责四条屏幕线
```

如果以后需要：

- 火花
- 小颗粒
- 中心碎屑
- 额外星芒

那么可以：

```text
Attack VFX
├── CrossScreenFlash
└── Particle System
```

两者组合。

例如：

```text
攻击事件
   │
   ├── CrossScreenFlash.Play(position)
   │
   └── ParticleSystem.Play()
```

这样结构比较干净。

---

# 28. 多个攻击同时触发

第一版 Controller 是单实例：

```text
一个 CrossScreenFlash
一个 Center
```

如果同一时间：

```text
攻击 A
攻击 B
```

后调用的 B 会覆盖 A。

如果实际战斗只需要显示当前最重要的一次攻击提示，可以接受。

如果以后确实需要多点同时显示，建议升级为：

```text
_Center0
_Center1
_Center2
_Center3
```

Shader：

```text
for each center
    calculate cross mask
```

然后：

```text
max(mask0, mask1, mask2, mask3)
```

或者改成 GPU Buffer/StructuredBuffer。

第一版不要过度设计。

---

# 29. 性能分析

这个效果虽然是 Full Screen Shader，但计算非常简单：

每个屏幕像素主要进行：

```text
abs
smoothstep
distance
max
multiply
```

没有：

- Texture sampling
- Raymarching
- Noise
- VFX Graph simulation
- Particle simulation
- 深度采样

因此单个十字的 GPU 成本非常低。

真正的成本主要来自：

```text
Fullscreen Pass
```

因为它需要额外处理一遍屏幕像素。

对于一个常规 1080p 战斗场景，这种简单全屏 Pass 通常是可以接受的，但最终仍应以项目目标平台的 GPU Profiling 为准。

---

# 30. 实现顺序

不要一开始就做所有参数。

建议严格按照下面顺序：

## Step 1

实现 Full Screen Pass。

只显示：

```text
纯红色
```

确认 Renderer Feature 正常。

---

## Step 2

加入：

```text
_Center
```

Shader 只画：

```text
横线 + 竖线
```

确认：

```text
World Position
↓
Viewport Position
↓
Shader Center
```

完全正确。

---

## Step 3

加入：

```text
LineSoftness
```

让线从硬边变成柔边。

---

## Step 4

加入：

```text
CenterGlow
```

得到中心亮点。

---

## Step 5

加入：

```text
DistanceFade
```

让线从中心向远处逐渐变淡。

---

## Step 6

加入：

```text
Progress
```

做 0.25 秒闪烁动画。

---

## Step 7

最后再加入：

```text
HDR
Bloom
```

调最终视觉效果。

---

# 31. 第一版完成标准

做到下面这个效果就算完成：

```text
目标位于中央：

┌──────────────────────────┐
│            │             │
│            │             │
│            │             │
│────────────●─────────────│
│            │             │
│            │             │
└──────────────────────────┘
```

目标移动到左上：

```text
┌──────────────────────────┐
│  ●───────────────────────│
│  │                       │
│  │                       │
│  │                       │
│  │                       │
│  │                       │
└──────────────────────────┘
```

目标移动到右下：

```text
┌──────────────────────────┐
│                    │     │
│                    │     │
│                    │     │
│                    │     │
│────────────────────●─────│
│                    │     │
└──────────────────────────┘
```

三种情况下：

- 四条线都能延伸到屏幕边缘。
- 中心始终对应目标。
- 目标移动时中心位置正确。
- 播放约 0.25 秒后消失。
- 中心比线更亮。
- 线边缘柔和。
- 黄色 HDR 光不会遮挡整个画面。

---

# 32. 最终架构

最终推荐：

```text
Enemy Attack
     │
     ▼
CrossScreenFlashController
     │
     │ World Position
     ▼
Camera.WorldToViewportPoint
     │
     │ Center UV
     ▼
Material Parameters
     │
     ├── _Center
     ├── _Progress
     ├── _Intensity
     ├── _LineWidth
     └── _Color
     │
     ▼
URP Full Screen Pass
     │
     ▼
CrossScreenFlash.shader
     │
     ├── Horizontal Line
     ├── Vertical Line
     ├── Center Glow
     ├── Distance Fade
     └── Flash Animation
     │
     ▼
Final Camera Image
```

核心原则：

> **C# 管“目标在哪里、什么时候闪”；Shader 管“屏幕上的每个像素应该长什么样”。**

这套职责划分可以保持非常简单，而且以后要扩展成斜线、星芒、中心爆闪、颜色变化等效果时，不需要改变整体架构。
