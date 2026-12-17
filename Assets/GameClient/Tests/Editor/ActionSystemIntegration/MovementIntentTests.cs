using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ActionSystem;
using ActionSystem.InputSystem;
using ActionSystem.Tests.Editor;
using ATEditor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using NativeInput = UnityEngine.InputSystem.InputSystem;

namespace Game.GamePlay.ActionSystemIntegration.Tests
{
    public sealed class MovementIntentTests
    {
        [UnityTest]
        public IEnumerator LatestPhysicalStateWinsWithoutConsumingAttack()
        {
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
            yield return new EnterPlayMode();
            yield return Exercise();
            yield return new ExitPlayMode();
        }

        private static IEnumerator Exercise()
        {
            using var h = new ClosureHarness();
            var previous = NativeInput.settings;
            var settings = h.Own(Object.Instantiate(previous));
            settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            NativeInput.settings = settings;
            var keyboard = NativeInput.AddDevice<Keyboard>("MoveIntent");
            ActionSystemHost host = null;
            ActionSystemPlayer player = null;
            try
            {
                var bindings = AssetDatabase.LoadAssetAtPath<InputBindingAsset>(
                    "Assets/GameClient/1_GamePlay/ActionSystemIntegration/Configuration/PlayerInputBindings/PlayerInputBindings.asset");
                var move = bindings.Bindings.Single(b => b.CodeName == "Move").Definition;
                var attack = bindings.Bindings.Single(b => b.CodeName == "LightAttack").Definition;
                var raw = bindings.Events.Single(b => b.CodeName == "LostRawMove").Definition;
                var smooth = bindings.Events.Single(b => b.CodeName == "LostMove").Definition;
                host = h.Host(bindings, null);
                var idle = h.Action(h.Timeline());
                var walk = h.Action(h.Timeline());
                var run = h.Action(h.Timeline());
                var strike = h.Action(h.Timeline());
                var buffer = h.Action(h.Timeline());

                void Route(ActionConfigAsset source, IRouteTrigger trigger, ActionConfigAsset target)
                {
                    source.Routes.Add(new ActionRoute
                    {
                        TriggerStrategy = trigger,
                        Targets = new List<RouteExecutionTarget> { new ActionRouteTarget { Action = target } }
                    });
                }
                void Window(ActionConfigAsset action, RouteWindow window)
                {
                    var clip = action.Timeline.AddGroup("输入").AddTrack<RouteWindowTrack>().AddClip<RouteWindowClip>(0f);
                    clip.Duration = 0.5f;
                    clip.routewindow = window;
                }
                // 刻意不配置 Held 条件，覆盖闪避后直接起步的路径。
                Window(idle, new ExecuteRouteWindow { Tag = "Start" });
                Window(buffer, new BufferRouteWindow { Tag = "Buffer" });
                Route(idle, new IntentCommandTrigger { RequiredInput = move, RequiredWindow = new ExecuteRouteWindow { Tag = "Start" } }, walk);
                Route(idle, new IntentCommandTrigger { RequiredInput = attack, RequiredWindow = new ExecuteRouteWindow { Tag = "Start" } }, strike);
                Route(buffer, new IntentCommandTrigger { RequiredInput = move, RequiredWindow = new BufferRouteWindow { Tag = "Buffer" } }, walk);
                Route(walk, new SystemEventTrigger { EventType = raw }, idle);
                Route(run, new SystemEventTrigger { EventType = smooth }, idle);
                var preload = host.PreloadAsync(idle, walk, run, strike, buffer);
                yield return ClosureHarness.Wait(preload);
                preload.GetAwaiter().GetResult();
                player = h.Player();
                using var movement = new MovementInput(player);
                var init = player.InitializeAsync(idle, new ActionPlayerInitializationOptions
                    { UpdateMode = ActionSystemUpdateMode.External, InputEnabled = true });
                yield return ClosureHarness.Wait(init);
                init.GetAwaiter().GetResult();
                Assert.IsTrue(movement.IsEnabled, movement.UnavailableReason);
                var controller = player.Controller;
                var results = new List<ActionExecutionResult>();
                controller.RequestExecuted += results.Add;
                void Keys(params Key[] keys)
                {
                    NativeInput.QueueStateEvent(keyboard, new KeyboardState(keys));
                    NativeInput.Update();
                }
                void Expect(ActionConfigAsset expected, string reason)
                {
                    player.Tick(0);
                    Assert.AreSame(expected, controller.CurrentSession.Action, reason);
                }

                Keys();
                player.Tick(0);
                Keys(Key.W);
                Assert.IsTrue(movement.IsPressed, $"W 未按住，设备 {keyboard.wKey.isPressed}，输入连接 {movement.IsEnabled}，控制器 {controller.Inputs.IsPressed(move)}");
                Keys();
                Expect(idle, "同帧松键不执行旧起步");
                Assert.IsTrue(results.Any(r => r.Request.Input.Definition == move && r.Status == ActionExecutionStatus.Canceled));
                Keys(Key.W);
                Keys();
                Keys(Key.D);
                Expect(walk, "同帧松开再按使用最新输入");
                Assert.Greater(movement.Raw.x, 0f);
                Keys(Key.W);
                Keys();
                Keys(Key.D);
                Expect(walk, "重按撤销旧停步");
                Keys();
                Expect(idle, "实际松开正常停步");
                Keys(Key.W);
                Assert.IsTrue(controller.SubmitInput(new InputSignal(attack, InputPhase.Started, Vector2.right, true, 1)).Accepted);
                Keys();
                Expect(strike, "清理移动不影响同批攻击");

                controller.ForcePlay(buffer);
                player.Tick(0);
                results.Clear();
                Keys(Key.W);
                Keys();
                player.Tick(0.6f);
                Assert.IsTrue(results.Any(r => r.Request.Input.Definition == move && r.Status == ActionExecutionStatus.Canceled));
                Expect(buffer, "缓冲出窗不复活旧移动");
                controller.ForcePlay(walk);
                movement.Tick(0.01f);
                Expect(idle, "校正回走路循环会重新停步");
                Keys(Key.W);
                controller.ForcePlay(run);
                Keys();
                movement.Tick(0.01f);
                Expect(run, "跑步等待阻尼衰减");
                for (int i = 0; i < 40; i++) movement.Tick(0.02f);
                Expect(idle, "衰减完成后停步");
                controller.ForcePlay(run);
                movement.Tick(0.01f);
                Expect(idle, "校正回跑步循环不依赖第二次松键");
                Keys(Key.W);
                player.InputEnabled = false;
                Expect(idle, "禁用输入撤销旧起步");
                Keys();
                player.InputEnabled = true;
                Keys(Key.W);
                Expect(walk, "重新启用后可正常起步");
                Keys();
                player.InputEnabled = false;
                Expect(walk, "切出禁用输入同时撤销旧停步事件");
            }
            finally
            {
                player?.Shutdown();
                host?.Shutdown();
                NativeInput.RemoveDevice(keyboard);
                NativeInput.settings = previous;
            }
        }
    }
}
