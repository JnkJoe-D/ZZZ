# 角色设计索引

| 角色 | 角色定义 / 配置 | 玩法与数值 |
| --- | --- | --- |
| [艾莲](艾莲.md) | 1 / 1003 | 急冻充能、巡游、强化派生与多格闪光 |
| [青衣](青衣.md) | 2 / 1004 | 闪络电压、持续连击、强化长按与收招 |
| [TyrfingInfested](TyrfingInfested.md) | 敌人 | 攻击窗口、韧性与测试设置 |

## 维护方式

在对应角色页记录本项目决定、动作和效果 ID、数值单位、触发与中断条件、参考资料的版本和可信度、未定项和验收样例。影画、潜能与零影画基线分开。新增资料先注明来源和适用条件，实测、推算和临时平衡值单列。变更时更新角色页并保留差异原因。阶段计划只链接角色页，历史验收仍按当时版本解读。

[角色属性表](../../Configs/Datas/ZZZ.CharacterAttribute.xlsx)管理基础成长、能量和专属属性。[技能表](../../Configs/Datas/%23ZZZ.Skill.xlsx)管理条件与消耗，动作路由须实际提交费用。[命中效果表](../../Configs/Datas/%23ZZZ.HitEffect.xlsx)与[命中资产](../../Assets/Content/Unity/Settings/HitEffects/Definitions)同步，联机导出从正式资产读取效果。调整后检查 [Luban 快照](../../Assets/Configs)和[联机动作图](../../Assets/Configs/Online/ActionWorld/world-action-graph.json)。程序读取这些配置，策划页用于解释决策。联机使用配套版本的客户端、MServer、动作图。

[战斗循环计划](../实施计划/E05_双角色战斗循环与架构核对_2026-12-12.md) · [实施状态](../实施状态.md) · [回归用例](../../Tools/Verification/PartyRegression)
