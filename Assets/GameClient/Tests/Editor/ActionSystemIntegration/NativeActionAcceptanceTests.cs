using System;
using System.Collections;
using System.Linq;
using ATEditor;
using Game.App;
using Game.GamePlay;
using Game.GamePlay.ActionSystemIntegration;
using Game.GamePlay.ActionSystemIntegration.Editor;
using Game.GamePlay.ActionSystemIntegration.Role;
using Game.GamePlay.ActionSystemIntegration.Monster;
using Game.GamePlay.ActionSystemIntegration.Timeline;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using AS = global::ActionSystem;

namespace ATEditor.Test
{
    public sealed class NativeActionAcceptanceTests
    {
        [UnityTest]
        public IEnumerator NativeConfigurationDrivesAICombatAndAssistWithoutMapping()
        {
            EditorSceneManager.OpenScene(FormalActionPaths.ScenePath, OpenSceneMode.Single);
            yield return new EnterPlayMode();
            yield return Exercise();
            yield return new ExitPlayMode();
        }
        [UnityTest]
        public IEnumerator FormalSceneStartsAndMonsterAttacks()
        {
            EditorSceneManager.OpenScene(FormalActionPaths.ScenePath, OpenSceneMode.Single);
            yield return new EnterPlayMode();
            yield return Exercise(startupAndAttackOnly: true);
            yield return new ExitPlayMode();
        }

        private static IEnumerator Exercise(bool startupAndAttackOnly = false)
        {
            Application.runInBackground = true;
            yield return WaitFor(() => Object.FindObjectOfType<ActionDemoBootstrap>()?.IsReady == true, "正式场景就绪", 75);
            var team = TeamManager.Instance;
            foreach (var member in team.PartyMembers)
            {
                var actor = (ActionRoleEntity)member.Entity;
                Assert.IsNotEmpty(ActionCatalog.Collect(actor.Config, actor.RootAction));
            }
            var role = (ActionRoleEntity)team.LocalCharacter;
            var config = AssetDatabase.LoadAssetAtPath<MonsterConfigAsset>(FormalActionPaths.MonsterConfigPath);
            var spawn = MonsterManager.Instance.SpawnMonsterAsync(config, role.transform.position + role.transform.forward * 6f, Quaternion.LookRotation(-role.transform.forward));
            while (!spawn.IsCompleted) yield return null;
            Assert.IsFalse(spawn.IsFaulted, spawn.Exception?.ToString());
            var monster = (ActionMonsterEntity)spawn.Result;
            AS.ActionConfigAsset aiAttack = null;
            monster.Player.Controller.Started += session => {
                if (session.Action.name.Contains("Attack")) aiAttack = session.Action;
            };
            // 保持真实感知、行为树和FSM运行，不能用手动请求冒充AI出刀。
            yield return WaitFor(() => aiAttack != null, "行为树→原生攻击意图→FSM出刀", 25);
            yield return null;
            var aiRequest = monster.ActionAccess.LastRequestFor(aiAttack);
            Assert.IsNotNull(aiRequest); Assert.Greater(aiRequest.PlaybackId, 0);
            Assert.AreSame(aiAttack, aiRequest.Action);
            Debug.Log("[NR07] 正式原生配置预加载、真实AI出刀及请求身份通过。");

            if (startupAndAttackOnly)
            {
                MonsterManager.Instance.RecycleMonster(monster);
                yield break;
            }

            monster.BTRunner.StopTree(); monster.TacticalContext.Reset();
            monster.ActionBridge.ReturnToRoot();
            var first = monster.ActionAccess.Request(aiAttack);
            yield return WaitFor(() => first.State != MonsterActionState.Pending, "第一次原生请求");
            Assert.Greater(first.PlaybackId, 0);
            monster.ActionBridge.ReturnToRoot();
            Assert.IsTrue(first.IsTerminal);
            var second = monster.ActionAccess.Request(aiAttack);
            yield return WaitFor(() => second.State != MonsterActionState.Pending, "同动作第二次请求");
            Assert.Greater(second.PlaybackId, 0);
            Assert.AreNotEqual(first.RequestId, second.RequestId);
            Assert.AreNotEqual(first.PlaybackId, second.PlaybackId);
            Assert.AreSame(second, monster.ActionAccess.LastRequestFor(aiAttack));
            Assert.IsTrue(first.IsTerminal);
            monster.ActionBridge.ReturnToRoot();

            // 真实命中管线，限定验证动作身份与接收出口，不冒充几何命中。
            var effect = ConfigManager.Instance.HitEffects.First(item => item.Effects.Any(
                value => value.EffectTarget == cfg.ZZZ.EffectTarget.Victim && value.HitReaction == cfg.ZZZ.HitReactionType.Light));
            var hit = HitPipeline.Default.AllocateContext();
            try
            {
                hit.Attacker = monster; hit.Victim = role; hit.HitEffectConfig = effect;
                hit.InterruptLevel = 100; hit.HitDirection = -role.transform.forward;
                HitPipeline.Default.Execute(hit);
                Assert.IsTrue(hit.ResultFlags.HasFlag(HitResultFlags.Interrupted));
                Assert.IsNotNull(hit.ResolvedHitAction);
            }
            finally { HitPipeline.Default.ReleaseContext(hit); }
            var receiver = (IActionHitReactionReceiver)role.HitReactionComponent;
            Assert.IsNotNull(receiver.LastRequest);
            yield return WaitFor(() => receiver.LastRequest.Execution.HasValue, "原生普通受击启动");
            Assert.AreEqual(AS.ActionExecutionStatus.Started, receiver.LastRequest.Execution.Value.Status); Assert.IsNotNull(receiver.LastRequest.Target);
            role.ActionBridge.ReturnToRoot();

            var marker = new AttackWarningMarker { Attacker = monster, SignalType = WarningSignalType.Yellow_Parryable,
                ParryWeight = ParryWeight.Light, DetectionRadius = 100f, DetectionAngle = 360f,
                AllowInPlaceParry = true, Duration = 5f, ExpectedHitTime = Time.time + 0.08f };
            var contract = new ParryClashContract { Attacker = monster, ParryRole = role, Marker = marker };
            ParryPreArbitrator.Precompute(contract);
            Assert.IsTrue(contract.PrecomputedData.WillInterrupt);
            Assert.IsNotNull(contract.PrecomputedData.TargetHitAction);
            var handler = (TimelineParryWindowHandler)role.GetComponent<ActionDirector>().GetRunner().Context.GetService<IParryWindowHandler>();
            var clash = new ParryClashContext { Attacker = monster, Victim = role, Marker = marker, PrecomputedData = contract.PrecomputedData };
            handler.ExecuteClash(clash, role.Config.AssistConfig.ParryLight.HitEffectId, 0f);
            Assert.IsTrue(clash.IsConsumed);
            var monsterReceiver = (IActionHitReactionReceiver)monster.HitReactionComponent;
            Assert.IsNotNull(monsterReceiver.LastRequest);
            yield return WaitFor(() => monsterReceiver.LastRequest.Execution.HasValue, "原生招架反震");
            Assert.AreEqual(AS.ActionExecutionStatus.Started, monsterReceiver.LastRequest.Execution.Value.Status);
            Assert.AreSame(contract.PrecomputedData.TargetHitAction, monsterReceiver.LastRequest.Target);
            Debug.Log("[NR07] 重复动作请求、普通受击、招架预裁决及反震原生引用通过。");

            // 经原队伍管线实际切入招架；读取启动时刻以验证正数起播偏移仍被传递。
            var incoming = (ActionRoleEntity)team.GetNextPartyMember(role).Entity;
            bool assistStarted = false; float assistStartTime = 0f;
            incoming.Player.Controller.Started += session => {
                if (session.Action != incoming.Config.AssistConfig.ParryStartAction) return;
                assistStarted = true; assistStartTime = incoming.GetComponent<ActionDirector>().CurrentTime;
            };
            marker.ExpectedHitTime = Time.time + 0.08f;
            Assert.IsTrue(CombatWarningManager.Register(marker));
            try
            {
                Assert.IsTrue(team.SwitchExecutor.RequestSwitch(SwitchType.ParryAid, role, targetAttacker: monster, warningMarker: marker));
                yield return WaitFor(() => assistStarted, "原生招架支援起手");
                Assert.AreSame(incoming, team.LocalCharacter);
                Assert.Greater(assistStartTime, 0f, "原支援起播偏移不得丢失");
            }
            finally { CombatWarningManager.Unregister(marker); }
            incoming.LifecycleComponent.Die();
            Assert.IsFalse(incoming.Player.Controller.IsPlaying); Assert.IsFalse(incoming.Player.InputEnabled);
            incoming.LifecycleComponent.Revive();
            Assert.IsFalse(incoming.Player.Controller.IsPlaying);
            incoming.ActionBridge.ReturnToRoot();
            Assert.IsTrue(incoming.Player.Controller.IsPlaying);
            MonsterManager.Instance.RecycleMonster(monster);
            Debug.Log("[NR07] 原生支援起手／起播偏移、死亡停止与显式复活回根通过。");
        }
        private static IEnumerator WaitFor(Func<bool> condition, string label, double seconds = 8)
        {
            double end = EditorApplication.timeSinceStartup + seconds;
            while (!condition() && EditorApplication.timeSinceStartup < end) yield return null;
            Assert.IsTrue(condition(), "等待超时：" + label);
        }
        [UnityTearDown] public IEnumerator ExitIfNeeded() { if (Application.isPlaying) yield return new ExitPlayMode(); }
    }
}
