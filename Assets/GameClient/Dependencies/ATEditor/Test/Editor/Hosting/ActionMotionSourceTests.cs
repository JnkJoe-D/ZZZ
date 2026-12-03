using System;
using System.Collections;
using System.Collections.Generic;
using ATEditor;
using Game.GamePlay;
using Game.GamePlay.ActionSystemIntegration;
using Game.GamePlay.ActionSystemIntegration.Timeline;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using AS = global::ActionSystem;
using Object = UnityEngine.Object;

namespace ATEditor.Test
{
    public sealed class ActionMotionSourceTests
    {
        private readonly List<Object> _owned = new List<Object>();
        private AS.ActionSystemHost _host;
        private AS.ActionSystemPlayer _player;
        private TimelineServices _services;

        [TearDown]
        public void Cleanup()
        {
            if (_player != null) _player.Shutdown();
            _services?.Dispose(); _services = null;
            if (_host != null) _host.Shutdown();
            foreach (var item in _owned) if (item is GameObject go && go != null) Object.DestroyImmediate(go);
            foreach (var item in _owned) if (item != null) Object.DestroyImmediate(item);
            _owned.Clear(); _player = null; _host = null;
        }
        [UnityTearDown]
        public IEnumerator ExitRuntime() { if (Application.isPlaying) yield return new ExitPlayMode(); }

        [Test]
        public void OldConnectionCannotDisconnectNewConsumer()
        {
            var owner = new GameObject("SourceLease"); _owned.Add(owner);
            owner.AddComponent<Animator>();
            var movement = owner.AddComponent<MovementComponent>();
            var first = movement.BindRootMotion((delta, rotation) => { }, () => true);
            Assert.Throws<InvalidOperationException>(() => movement.BindRootMotion((delta, rotation) => { }, () => true));
            first.Dispose();
            var second = movement.BindRootMotion((delta, rotation) => { }, () => true);
            first.Dispose();
            Assert.IsTrue(movement.HasRootMotionConsumer);
            second.Dispose();
            Assert.IsFalse(movement.HasRootMotionConsumer);
            Assert.IsTrue(movement.UsesExternalRootMotion, "解除连接不得隐式回旧过滤路径");
        }

        [Test]
        public void AlignmentDirectionIsSeparateFromGeneralSmoothedDirection()
        {
            var owner = new GameObject("DirectionContract"); _owned.Add(owner);
            var motor = new DirectionMotor(owner.transform);
            var director = owner.AddComponent<ActionDirector>(); director.UpdateAutomatically = false;
            director.ServiceProvider = (type, go) => type == typeof(ITransformHandler) ? motor : null;
            var timeline = TestTimelineBuilder.Create(1f); _owned.Add(timeline);
            var track = new MotionWindowTrack();
            track.clips.Add(new RotationFilterClip { Duration = 0.1f, exitAlignMode = RotationExitAlignMode.SnapToInputDirection, alignBlendDuration = 0f });
            timeline.Groups[0].tracks.Add(track);
            director.Play(timeline); director.Tick(0.1f);
            Assert.That(Quaternion.Angle(owner.transform.rotation, Quaternion.LookRotation(Vector3.right)), Is.LessThan(0.001f));
            Assert.AreEqual(Vector3.forward, motor.GetInputDirection(true));
        }

        [UnityTest]
        public IEnumerator RealMovementSourcePreservesGravityThroughPauseAndRebind()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var actor = CreateNativeActor();
            var movement = (MovementComponent)actor.MovementComponent;
            var systemConfig = AssetDatabase.LoadAssetAtPath<AS.ActionSystemConfig>(
                "Assets/GameClient/1_GamePlay/ActionSystemIntegration/Configuration/ActionSystemConfig.asset");
            var hostObject = new GameObject("MR04_Host"); _owned.Add(hostObject);
            _host = hostObject.AddComponent<AS.ActionSystemHost>();
            var initializeHost = _host.InitializeAsync(systemConfig);
            while (!initializeHost.IsCompleted) yield return null;
            Assert.IsFalse(initializeHost.IsFaulted);
            _player = actor.gameObject.AddComponent<AS.ActionSystemPlayer>();
            var services = CreateServices(actor);
            _services = new TimelineServices(services, _player);
            var action = CreateAction();
            var initialize = _player.InitializeAsync(action, new AS.ActionPlayerInitializationOptions {
                Services = services, TimelineServiceProvider = _services.Provide, UpdateMode = AS.ActionSystemUpdateMode.External });
            while (!initialize.IsCompleted) yield return null;
            Assert.IsFalse(initialize.IsFaulted, initialize.Exception?.ToString());
            Assert.IsTrue(_player.IsInitialized);
            var director = actor.GetComponent<ActionDirector>();
            Assert.IsInstanceOf<DefaultRootMotionHandler>(director.GetRunner().Context.GetService<IMotionWindowHandler>());
            Assert.IsNull(actor.GetComponentInChildren<AnimatorRootMotionBridge>(), "外部采样不得安装第二个 Animator 桥");
            Assert.IsTrue(movement.HasRootMotionConsumer);
            foreach (var frame in Frames(0.15f)) yield return frame;
            Assert.Less(movement.VerticalVelocity, 0f);
            Assert.Less(actor.transform.position.y, 1000f);
            // 先清零速度，并冻结实体时钟：原重力和动画均不应继续提交位移。
            actor.Clock.LocalScale = 0f;
            _player.Controller.SetPresentationTimeScale(0f);
            movement.ResetVerticalVelocity();
            var frozen = actor.transform.position;
            foreach (var frame in Frames(0.1f)) yield return frame;
            Assert.That(Vector3.Distance(actor.transform.position, frozen), Is.LessThan(0.001f));
            actor.Clock.LocalScale = 1f;
            _player.Controller.SetPresentationTimeScale(1f);
            director.Pause(); movement.ResetVerticalVelocity();
            var paused = actor.transform.position;
            foreach (var frame in Frames(0.15f)) yield return frame;
            Assert.Less(actor.transform.position.y, paused.y - 0.001f, "动作暂停不应停掉未暂停实体的重力");
            Assert.That(Vector2.Distance(new Vector2(actor.transform.position.x, actor.transform.position.z), new Vector2(paused.x, paused.z)), Is.LessThan(0.001f));
            director.Resume(); director.ApplyRootMotion = false; movement.ResetVerticalVelocity();
            var disabled = actor.transform.position;
            foreach (var frame in Frames(0.1f)) yield return frame;
            Assert.Less(actor.transform.position.y, disabled.y - 0.001f);
            Assert.That(Vector2.Distance(new Vector2(actor.transform.position.x, actor.transform.position.z), new Vector2(disabled.x, disabled.z)), Is.LessThan(0.001f));
            director.Stop();
            Assert.IsFalse(movement.HasRootMotionConsumer);
            var stopped = actor.transform.position;
            foreach (var frame in Frames(0.1f)) yield return frame;
            Assert.Less(actor.transform.position.y, stopped.y - 0.001f);
            Assert.That(Vector2.Distance(new Vector2(actor.transform.position.x, actor.transform.position.z), new Vector2(stopped.x, stopped.z)), Is.LessThan(0.001f));
            director.ApplyRootMotion = true;
            Assert.IsTrue(director.Play(action.Timeline));
            Assert.IsTrue(movement.HasRootMotionConsumer);
            actor.gameObject.SetActive(false);
            Assert.IsFalse(movement.HasRootMotionConsumer);
        }

        private MotionSourceTestActor CreateNativeActor()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/GameClient/Dependencies/ATEditor/Editor/Resources/DefaultPreviewCharacter.prefab");
            var go = Object.Instantiate(prefab); _owned.Add(go);
            go.transform.position = Vector3.up * 1000f;
            go.GetComponent<Animator>().cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var visual = new GameObject("MR04_Visual").transform; visual.SetParent(go.transform, false);
            go.AddComponent<ActionMotionBinding>().VisualRoot = visual;
            var actor = go.AddComponent<MotionSourceTestActor>();
            actor.MovementComponent.Init(actor);
            return actor;
        }
        private static ActionServices CreateServices(MotionSourceTestActor actor) =>
            new ActionServices(new EntityAttributeResolver(actor), actor.DataModule, id => null, actor: actor);
        private AS.ActionConfigAsset CreateAction()
        {
            var timeline = TestTimelineBuilder.Create(8f); _owned.Add(timeline);
            var animation = new UnityEngine.AnimationClip { name = "MR04_RootMotion" }; _owned.Add(animation);
            animation.SetCurve("", typeof(Animator), "RootT.x", AnimationCurve.Linear(0f, 0f, 8f, 8f));
            foreach (var axis in new[] { "y", "z" }) animation.SetCurve("", typeof(Animator), "RootT." + axis, AnimationCurve.Constant(0f, 8f, 0f));
            foreach (var axis in new[] { "x", "y", "z", "w" }) animation.SetCurve("", typeof(Animator), "RootQ." + axis, AnimationCurve.Constant(0f, 8f, axis == "w" ? 1f : 0f));
            var track = new AnimationTrack { isMasterTrack = true };
            track.clips.Add(new AnimationClip { animationClip = animation, Duration = 8f, BlendInDuration = 0f });
            timeline.Groups[0].tracks.Add(track);
            var action = ScriptableObject.CreateInstance<AS.ActionConfigAsset>(); _owned.Add(action);
            action.actionTimelineSO = timeline;
            return action;
        }
        private IEnumerable Frames(float seconds)
        {
            double end = EditorApplication.timeSinceStartup + seconds;
            while (EditorApplication.timeSinceStartup < end)
            {
                if (_player != null && _player.IsInitialized)
                {
                    float scale = _player.GetComponent<CharacterEntity>().Clock.EffectiveScale;
                    _player.Tick(Time.deltaTime * scale, scale);
                }
                yield return null;
            }
        }

        private sealed class DirectionMotor : ITransformHandler, IMotionAlignmentDirectionSource
        {
            private readonly DefaultTransformHandler _inner;
            public DirectionMotor(Transform root) => _inner = new DefaultTransformHandler(root) { InputDirection = Vector3.forward };
            public Vector3 GetAlignmentDirection() => Vector3.right;
            public void Move(Vector3 delta) => _inner.Move(delta);
            public void SetPosition(Vector3 value) => _inner.SetPosition(value);
            public Vector3 GetPosition() => _inner.GetPosition();
            public Transform GetTarget() => null;
            public float GetRadius() => _inner.GetRadius();
            public float GetTargetRadius() => 0f;
            public float GetHeight() => _inner.GetHeight();
            public Vector3 GetCenter() => _inner.GetCenter();
            public Collider GetCollider() => _inner.GetCollider();
            public Collider GetTargetCollider() => null;
            public void SetExcludeLayers(LayerMask value) => _inner.SetExcludeLayers(value);
            public LayerMask GetExcludeLayers() => _inner.GetExcludeLayers();
            public void SetRotation(Quaternion value) => _inner.SetRotation(value);
            public void RotateTowards(Quaternion value, float speed) => _inner.RotateTowards(value, speed);
            public Quaternion GetRotation() => _inner.GetRotation();
            public void RotateTo(Vector3 direction, float speed = -1f, Vector3 offset = default) => _inner.RotateTo(direction, speed, offset);
            public void RotateToImmediately(Vector3 direction, Vector3 offset = default) => _inner.RotateToImmediately(direction, offset);
            public void FaceTo(Vector3 direction, float speed = -1f, Vector3 offset = default) => _inner.FaceTo(direction, speed, offset);
            public void FaceToImmediately(Vector3 direction, Vector3 offset = default) => _inner.FaceToImmediately(direction, offset);
            public void FaceToTarget(Transform target, float speed = -1f, Vector3 offset = default) => _inner.FaceToTarget(target, speed, offset);
            public void FaceToTargetImmediately(Transform target, Vector3 offset = default) => _inner.FaceToTargetImmediately(target, offset);
            public Vector3 GetInputDirection(bool camera) => _inner.GetInputDirection(camera);
            public Vector3 GetCameraDirection() => _inner.GetCameraDirection();
        }
    }

    // 仅测试宿主：借用真实实体时钟和 MovementComponent，不实现另一套动作／输入控制器。
    public sealed class MotionSourceTestActor : CharacterEntity
    {
        protected override void InitRequiredComponents() =>
            MovementComponent = GetComponent<MovementComponent>() ?? gameObject.AddComponent<MovementComponent>();
        protected override void SetupGameplayModules() { }
    }
}
