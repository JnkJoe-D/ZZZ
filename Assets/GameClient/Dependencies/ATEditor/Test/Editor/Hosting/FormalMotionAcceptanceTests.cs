using System;
using System.Collections;
using System.Linq;
using ATEditor;
using Game.App;
using Game.GamePlay;
using Game.GamePlay.ActionSystemIntegration;
using Game.GamePlay.ActionSystemIntegration.Role;
using Game.GamePlay.ActionSystemIntegration.Monster;
using Game.GamePlay.ActionSystemIntegration.Editor;
using Game.Presentation;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using NativeInput = UnityEngine.InputSystem.InputSystem;
using RuntimeScenes = UnityEngine.SceneManagement.SceneManager;
using Object = UnityEngine.Object;
using AS = global::ActionSystem;

namespace ATEditor.Test
{
    /// <summary>MR06：正式场景的真实 PlayerLoop；不制作／改写正式动作或原业务资产。</summary>
    public sealed class FormalMotionAcceptanceTests
    {
        [UnityTest]
        public IEnumerator FormalSceneUsesBuiltinMotionAcrossInputPoolingAndReentry()
        {
            EditorSceneManager.OpenScene(FormalActionPaths.ScenePath, OpenSceneMode.Single);
            yield return new EnterPlayMode();
            // 在 EnterPlayMode 之后创建闭包，避免编辑器域重载丢失编译器生成的捕获对象。
            yield return Exercise();
            yield return new ExitPlayMode();
        }
        private static IEnumerator Exercise()
        {
            Application.runInBackground = true;
            var previous = NativeInput.settings;
            var settings = Object.Instantiate(previous);
            settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            NativeInput.settings = settings;
            var keyboard = NativeInput.AddDevice<Keyboard>("MR06_Keyboard");
            var mouse = NativeInput.AddDevice<Mouse>("MR06_Mouse");
            try
            {
                for (int round = 0; round < 2; round++)
                {
                    yield return WaitFor(() => Object.FindObjectOfType<ActionDemoBootstrap>()?.IsReady == true, "正式队伍就绪", 75);
                    var team = TeamManager.Instance;
                    Assert.AreEqual(2, team.PartyMembers.Count);
                    foreach (var member in team.PartyMembers)
                    {
                        var actor = member.Entity as ActionRoleEntity;
                        Assert.IsNotNull(actor);
                        CheckNative(actor, actor.Player);
                        Assert.IsNull(actor.GetComponent<CharacterVisualOffsetComponent>(), "不能自动补挂第二个视觉写入者");
                    }
                    var role = (ActionRoleEntity)team.LocalCharacter;
                    bool walked = false, attacked = false;
                    role.Player.Controller.Started += session => {
                        walked |= session.Action.name.Contains("Walk");
                        attacked |= session.Action.name.Contains("Attack");
                    };
                    var start = role.transform.position;
                    NativeInput.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                    yield return WaitFor(() => walked, "真实移动路由");
                    yield return Seconds(0.4f);
                    Assert.Greater(Vector3.ProjectOnPlane(role.transform.position - start, Vector3.up).magnitude, 0.02f);
                    NativeInput.QueueStateEvent(keyboard, new KeyboardState());
                    yield return WaitFor(() => role.Player.Controller.CurrentSession?.Action == role.RootAction, "松手停步", 10);
                    // 原始方向端口不得借用平滑残留；不修改一般转向的平滑查询。
                    var direction = role.GetComponent<ActionDirector>().GetRunner().Context.GetService<IMotionAlignmentDirectionSource>();
                    Assert.AreEqual(Vector3.zero, direction.GetAlignmentDirection());
                    var rotation = role.transform.rotation;
                    NativeInput.QueueStateEvent(keyboard, new KeyboardState(Key.D));
                    yield return Seconds(0.4f);
                    NativeInput.QueueStateEvent(keyboard, new KeyboardState());
                    yield return WaitFor(() => role.Player.Controller.CurrentSession?.Action == role.RootAction, "转向后停步", 10);
                    Assert.Greater(Quaternion.Angle(role.transform.rotation, rotation), 10f);
                    NativeInput.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
                    yield return Seconds(0.06f);
                    NativeInput.QueueStateEvent(mouse, new MouseState());
                    yield return WaitFor(() => attacked, "真实攻击路由");
                    yield return WaitFor(() => role.Player.Controller.CurrentSession?.Action == role.RootAction, "攻击回根", 12);
                    // 抬高角色只改变测试实例；沿用原重力和 CharacterController 贴地。
                    var cc = role.GetComponent<CharacterController>();
                    cc.enabled = false; role.transform.position += Vector3.up * 2f; cc.enabled = true;
                    ((MovementComponent)role.MovementComponent).ResetVerticalVelocity();
                    // isGrounded 是上次 Move 的结果；直接抬高 Transform 后先刷新本次放置的碰撞状态。
                    Physics.SyncTransforms();
                    cc.Move(Vector3.zero);
                    Assert.IsFalse(cc.isGrounded, "测试实例必须已处于悬空位置");
                    float height = role.transform.position.y;
                    var movement = (MovementComponent)role.MovementComponent;
                    var animator = role.GetComponent<Animator>();
                    Debug.Log($"[MR06 fall begin] actor={role.name} scale={role.Clock.EffectiveScale} gravity={movement.GravityScale} vertical={movement.VerticalVelocity} grounded={cc.isGrounded} enabled={movement.enabled} animator={animator.enabled}/{animator.cullingMode} root={animator.applyRootMotion} playing={role.GetComponent<ActionDirector>().IsPlaying}");
                    yield return Seconds(0.3f);
                    Debug.Log($"[MR06 fall end] y={role.transform.position.y} scale={role.Clock.EffectiveScale} gravity={movement.GravityScale} vertical={movement.VerticalVelocity} grounded={cc.isGrounded} root={animator.applyRootMotion}");
                    Assert.Less(role.transform.position.y, height - 0.05f);
                    yield return WaitFor(() => cc.isGrounded, "原贴地管线", 5);
                    // Space 是正式输入配置中的 SwitchNext，仍经总控、队伍输入和原切人管线。
                    NativeInput.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
                    yield return Seconds(0.06f);
                    NativeInput.QueueStateEvent(keyboard, new KeyboardState());
                    yield return WaitFor(() => team.LocalCharacter != role && !team.IsSwitching, "正式切人", 12);
                    var switched = (ActionRoleEntity)team.LocalCharacter;
                    CheckNative(switched, switched.Player);
                    var monsterConfig = AssetDatabase.LoadAssetAtPath<MonsterConfigAsset>(FormalActionPaths.MonsterConfigPath);
                    var spawn = MonsterManager.Instance.SpawnMonsterAsync(monsterConfig,
                        switched.transform.position + switched.transform.forward * 4f, Quaternion.identity);
                    while (!spawn.IsCompleted) { NativeInput.Update(); yield return null; }
                    Assert.IsFalse(spawn.IsFaulted, spawn.Exception?.ToString());
                    var monster = (ActionMonsterEntity)spawn.Result;
                    monster.BTRunner?.StopTree();
                    CheckNative(monster, monster.Player);
                    // 注入一次真实命中管线，限定验收受击出口，不声称本步骤验证攻击几何。
                    var effect = ConfigManager.Instance.HitEffects.First(item => item.Effects.Any(
                        value => value.EffectTarget == cfg.ZZZ.EffectTarget.Victim && value.HitReaction == cfg.ZZZ.HitReactionType.Light));
                    var hit = HitPipeline.Default.AllocateContext();
                    try
                    {
                        hit.Attacker = switched; hit.Victim = monster; hit.HitEffectConfig = effect;
                        hit.InterruptLevel = 100; hit.HitDirection = switched.transform.forward;
                        HitPipeline.Default.Execute(hit);
                        Assert.IsTrue(hit.ResultFlags.HasFlag(HitResultFlags.Interrupted));
                        Assert.IsTrue(hit.ResolvedHitAction != null);
                    }
                    finally { HitPipeline.Default.ReleaseContext(hit); }
                    yield return Seconds(0.1f);
                    var oldMovement = (MovementComponent)monster.MovementComponent;
                    MonsterManager.Instance.RecycleMonster(monster);
                    Assert.IsFalse(oldMovement.HasRootMotionConsumer);
                    var reuse = MonsterManager.Instance.SpawnMonsterAsync(monsterConfig, switched.transform.position + Vector3.right * 6f, Quaternion.identity);
                    while (!reuse.IsCompleted) { NativeInput.Update(); yield return null; }
                    Assert.IsFalse(reuse.IsFaulted, reuse.Exception?.ToString());
                    var recycled = (ActionMonsterEntity)reuse.Result;
                    Assert.AreSame(monster, recycled, "实际回池再出池，不能用另一只新实例冒充");
                    recycled.BTRunner?.StopTree();
                    CheckNative(recycled, recycled.Player);
                    MonsterManager.Instance.RecycleMonster(recycled);
                    Debug.Log("[MR06] Round " + round + "：正式双角色、移动／停步／转向／攻击／切人、落地、定向受击、怪物回池复用通过。");
                    if (round == 0)
                    {
                        var reload = RuntimeScenes.LoadSceneAsync("ActionDemo");
                        while (!reload.isDone) { NativeInput.Update(); yield return null; }
                        yield return null;
                    }
                }
            }
            finally
            {
                NativeInput.RemoveDevice(keyboard); NativeInput.RemoveDevice(mouse);
                NativeInput.settings = previous; Object.Destroy(settings);
            }
        }
        private static void CheckNative(CharacterEntity actor, AS.ActionSystemPlayer player)
        {
            Assert.IsTrue(player.IsInitialized);
            var movement = (MovementComponent)actor.MovementComponent;
            Assert.IsTrue(movement.UsesExternalRootMotion);
            Assert.IsTrue(movement.HasRootMotionConsumer);
            var director = actor.GetComponent<ActionDirector>();
            Assert.IsInstanceOf<DefaultRootMotionHandler>(director.GetRunner().Context.GetService<IMotionWindowHandler>());
            Assert.IsNull(actor.GetComponentInChildren<AnimatorRootMotionBridge>());
            var binding = actor.GetComponent<ActionMotionBinding>();
            Assert.IsNotNull(binding); Assert.IsNotNull(binding.VisualRoot);
            Assert.AreNotSame(actor.transform, binding.VisualRoot);
        }
        private static IEnumerator WaitFor(Func<bool> predicate, string label, double seconds = 6)
        {
            double end = EditorApplication.timeSinceStartup + seconds;
            while (!predicate() && EditorApplication.timeSinceStartup < end) { NativeInput.Update(); yield return null; }
            Assert.IsTrue(predicate(), "等待超时：" + label);
        }
        private static IEnumerator Seconds(float seconds)
        {
            double end = EditorApplication.timeSinceStartup + seconds;
            while (EditorApplication.timeSinceStartup < end) { NativeInput.Update(); yield return null; }
        }
        [UnityTearDown] public IEnumerator ExitIfNeeded() { if (Application.isPlaying) yield return new ExitPlayMode(); }
    }
}
