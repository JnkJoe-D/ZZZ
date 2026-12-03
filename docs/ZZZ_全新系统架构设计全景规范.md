# ZZZ 项目全新系统架构设计全景规范 (System Architecture Specification)

> **工程版本**：Unity 2022.3.44f1c1 | URP | `codex/action-system` 分支  
> **文档定位**：项目单一事实来源（Single Source of Truth）系统级架构蓝图与开发规范  
> **设计哲学**：设计原则指引决策方向，设计模式解决具体问题，工程约束控制实现成本。没有一条原则或模式是绝对律法。

---

## 1. 系统定位、核心玩法与工程哲学

### 1.1 项目定位与玩法核心
* **游戏类型**：PC 端 3D 高速动作角色扮演游戏（ARPG），手感与系统架构深度对标《绝区零》（Zenless Zone Zero）。
* **核心战斗支柱**：
  1. **三人小队即时轮切 (3-Character Tag-Team)**：支持普攻中无缝切人、出场角色动作保留、黄光预警下的**招架支援 (Defensive Assist)**、失衡击破下的**突击支援 (Assault Aid)** 以及多角色**连携技 (Chain Attack / QTE)**。
  2. **帧级动作时间轴驱动 (Timeline-Driven Combat)**：废除庞杂状态机网，完全基于自研 **ATEditor 时间轴 + ActionSystem 路由系统**。细分取消窗口（Cancel）、预输入缓冲窗口（Buffer）、判定窗口（Hit）与无敌帧（Invincible）。
  3. **精密战斗裁决 (Rigorous Arbitration)**：打断力（InterruptLevel）与韧性（Resilience）解耦计算，精准招架预裁决与反震（Parry Counter），顿帧（HitStop）与全屏十字闪光（CrossFlash）。
  4. **根运动与视觉平滑 (Root Motion & Visual Compensation)**：逻辑位移与动画采样分离，内置位移过滤、视觉回正（Position Restoration）与偏航补偿（Yaw Compensation）。

### 1.2 核心工程哲学
依据项目全局规则，严格执行以下优先级：
$$\text{正确性 (Correctness)} > \text{可维护性 (Maintainability)} > \text{可理解性 (Understandability)} > \text{可扩展性 (Extensibility)} > \text{性能优化 (Performance)} > \text{形式优美 (Formal Elegance)}$$

* **纯领域模型与 MonoBehaviour 分离**：MonoBehaviour 仅负责生命周期接入、组件挂载与表现更新；核心战斗、状态机替代逻辑、数值公式全部由纯 C#（Plain C#）承载。
* **零 GC 帧循环原则**：战斗热点帧循环内严禁产生堆内存分配（No GC Alloc in Update/Tick），广泛采用结构体、对象池与重用上下文。
* **数据与运行时状态分离**：配置资产（ScriptableObject/Luban）只读且跨实例共享（Flyweight 模式），实例私有数据（`RuntimeData`/`Session`）强隔离。

---

## 2. 全局分层架构与依赖边界

项目在 `Assets/GameClient` 目录下建立单向依赖闭环，严禁逆向与循环依赖：

```mermaid
flowchart TD
    App["App (组合根 / 引导启动 / 流程调度)"] --> Pres["2_Presentation (表现层 / 镜头 / UI / 视听反馈)"]
    App --> GamePlay["1_GamePlay (玩法领域 / 实体 / 队伍 / 命中管线 / 移动 / AI)"]
    Pres --> GamePlay
    GamePlay --> Dep["Dependencies (ActionSystem 核心 / ATEditor 时间轴 / NPBehave)"]
    Dep --> Framework["0_Framework (时间中枢 / 事件总线 / 对象池 / 资源加载)"]
    GamePlay --> Framework
    Pres --> Framework
```

### 2.1 目录职责矩阵

| 目录层级 | 核心职责 | 依赖限制 | 典型模块 |
| :--- | :--- | :--- | :--- |
| **App** | 组合根（Composition Root）、游戏初始化启动、场景装配。 | 可依赖所有底层，生产代码不可被业务底层反向依赖。 | `ActionDemoBootstrap.cs` |
| **2_Presentation** | 动画表现、相机镜头混合、UI 呈现、VFX/音效表现、全屏后处理。 | 消费 GamePlay 提供的只读契约，严禁反向篡改玩法数据。 | `GameCameraManager`, `CrossFlash`, `RolePresentationComponent` |
| **1_GamePlay** | 战斗规则、命中流水线、队伍轮切管线、实体状态、怪物 AI、移动控制。 | 依赖 Dependencies 与 Framework，不可引用具体 Presentation 实现。 | `HitPipeline`, `SwitchPipeline`, `CharacterEntity`, `NPBehave` |
| **Dependencies** | 自研核心动作系统、自研动作时间轴播放器、行为树引擎。 | 基础通用设施，原则上不依赖上层具体 ZZZ 业务。 | `ActionSystem`, `ATEditor`, `NPBehave` |
| **0_Framework** | 确定性时钟、对象池、事件总线、日志（GLog）、底层网络与持久化。 | 最底层基建，绝对不依赖任何上层业务逻辑。 | `TimeManager`, `TimeClock`, `EventCenter`, `Pool` |

---

## 3. 动作系统双核引擎架构 (ActionSystem & ATEditor)

系统彻底拔除旧 `RoleFSM` 状态机网，由 **ActionSystem（路由裁决内核）** 与 **ATEditor（时间轴表现调度引擎）** 双核驱动。

```mermaid
flowchart TD
    subgraph ActionSystem_Layer["第一核：ActionSystem (动作与路由裁决)"]
        HOST["ActionSystemHost<br>(输入流解析 / 资产预加载 / 会话准备)"]
        CTRL["ActionController<br>(实例动作大脑 / 状态机替代者)"]
        ROUTE["RouteWindowRouter & RouteArbitrator<br>(取消窗口 / 预输入缓冲 / 条件转移)"]
        EXEC["RouteExecutor<br>(动作切换执行器 / 会话生命周期推进)"]
        
        HOST --> CTRL
        CTRL --> ROUTE
        ROUTE --> EXEC
    end

    subgraph Adapter_Layer["桥接适配层"]
        ADAPT["ATEditorPlaybackAdapter<br>(薄层适配器，解耦动作路由与时间轴引擎)"]
        EXEC --> ADAPT
    end

    subgraph ATEditor_Layer["第二核：ATEditor (时间轴调度与表现驱动)"]
        DIR["ActionDirector<br>(MonoBehaviour 播放宿主 / 表现驱动)"]
        RUNNER["ActionRunner<br>(纯 C# 帧调度微内核 / 轨道推进)"]
        CTX["ProcessContext<br>(每次播放独立的运行时上下文)"]
        PROC["IProcess 节点集合<br>(Anim / Hit / Motion / Warning / Audio / VFX)"]
        
        ADAPT --> DIR
        DIR --> RUNNER
        RUNNER --> CTX
        CTX --> PROC
    end

    subgraph Service_Bridge["业务能力桥接 (TimelineServices)"]
        PROC --> SERV["业务 Handler 集合<br>(ATHitHandler, DefaultRootMotionHandler, etc.)"]
        SERV --> ENT["CharacterEntity 实体状态与物理移动"]
    end
```

### 3.1 第一核：ActionSystem 架构职责
* **`ActionSystemHost`**：单例/容器级服务，统一管理输入源（`InputState`）、预加载动作与时间轴资产，保证运行时零卡顿。
* **`ActionController`**：挂载于实体的核心组件。拥有当前 `ActionSession`，处理连招预输入（Buffer Queue）、处理取消窗口（Cancel Window）、并通过 `RouteArbitrator` 裁决下一个合法动作。
* **`ActionConfigAsset`**：动作配置资产（ScriptableObject），包含绑定的 `ActionTimeline`、出招条件规则组（`ActionRouteSet`）与过渡融合参数。

### 3.2 第二核：ATEditor 时间轴调度微内核
* **`ActionDirector`**：实体上的 MonoBehaviour 宿主，接入 Unity 引擎生命周期，负责协调外部服务注入与表现层同步。
* **`ActionRunner`**：纯 C# 时间轴推进微内核，维护当前播放状态（`Idle`, `Playing`, `Paused`, `Completed`），按微秒级步长推进所有 Track 与 Clip。
* **片段处理节点 (`IProcess`)**：
  * `RuntimeAnimationProcess`：采样动画姿态与分段速度。
  * `RuntimeHitProcess`：驱动 HitBox 空间检测并分发碰撞事件。
  * `RuntimeMovementProcess` & `MotionWindowProcess`：处理位移过滤与视觉补偿。
  * `RuntimeAttackWarningProcess`：触发黄光/红光预警广播。

---

## 4. 战斗裁决与命中流水线 (Combat Pipeline)

命中系统采用**微内核管道过滤器架构（Pipeline Pattern）**，每一次攻击碰撞生成一个 `HitPipelineContext`，在各个管道间流转：

```mermaid
sequenceDiagram
    autonumber
    participant A as 攻击者 (Attacker)
    participant Pipe as HitPipeline (调度引擎)
    participant P1 as ProtectionPipe (无敌检查)
    participant P2 as ParryPipe (招架预裁决)
    participant P3 as DamagePipe (伤害结算)
    participant P4 as StaggerPipe (打断与韧性)
    participant P5 as MotionPipe (位移冲击)
    participant P6 as FeedbackPipe (顿帧/视听)
    participant V as 受击者 (Victim)

    A->>Pipe: 提交 HitPipelineContext (来自对象池)
    Pipe->>P1: 1. 检查目标是否处于无敌帧/闪避状态
    alt 目标无敌
        P1-->>Pipe: 标记 Abort (中断流水线)
    else 正常受击
        Pipe->>P2: 2. 检查是否触发招架 (Parry)
        alt 触发招架支援
            P2->>V: 触发招架动作，全屏十字闪光 (CrossFlash)
            P2->>A: 赋予反震硬直 (Counter Recoil)
            P2-->>Pipe: 标记 Abort (短路伤害管道)
        else 无招架
            Pipe->>P3: 3. 计算最终伤害 (攻击力/防御/暴击/属性)
            Pipe->>P4: 4. 比对 InterruptLevel 与 Resilience (裁决轻/重受击/失衡)
            Pipe->>P5: 5. 施加击退冲量 (Knockback) 与位置修正
        end
        Pipe->>P6: 6. 触发顿帧 (HitStop)、相机抖动、受击特效与音效
    end
    Pipe-->>A: 归还 Context 至对象池
```

### 4.1 管道核心职责分工
1. **`ProtectionPipe`**：前置拦截器。判定目标是否处于闪避无敌帧、换人保护或死亡保护，若保护生效则直接熔断。
2. **`ParryPipe`**：招架判定中枢。若受击者处于招架准备帧且攻击者处于黄光可招架帧，判定招架成功，短路伤害计算，向攻击者施加反震（Counter Recoil），向全屏广播十字闪光。
3. **`DamageCalculationPipe`**：纯数值计算。读取攻击者属性、技能倍率、目标防御力与减伤 Buff，产出数值结果。
4. **`ResilienceAndStaggerPipe`**：**打断力与韧性裁决**。打断力不再与技能强绑定，而是读取 `HitEffectAsset.InterruptLevel` 与受击者最终属性 `Resilience`。满足 $\text{InterruptLevel} \ge \text{Resilience}$ 时触发受击打断（HitReaction），并累加失衡值（Daze）。
5. **`MotionAndActionPipe`**：物理与位移接入。根据命中效果给目标叠加瞬时击退冲量或吹飞轨迹。
6. **`FeedbackPresentationPipe`**：纯视听反馈。驱动局部实体时间缩放（顿帧 HitStop）、相机振幅、火花 VFX 与打击音效。

---

## 5. 小队轮换与支援管线 (Team & Switching Pipeline)

小队系统由 `ActionPartyPipeline` 统一调度，完全解耦换人过程中的准入检查、后摇收束、空间定位与控制权交接：

```mermaid
flowchart LR
    P1["1. SwitchValidation<br>CD与存活检查"] --> P2["2. PartyReady<br>新角色装配就绪"]
    P2 --> P3["3. TimeAndCamera<br>换人镜头与慢动作"]
    P3 --> P4["4. OutgoingHandling<br>退场角色后摇平滑收束"]
    P4 --> P5["5. IncomingPlacement<br>入场角色坐标与朝向摆位"]
    P5 --> P6["6. AuthorityHandoff<br>输入与战斗主权交接"]
    P6 --> P7["7. IncomingTrigger<br>入场招式与支援起手偏移"]
```

### 5.1 换人技术关键点
* **退场角色异步安全收束 (`ActionOutgoingHandlingPipe`)**：退场角色不被瞬间销毁或隐藏，而是保留当前出招后摇，待动作自然完成或超时后平滑淡出并回收，杜绝动画突兀切断。
* **招架支援 (Defensive Assist)**：敌方黄光预警触发瞬间按下切人键，管线识别为 Parry 意图，自动将入场角色精准摆位至敌方正前方，起播带起手偏移（Support Start Offset）的招架判定帧。
* **突击支援 (Assault Aid)**：敌人失衡（Stun）或连携触发时切人，入场角色直接起播高倍率强化特殊技，瞬间切入战场。

---

## 6. 运动系统与根运动视觉补偿 (Movement & RootMotion)

严格分离**游戏逻辑位移**与**动画表现位移**：

```text
               【游戏逻辑权威 (Logical Authority)】
                 MovementComponent (角色马达)
         ┌───────────────┴───────────────┐
         ▼                               ▼
   重力与贴地检测                  胶囊体物理碰撞与推挤
 (Gravity & Grounding)             (Collision & Capsule)
         ▲                               ▲
         └───────────────┬───────────────┘
                         │ 增量注入 (Delta Inject)
                 DefaultRootMotionHandler
                         │ 采样并过滤
                 MotionWindowProcess
                         │ 动画真实位移
               【动画表现源 (Animation Source)】
```

### 6.1 视觉补偿与回正数学模型
* **位移过滤 (Displacement Filtering)**：在特定攻击动作中，锁定横向或纵向的位移自由度，防止位移穿模。
* **视觉回正 (Visual Restoration)**：当动画位移导致角色渲染网格（Visual Mesh）偏离权威物理碰撞胶囊中心时，在动作后摇区间通过平滑插值将 Mesh 缓慢拉回物理中心点。
* **偏航补偿 (Yaw Compensation)**：在带转向的动画片段中，实时校准动画偏航角与角色 Transform 实际面朝向，确保攻击收招时光标方向与角色朝向完全吻合。

---

## 7. 怪物 AI 架构 (Monster AI & Native Integration)

怪物采用 **行为树（NPBehave）+ 战术黑板（Blackboard）+ 原生 ActionSystem 驱动**：

```mermaid
flowchart TD
    BT["NPBehave 行为树<br>(选择器 / 顺序器 / 条件装饰器)"]
    BB["MonsterTacticalContext<br>(仇恨目标 / 距离 / 冷却 / 攻击欲望令牌)"]
    TASK["MonsterAttackTask / SequenceTask"]
    ACT["ActionMonsterEntity<br>(怪物原生动作实体)"]
    
    BT --> BB
    BT --> TASK
    TASK -->|发送 ActionRequest| ACT
    ACT -->|触发 ActionController| ROUTE["执行怪物原生动作与时间轴"]
    ROUTE -->|可招架帧广播| WARN["黄光预警 (CombatWarningManager)"]
    ROUTE -->|命中检测| PIPE["HitPipeline"]
```

* **行为树轻量化**：行为树仅负责高层战术决策（索敌、巡逻、选择攻击技能编号、拉扯后撤）。
* **出招交付动作内核**：怪物一旦决定出招，立即向自身的 `ActionController` 提交动作请求，后续的前后摇、无敌、HitBox 判定全部由 ATEditor 时间轴标准驱动，享受与玩家角色完全相同的命中与受击反馈机制。

---

## 8. 配置、数据与运行时状态架构 (Data Architecture)

严格贯彻 **Flyweight（享元模式）**，彻底隔绝只读配置与动态状态：

```text
【只读共享静态数据 (Static Config Data)】
  ├── Luban Tables (全局基础属性 / 角色成长系数 / 静态枚举)
  ├── ActionConfigAsset (动作定义 / 路由规则 / 过渡曲线)
  ├── ActionTimeline (时间轴轨道定义 / 关键帧 / 视听引用)
  └── HitEffectAsset (Editor 独立维护的命中效果组合 / 顿帧 / 打断力)
           │
           │ 实例实例化 / 引用绑定 (Read-Only Injection)
           ▼
【实例私有易变数据 (Runtime Mutable State)】
  ├── CharacterEntity.RuntimeData (当前血量 / 能量 / 护盾值)
  ├── ActionSession (当前播放进度 / 命中次数记录 / 局部倍率)
  ├── BuffContainer (实例当前挂载的所有动态状态与层数)
  └── InputState (当前物理按键按下 / 抬起 / 持续时间状态)
```

### 8.1 HitEffect Editor 化体系
命中效果彻底摒弃原有的多表格拆散维护模式，转为由 Unity Editor 专属工作台（`Tools/Combat/命中效果编辑器`）统一管理：
* **`HitEffectAsset`**：封装单个命中事件的完整闭环（基础打断等级、伤害加成、顿帧持续时间、相机抖动预设、受击特效 Prefab、命中音效）。
* **公共工作区归属**：按角色分类（Ellen、QingYi、TyrfingInfested），配置直接序列化为 ScriptableObject，支持 Editor 下无损快速调优。

---

## 9. 确定性时钟与多时间域架构 (Deterministic Clocks)

角色时钟约定时间域和更新顺序。联机地图的数值类型、量化和跨端确定性要求见 [联机数值类型规范](联机数值类型规范.md)。

为实现精准的顿帧、全屏时空减速（Bullet Time）以及快节奏战斗，系统设立了 **四级确定性时间域**：

```mermaid
flowchart TD
    ENG["引擎真实时间 (Time.unscaledDeltaTime)"]
    
    subgraph Presentation_Domain["表现时间域 (Presentation Time)"]
        UI_SCALE["TimeManager.FinalUIScale"]
        CAM_TIME["UI 动效 / 战斗相机平滑推进"]
    end

    subgraph Entity_Domain["实体逻辑时间域 (Entity Logic Time)"]
        GAME_SCALE["TimeManager.GameplayScale (全局减速/时空断裂)"]
        CLOCK["Entity.TimeClock (局部冰冻/迟缓 Buff)"]
        AI_MOVE["移动马达 / AI 决策 / 技能 CD 推进"]
    end

    subgraph Action_Domain["动作时间轴时间域 (Action Timeline Time)"]
        HIT_STOP["HitStop Scale (局部顿帧)"]
        ACTION_RUN["ActionRunner.Tick (采样动画姿态 / 判定窗口 / 根运动)"]
    end

    ENG --> UI_SCALE --> CAM_TIME
    ENG --> GAME_SCALE --> CLOCK --> AI_MOVE
    CLOCK --> HIT_STOP --> ACTION_RUN
```

### 9.1 单倍率准则 (Single-Scale Rule)
* **严禁重复相乘**：`ActionDirector.PresentationTimeScale` 仅用于向表现层暴露当前有效速率，Handler 在采样动画或粒子时，绝对禁止将 `Speed` 与 `PresentationTimeScale` 二次相乘，杜绝平方级衰减。
* **顿帧局部化**：顿帧仅作用于攻击者与受击者的 `ActionDirector`，全局时间与摄像机更新保持独立，确保顿帧时操作手感不粘连。

---

## 10. 生命周期、对象池与零 GC 规范 (Lifecycle & Zero-GC)

在战斗高频帧循环中，严格遵循对象生命周期闭环：

### 10.1 生命周期五问 (The Five Questions)
在引入任何非平凡对象前，必须明确：
1. **谁创建它？**（如 `HitPipeline` 分配 `HitPipelineContext`）
2. **谁持有它？**（流水线当前执行阶段持有上下文）
3. **谁使用它？**（各 Pipe 节点读取并写入判定结果）
4. **谁释放它？**（流水线最终调度器 `Execute` 退出时）
5. **何时释放？**（单次命中判定结束，立即入池归还）

### 10.2 对象池安全契约
* **上下文租约化**：`HitPipelineContext` 采用 `Stack<HitPipelineContext>` 缓存池，借出时显式 `Reset()`，严禁持有跨帧上下文引用。
* **生成物双重校验**：所有生成物句柄（Projectile Handle）携带 `(int InstanceId, int Generation)`，宿主回收后版本号自增，阻断延迟到达的异步回调导致误杀新对象。
* **视听回收驱动**：`ActionDirector` 在 `LateUpdate` 统一驱动 `DefaultServices.Tick(dt)`，检测音效与特效寿命并定时回池，防止常驻内存泄漏。

---

## 11. 架构模式选型与反模式治理 (Patterns Evaluation)

结合 `unity-architecture-patterns` 规范，对核心架构进行设计模式合规性审查：

| 设计模式 | 落地场景 | 获得的架构收益 | 付出的代价与管控措施 |
| :--- | :--- | :--- | :--- |
| **Pipeline (责任链)** | `HitPipeline` & `SwitchPipeline` | 业务步骤高度解耦，各管道单一职责（SRP），支持自由插拔。 | 管道间共享上下文，通过 `HitPipelineContext` 强类型字段约束，严禁隐式传参。 |
| **Flyweight (享元)** | `ActionConfigAsset` & `HitEffectAsset` | 海量实体共享不可变动作数据，极大节约内存。 | 严禁在 SO 中写入任何实例私有易变字段，可变数据全部由 Session 承载。 |
| **Adapter (适配器)** | `ATEditorPlaybackAdapter` | 彻底隔离 ActionSystem 路由与 ATEditor 时间轴。 | 适配层保持极薄，仅负责会话映射与时间换算，不做多余业务派生。 |
| **Composition (组合)** | `RoleEntity` 组件化拆分 | 摆脱深层继承体系，按需拼装 `HitReaction`、`Player` 与 `Motor`。 | 统一由 `Composition Root (Bootstrap)` 进行装配，确保生命周期确定性。 |

### 11.1 反模式治理清单
1. **彻底拔除 God Object**：原 `RoleFSM` 已被彻底拆解为路由裁决器（`RouteArbitrator`）、时间轴调度器（`ActionRunner`）与流水线（`SwitchPipeline`）。
2. **杜绝 Manager Hell**：禁止直接在业务层滥用 `XxxManager.Instance` 相互调用，统一通过上下文（Context）或领域实体接口传递。
3. **禁止接口过度堆叠**：仅在存在跨层隔离需求（如 `IActionPartyMember`）或多态替换需求时提取接口，普通内部类直接依赖具体类型。

---

## 12. 未来核心战斗机制演进蓝图 (Evolution Blueprint)

基于当前全新的系统骨架，规划未来四大核心战斗系统的演进切入点：

```mermaid
flowchart TD
    CORE["当前稳定内核 (ActionSystem + ATEditor + HitPipeline)"]
    
    subgraph Feature_1["1. 失衡爆发机制 (Daze & Stun System)"]
        STUN["怪物失衡槽 (Daze Gauge) 100% 积蓄"] --> DOWN["触发受击倒地虚弱动作 (Stun State)"]
        DOWN --> MULTI["伤害管线注入易伤倍率 (Vulnerability Multiplier)"]
    end

    subgraph Feature_2["2. 极限闪避与反击 (Perfect Dodge & Counter)"]
        DODGE["前台判定窗口极限闪避 (Pre-Hit Window)"] --> SLOW["时空断裂 / 全屏暗角减速 (Bullet Time)"]
        SLOW --> COUNTER["无缝衔接闪避反击专属动作 (Dodge Counter Action)"]
    end

    subgraph Feature_3["3. 连携技系统 (Chain Attack / QTE)"]
        TRIGGER["重攻击击破失衡怪物"] --> UI_QTE["屏幕下方弹出双角色连携立绘微件"]
        UI_QTE --> QTE_SWITCH["选择角色无缝切入大招动画与专属运镜"]
    end

    subgraph Feature_4["4. 终结技与能量循环 (Energy & Ultimate)"]
        DECIBEL["喧响值 (Decibel) 与能量累积"] --> EX_SKILL["强化特殊技 (EX Special) 霸体释放"]
        DECIBEL --> ULT["终结技全屏暗屏大招 (Ultimate Animation)"]
    end

    CORE --> Feature_1
    CORE --> Feature_2
    CORE --> Feature_3
    CORE --> Feature_4
```

---
*本文档为 ZZZ 项目的核心架构基准，所有后续子系统开发、重构与 Review 均以此规范为权威准则。*
