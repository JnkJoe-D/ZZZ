using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ATEditor.Test
{
    /// <summary>M04：只验证内置运动默认链，不修改正式模型／动作或业务装配。</summary>
    public sealed class ActionBuiltinMotionAcceptanceTests
    {
        private readonly List<Object> _owned = new List<Object>();
        private GameObject _actor;
        private Transform _visual;
        private readonly Vector3 _basePosition = new Vector3(2f, 1f, -3f);
        private readonly Quaternion _baseRotation = Quaternion.Euler(10f, 25f, 5f);

        private ActionDirector CreateActor()
        {
            _actor = new GameObject("M04_Actor");
            _owned.Add(_actor);
            _visual = new GameObject("ModelOffsetRoot").transform;
            _visual.SetParent(_actor.transform, false);
            _visual.localPosition = _basePosition;
            _visual.localRotation = _baseRotation;
            _actor.AddComponent<ActionMotionBinding>().VisualRoot = _visual;
            var director = _actor.AddComponent<ActionDirector>();
            director.UpdateAutomatically = false;
            return director;
        }
        private ActionTimeline Timeline(float duration, params ClipBase[] clips)
        {
            var timeline = TestTimelineBuilder.Create(duration);
            _owned.Add(timeline);
            if (clips.Length > 0)
            {
                var track = new MotionWindowTrack();
                track.clips.AddRange(clips);
                timeline.Groups[0].tracks.Add(track);
            }
            return timeline;
        }
        private static DefaultRootMotionHandler Motion(ActionDirector director) =>
            (DefaultRootMotionHandler)director.GetRunner().Context.GetService<IMotionWindowHandler>();
        private void CheckBaseline()
        {
            Assert.That(Vector3.Distance(_visual.localPosition, _basePosition), Is.LessThan(0.0001f));
            Assert.That(Quaternion.Angle(_visual.localRotation, _baseRotation), Is.LessThan(0.001f));
        }

        [TearDown]
        public void Cleanup()
        {
            for (int i = _owned.Count - 1; i >= 0; i--)
            {
                if (_owned[i] is GameObject go) go.GetComponent<ActionDirector>()?.Stop();
            }
            for (int i = _owned.Count - 1; i >= 0; i--)
                if (_owned[i] is GameObject go && go != null) Object.DestroyImmediate(go);
            for (int i = _owned.Count - 1; i >= 0; i--)
                if (_owned[i] != null) Object.DestroyImmediate(_owned[i]);
            _owned.Clear();
        }
        [UnityTearDown]
        public IEnumerator ExitRuntime()
        {
            if (Application.isPlaying) yield return new ExitPlayMode();
        }

        [Test]
        public void NonTopFilterExitKeepsOtherProcessRegistration()
        {
            var director = CreateActor();
            director.Play(Timeline(2f,
                new MotionFilterClip { Duration = 0.3f, localDeltaFilterMode = MotionWindowLocalDeltaFilterMode.ZeroLocalX },
                new MotionFilterClip { StartTime = 0.1f, Duration = 0.8f, localDeltaFilterMode = MotionWindowLocalDeltaFilterMode.ZeroLocalZ }));
            director.Tick(0.1f);
            Motion(director).ApplyRootMotion(Vector3.one, Quaternion.identity);
            Assert.That(Vector3.Distance(_actor.transform.position, new Vector3(1f, 1f, 0f)), Is.LessThan(0.001f));
            director.Tick(0.21f); // A 先退出，B 仍然有效，不能把 B 当栈顶弹掉。
            Motion(director).ApplyRootMotion(Vector3.one, Quaternion.identity);
            Assert.That(Vector3.Distance(_actor.transform.position, new Vector3(2f, 2f, 0f)), Is.LessThan(0.001f));
        }

        [Test]
        public void RawVisualOffsetAndRecoveryUseBoundPoseAndActionTime()
        {
            var director = CreateActor();
            director.Play(Timeline(2f,
                new MotionFilterClip { Duration = 2f, localDeltaFilterMode = MotionWindowLocalDeltaFilterMode.ZeroLocalXZ },
                new VisualOffsetClip { Duration = 0.5f },
                new VisualOffsetRecoverClip { StartTime = 0.5f, Duration = 1f, recoverySpeed = 1f }));
            Motion(director).ApplyRootMotion(new Vector3(0f, 0.1f, 0.4f), Quaternion.identity);
            Assert.That(_actor.transform.position.y, Is.EqualTo(0.1f).Within(0.001f));
            Assert.That(_visual.localPosition.z - _basePosition.z, Is.EqualTo(0.4f).Within(0.001f));
            director.Tick(0.5f);
            Assert.That(_visual.localPosition.z - _basePosition.z, Is.EqualTo(0.4f).Within(0.001f), "不能提前借用进入窗口前的 dt");
            director.Tick(0.1f);
            Assert.That(_visual.localPosition.z - _basePosition.z, Is.EqualTo(0.3f).Within(0.001f));
            director.Pause();
            director.Tick(0.2f);
            Assert.That(_visual.localPosition.z - _basePosition.z, Is.EqualTo(0.3f).Within(0.001f));
            director.Resume();
            director.Speed = 0.5f;
            director.Tick(0.1f);
            Assert.That(_visual.localPosition.z - _basePosition.z, Is.EqualTo(0.25f).Within(0.001f));
            director.Stop();
            CheckBaseline();
        }

        [TestCase(false)]
        [TestCase(true)]
        public void VisualYawCurveSeekAndEndRestoreNonzeroBaseline(bool complete)
        {
            var director = CreateActor();
            director.Play(Timeline(1f, new VisualRotationOffsetClip { Duration = 1f, initialCounterYaw = 90f,
                snapRootOnEnter = false, fadeCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f) }));
            director.Tick(0.25f);
            Assert.That(Quaternion.Angle(_visual.localRotation, Quaternion.Euler(0f, 67.5f, 0f) * _baseRotation), Is.LessThan(0.001f));
            director.Seek(0.5f);
            Assert.That(Quaternion.Angle(_visual.localRotation, Quaternion.Euler(0f, 45f, 0f) * _baseRotation), Is.LessThan(0.001f));
            Assert.That(_actor.transform.position.sqrMagnitude, Is.LessThan(0.000001f));
            if (complete) director.Tick(0.5f); else director.Stop();
            CheckBaseline();
        }

        [Test]
        public void RotationAlignmentAdvancesThroughDirectorAndRespectsPause()
        {
            var director = CreateActor();
            director.Play(Timeline(2f, new RotationFilterClip { Duration = 0.25f, targetRelativeYaw = 90f, alignBlendDuration = 0.5f }));
            director.Tick(0.25f);
            Assert.That(Quaternion.Angle(_actor.transform.rotation, Quaternion.identity), Is.LessThan(0.001f));
            director.Tick(0.25f);
            Assert.That(Quaternion.Angle(_actor.transform.rotation, Quaternion.Euler(0f, 45f, 0f)), Is.LessThan(0.001f));
            director.Pause(); director.Tick(0.5f);
            Assert.That(Quaternion.Angle(_actor.transform.rotation, Quaternion.Euler(0f, 45f, 0f)), Is.LessThan(0.001f));
            director.Resume(); director.Tick(0.25f);
            Assert.That(Quaternion.Angle(_actor.transform.rotation, Quaternion.Euler(0f, 90f, 0f)), Is.LessThan(0.001f));
        }

        [Test]
        public void UnenteredAndAlreadyExitedProcessesDoNotCloseLegacyWindows()
        {
            var director = CreateActor();
            var external = new BorrowedMotion();
            director.ServiceProvider = (type, owner) => type == typeof(IMotionWindowHandler) ? external : null;
            director.Play(Timeline(2f, new VisualOffsetClip { Duration = 0.2f },
                new VisualOffsetClip { StartTime = 1f, Duration = 0.5f }));
            Assert.That(external.ActiveWindows, Is.EqualTo(1));
            director.Tick(0.3f);
            Assert.That(external.ActiveWindows, Is.EqualTo(0));
            director.Stop();
            Assert.That(external.ActiveWindows, Is.EqualTo(0), "OnStop 不能关闭已退出或尚未进入的片段");
            Assert.IsFalse(external.Disposed);
        }

        private ActionDirector CreateNativeActor(out Animator animator)
        {
            var director = CreateActor();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/GameClient/Dependencies/ATEditor/Editor/Resources/DefaultPreviewCharacter.prefab");
            Assert.IsNotNull(prefab);
            var model = Object.Instantiate(prefab, _visual, false);
            animator = model.GetComponentInChildren<Animator>();
            Assert.IsNotNull(animator);
            Assert.IsNotNull(animator.avatar, "真实样例依赖已有 Avatar，不替换为伪播放后端");
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            return director;
        }
        private ActionTimeline NativeTimeline(bool compensate)
        {
            var timeline = Timeline(4f);
            var animation = new UnityEngine.AnimationClip { name = "M04_NativeRoot" };
            _owned.Add(animation);
            animation.SetCurve("", typeof(Animator), "RootT.x", AnimationCurve.Linear(0f, 0f, 4f, 4f));
            foreach (string axis in new[] { "y", "z" })
                animation.SetCurve("", typeof(Animator), "RootT." + axis, AnimationCurve.Constant(0f, 4f, 0f));
            foreach (string axis in new[] { "x", "y", "z", "w" })
                animation.SetCurve("", typeof(Animator), "RootQ." + axis, AnimationCurve.Constant(0f, 4f, axis == "w" ? 1f : 0f));
            var track = new AnimationTrack { isMasterTrack = true };
            track.clips.Add(new AnimationClip { animationClip = animation, Duration = 4f, BlendInDuration = 0f });
            timeline.Groups[0].tracks.Add(track);
            if (compensate)
            {
                var motion = new MotionWindowTrack();
                motion.clips.Add(new MotionFilterClip { Duration = 4f, localDeltaFilterMode = MotionWindowLocalDeltaFilterMode.ZeroLocalXZ });
                motion.clips.Add(new VisualOffsetClip { Duration = 4f });
                timeline.Groups[0].tracks.Add(motion);
            }
            return timeline;
        }

        [UnityTest]
        public IEnumerator NativePlayerLoopUsesDefaultAnimationMotionAndCompensation()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var director = CreateNativeActor(out var animator);
            bool original = animator.applyRootMotion;
            director.UpdateAutomatically = true;
            director.Play(NativeTimeline(true));
            foreach (var frame in Frames(0.2f)) yield return frame;
            Assert.That(director.CurrentTime, Is.GreaterThan(0.05f));
            Assert.That(new Vector2(_actor.transform.position.x, _actor.transform.position.z).sqrMagnitude, Is.LessThan(0.00001f), "物理根水平位移应被过滤，垂直分量保留");
            Assert.That(Vector3.Distance(_visual.localPosition, _basePosition), Is.GreaterThan(0.01f), "实际 Animator 根位移必须抵达默认视觉补偿");
            Assert.IsNotNull(animator.GetComponent<AnimatorRootMotionBridge>());
            director.Pause();
            var pausedPosition = _visual.localPosition;
            foreach (var frame in Frames(0.1f)) yield return frame;
            Assert.That(Vector3.Distance(_visual.localPosition, pausedPosition), Is.LessThan(0.001f));
            director.Resume();
            foreach (var frame in Frames(0.1f)) yield return frame;
            Assert.That(Vector3.Distance(_visual.localPosition, pausedPosition), Is.GreaterThan(0.01f));
            director.Stop();
            CheckBaseline();
            Assert.AreEqual(original, animator.applyRootMotion);

            director.Play(NativeTimeline(false));
            foreach (var frame in Frames(0.15f)) yield return frame;
            var before = _actor.transform.position;
            foreach (var frame in Frames(0.15f)) yield return frame;
            Assert.That(Vector3.Distance(_actor.transform.position, before), Is.GreaterThan(0.01f), "窗口外也须由同一默认运动端提交");
            director.Pause(); before = _actor.transform.position;
            foreach (var frame in Frames(0.1f)) yield return frame;
            Assert.That(Vector3.Distance(_actor.transform.position, before), Is.LessThan(0.001f));
            director.Seek(1f);
            Assert.That(Vector3.Distance(_actor.transform.position, before), Is.LessThan(0.001f));
            director.Resume(); director.ApplyRootMotion = false;
            foreach (var frame in Frames(0.1f)) yield return frame;
            Assert.That(Vector3.Distance(_actor.transform.position, before), Is.LessThan(0.001f));
            director.Stop();
        }

        [UnityTest]
        public IEnumerator NativeExternalMotionOverrideDoesNotInstallDefaultBridge()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var director = CreateNativeActor(out var animator);
            var external = ConfigureNativeOverride(director);
            bool original = animator.applyRootMotion;
            director.UpdateAutomatically = true;
            director.Play(NativeTimeline(false));
            foreach (var frame in Frames(0.15f)) yield return frame;
            Assert.IsNull(animator.GetComponent<AnimatorRootMotionBridge>(), "业务运动覆盖不能同时装配默认运动消费者");
            Assert.That(_actor.transform.position.sqrMagnitude, Is.LessThan(0.00001f));
            director.Stop();
            Assert.AreEqual(original, animator.applyRootMotion);
            Assert.IsFalse(external.Disposed);
        }

        private static IEnumerable Frames(float seconds)
        {
            double deadline = EditorApplication.timeSinceStartup + seconds;
            while (EditorApplication.timeSinceStartup < deadline) yield return null;
        }
        // EnterPlayMode 会跨域；把闭包的创建放在进入后的同步方法里。
        private static BorrowedMotion ConfigureNativeOverride(ActionDirector director)
        {
            var external = new BorrowedMotion();
            director.ServiceProvider = (type, owner) => type == typeof(IMotionWindowHandler) ? external : null;
            return external;
        }

        private sealed class BorrowedMotion : IMotionWindowHandler, IDisposable
        {
            public int ActiveWindows;
            public bool Disposed;
            public void EnableLocalDeltaFilter(MotionWindowLocalDeltaFilterMode mode) { }
            public void DisableLocalDeltaFilter() { }
            public void EnableCollisionMode(RootMotionCollisionMode mode, LayerMask mask) { }
            public void DisableCollisionMode() { }
            public void EnableVisualOffset(MotionWindowVisualOffsetMode mode) => ActiveWindows++;
            public void DisableVisualOffset() => ActiveWindows--;
            public void EnableVisualOffsetRecover(float speed) { }
            public void DisableVisualOffsetRecover() { }
            public void EnableRotationFilter(RotationFilterClip clip) { }
            public void DisableRotationFilter() { }
            public void EnableVisualRotationOffset(VisualRotationOffsetClip clip) { }
            public void UpdateVisualRotationOffset(float normalizedTime) { }
            public void DisableVisualRotationOffset() { }
            public void Dispose() => Disposed = true;
        }
    }
}
