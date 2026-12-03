using ActionConfigAsset = global::ActionSystem.ActionConfigAsset;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using ATEditor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using AS = global::ActionSystem;
using Harness = global::ActionSystem.Tests.Editor.ClosureHarness;

namespace Game.GamePlay.ActionSystemIntegration.Samples.BusinessScene.Editor
{
    public sealed class ActionReactionAcceptanceTests
    {
        private Harness _h;
        private AS.ActionSystemHost _host;
        private AS.ActionConfigAsset _root, _hit;

        [SetUp]
        public void SetUp()
        {
            _h = new Harness();
            _host = _h.Host(_h.Bindings(), null);
            _root = _h.Action(_h.Timeline());
            _hit = _h.Action(_h.Timeline());
            _hit.Timeline.isLoop = false;
            Harness.Set(_hit.Timeline, "duration", p => p.floatValue = 1f);
            _hit.CompleteMode = AS.ActionCompleteMode.TransitToAction;
            _hit.CompleteAction = _root;
            AddRoute(_root); AddRoute(_hit);
            AddWindow(_root.Timeline); AddWindow(_hit.Timeline);
        }

        [TearDown]
        public void TearDown()
        {
            // EditMode 不依赖 MonoBehaviour 的销毁回调释放运行时静态会话。
            try { if (_host != null) _host.Shutdown(); }
            finally { _h.Dispose(); }
        }


        private static void AddWindow(ActionTimeline timeline)
        {
            var clip = timeline.AddGroup("RE07").AddTrack<RouteWindowTrack>().AddClip<RouteWindowClip>(0f);
            clip.Duration = timeline.Duration;
            clip.routewindow = new ExecuteRouteWindow { Tag = "ReceiveHit" };
        }

        private void AddRoute(AS.ActionConfigAsset source)
        {
            source.Routes.Add(new AS.ActionRoute
            {
                Priority = 100,
                ArbitrationTiming = AS.RouteArbitrationTiming.Immediate,
                TriggerStrategy = new AS.DirectAssetTrigger { RequiredWindow = new ExecuteRouteWindow { Tag = "ReceiveHit" } },
                Targets = new List<AS.RouteExecutionTarget> { new AS.ActionRouteTarget { Action = _hit } }
            });
        }

        private (ReactionTestActor Actor, AS.ActionSystemPlayer Player, ActorActionBridge Bridge) CreateActor()
        {
            var go = _h.Own(new GameObject("RE07 actor"));
            var actor = go.AddComponent<ReactionTestActor>();
            actor.InitializeForTest(_h.Own(ScriptableObject.CreateInstance<RoleConfigAsset>()));
            var player = go.AddComponent<AS.ActionSystemPlayer>();
            var bridge = _h.Connect(new ActorActionBridge(actor, player));
            return (actor, player, bridge);
        }

        private IEnumerator Initialize(AS.ActionSystemPlayer player, ActorActionBridge bridge,
            IServiceProvider services = null)
        {
            var prepare = bridge.PrepareAsync(_host, new[] { _root, _hit });
            yield return Harness.Wait(prepare);
            Assert.IsTrue(prepare.IsCompletedSuccessfully, prepare.Exception?.ToString());
            var initialize = player.InitializeAsync(_root, new AS.ActionPlayerInitializationOptions
                { UpdateMode = AS.ActionSystemUpdateMode.External, Services = services });
            yield return Harness.Wait(initialize);
            Assert.IsTrue(initialize.IsCompletedSuccessfully, initialize.Exception?.ToString());
            bridge.Connect();
            player.GetComponent<ActionRoleHitReactionComponent>().Bind(bridge);
        }



        [UnityTest]
        public IEnumerator Immediate_RepeatedPlayback_AndTwoActorsUseIndependentSessions()
        {
            var first = CreateActor(); var second = CreateActor();
            yield return Initialize(first.Player, first.Bridge);
            yield return Initialize(second.Player, second.Bridge);
            var receiver = first.Actor.GetComponent<ActionRoleHitReactionComponent>();
            var one = receiver.RequestReaction(_hit);
            Assert.IsTrue(one.Accepted);
            Assert.AreEqual(AS.ActionExecutionStatus.Started, one.Execution?.Status);
            Assert.IsTrue(first.Actor.DataModule.Get<HitReactionRuntimeData>().InHitReaction);
            Assert.AreSame(_root, second.Player.Controller.CurrentSession.Action);
            var two = receiver.RequestReaction(_hit);
            Assert.AreNotSame(one.Session, two.Session);
            Assert.AreNotEqual(one.Session.PlaybackId, two.Session.PlaybackId);
            Assert.AreEqual(AS.ActionSessionState.Interrupted, one.Session.State);
            Assert.IsTrue(first.Actor.DataModule.Get<HitReactionRuntimeData>().InHitReaction);
            first.Player.Tick(1.1f);
            Assert.AreEqual(AS.ActionSessionState.Completed, two.Session.State);
            Assert.IsFalse(first.Actor.DataModule.Get<HitReactionRuntimeData>().InHitReaction);
            Assert.AreSame(_root, first.Player.Controller.CurrentSession.Action);
        }

        [UnityTest]
        public IEnumerator Deferred_RechecksWindowsAndDoesNotMarkHitUntilStarted()
        {
            _root.Routes[0].ArbitrationTiming = AS.RouteArbitrationTiming.Deferred;
            var actor = CreateActor(); yield return Initialize(actor.Player, actor.Bridge);
            var receiver = actor.Actor.GetComponent<ActionRoleHitReactionComponent>();
            var request = receiver.RequestReaction(_hit);
            Assert.IsTrue(request.Accepted); Assert.IsNull(request.Execution);
            Assert.IsFalse(actor.Actor.DataModule.Get<HitReactionRuntimeData>().InHitReaction);
            actor.Player.Tick(0f);
            Assert.AreEqual(AS.ActionExecutionStatus.Started, request.Execution?.Status);
            actor.Player.Controller.ForcePlay(_root);
            _root.Routes[0].TriggerStrategy = new AS.DirectAssetTrigger
                { RequiredWindow = new ExecuteRouteWindow { Tag = "Closed" } };
            actor.Player.Controller.ForcePlay(_root); // 重建路由快照。
            Assert.IsFalse(actor.Bridge.RequestAction(_hit).Accepted);
            Assert.IsFalse(actor.Actor.DataModule.Get<HitReactionRuntimeData>().InHitReaction);
        }

        [UnityTest]
        public IEnumerator UnpreparedTarget_IsRejectedWithoutFallback_AndReleasedBridgeCannotUseReplacementController()
        {
            var actor = CreateActor(); yield return Initialize(actor.Player, actor.Bridge);
            var unprepared = _h.Action(_h.Timeline());
            _root.Routes[0].Targets = new List<AS.RouteExecutionTarget> { new AS.ActionRouteTarget { Action = unprepared } };
            actor.Player.Controller.ForcePlay(_root);
            var request = actor.Bridge.RequestAction(unprepared);
            Assert.IsFalse(request.Accepted);
            StringAssert.Contains("预加载", request.Reason);
            Assert.AreSame(_root, actor.Player.Controller.CurrentSession.Action);
            actor.Player.Shutdown();
            var task = actor.Player.InitializeAsync(_root, new AS.ActionPlayerInitializationOptions
                { UpdateMode = AS.ActionSystemUpdateMode.External });
            yield return Harness.Wait(task);
            Assert.IsFalse(actor.Bridge.IsReady);
            Assert.IsFalse(actor.Bridge.RequestAction(_hit).Accepted);
        }

        [UnityTest]
        public IEnumerator RequestStartTime_OverridesOnlyTheCurrentRequest_AndPureEventsStillExecute()
        {
            _root.SetTransition(_hit, 0.12f, hasStartTime: true, startTime: 0.2f);
            var signal = _h.Own(ScriptableObject.CreateInstance<AS.EventDefinition>());
            var output = _h.Own(ScriptableObject.CreateInstance<AS.EventDefinition>());
            var events = new Events();
            _root.Routes.Add(new AS.ActionRoute
            {
                ArbitrationTiming = AS.RouteArbitrationTiming.Immediate,
                TriggerStrategy = new AS.SystemEventTrigger { EventType = signal,
                    RequiredWindow = new ExecuteRouteWindow { Tag = "ReceiveHit" } },
                Targets = new List<AS.RouteExecutionTarget> { new AS.ActionRouteTarget { Action = _hit } }
            });
            var actor = CreateActor(); yield return Initialize(actor.Player, actor.Bridge, events);
            Assert.IsTrue(actor.Player.Controller.RequestAction(_hit, 0.6f).Accepted);
            Assert.AreEqual(0.6f, actor.Player.Controller.CurrentTime, 0.0001f);
            actor.Player.Controller.ForcePlay(_root);
            Assert.IsTrue(actor.Player.Controller.SignalEvent(signal, 0.5f).Accepted);
            Assert.AreEqual(0.5f, actor.Player.Controller.CurrentTime, 0.0001f);
            actor.Player.Controller.ForcePlay(_root);
            actor.Bridge.RequestAction(_hit);
            Assert.AreEqual(0.2f, actor.Player.Controller.CurrentTime, 0.0001f);
            actor.Player.Controller.ForcePlay(_root);
            Assert.IsTrue(actor.Player.Controller.RequestAction(_hit, 0f).Accepted);
            Assert.AreEqual(0f, actor.Player.Controller.CurrentTime, 0.0001f);
            actor.Player.Controller.ForcePlay(_root);
            _root.Routes[1].Targets = new List<AS.RouteExecutionTarget> { new AS.EventRouteTarget { RouteExecuteEvent = output } };
            actor.Player.Controller.ForcePlay(_root);
            Assert.IsTrue(actor.Player.Controller.SignalEvent(signal, 0.7f).Accepted);
            Assert.AreEqual(1, events.Count);
            Assert.AreSame(_root, actor.Player.Controller.CurrentSession.Action);
            Assert.AreEqual(0.2f, _root.GetTransition(_hit).StartTime, "请求不回写过渡表。");
        }

        [UnityTest]
        public IEnumerator Death_CancelsPendingRequests_AndRootRecoveryIsExplicit()
        {
            _root.Routes[0].ArbitrationTiming = AS.RouteArbitrationTiming.Deferred;
            _root.SetTransition(_root, 0.1f, hasStartTime: true, startTime: 0.3f);
            var actor = CreateActor(); yield return Initialize(actor.Player, actor.Bridge);
            actor.Player.InputEnabled = true;
            var request = actor.Bridge.RequestAction(_hit);
            actor.Actor.LifecycleComponent.Die();
            Assert.IsFalse(actor.Player.InputEnabled);
            Assert.IsFalse(actor.Player.Controller.IsPlaying);
            Assert.AreEqual(AS.ActionExecutionStatus.Canceled, request.Execution?.Status);
            Assert.IsFalse(actor.Bridge.RequestAction(_hit).Accepted);
            actor.Actor.LifecycleComponent.Revive();
            Assert.IsFalse(actor.Player.InputEnabled);
            Assert.IsFalse(actor.Player.Controller.IsPlaying);
            var session = actor.Bridge.ReturnToRoot();
            Assert.AreSame(_root, session.Action);
            Assert.AreEqual(0.3f, actor.Player.Controller.CurrentTime, 0.0001f);
            Assert.IsFalse(actor.Player.InputEnabled);
            actor.Bridge.Dispose();
            Assert.IsFalse(actor.Bridge.IsReady);
        }

        [UnityTest]
        public IEnumerator DeathWhilePreparing_CannotStartLatePlayback()
        {
            _host.Shutdown();
            var loader = new global::ActionSystem.Tests.Editor.ClosureDeferredLoader();
            _host = _h.Host(_h.Bindings(), loader);
            var pending = _h.Action(_h.Timeline("re07/pending"));
            var actor = CreateActor();
            var prepare = actor.Bridge.PrepareAsync(_host, new[] { pending });
            Assert.IsFalse(prepare.IsCompleted);
            actor.Actor.LifecycleComponent.Die();
            loader.Complete("re07/pending", _h.Own(new GameObject("RE07 fx")));
            yield return Harness.Wait(prepare);
            Assert.IsTrue(prepare.IsCanceled);
            Assert.IsFalse(actor.Player.IsInitialized);
            Assert.IsNull(actor.Player.Controller);
        }

        private sealed class Events : IServiceProvider, AS.IActionEventReceiver
        {
            public int Count;
            public object GetService(Type type) => type == typeof(AS.IActionEventReceiver) ? this : null;
            public bool CanReceive(AS.EventDefinition definition) => true;
            public void Receive(AS.EventDefinition definition, AS.RouteExecutionContext context) => Count++;
        }
    }
}
