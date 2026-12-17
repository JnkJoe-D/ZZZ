using System;
using System.Collections.Generic;
using MAnimSystem;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Clip = ATEditor.AnimationClip;

namespace Game.Editor.Online
{
    internal sealed class WorldActionMotionSampler : IDisposable
    {
        internal const int SampleRate = 60;
        private readonly Scene _scene;
        private readonly GameObject _owner;
        private readonly Animator _animator;
        private readonly AnimComponent _animation;
        private Vector3 _position;
        private float _yaw;

        public WorldActionMotionSampler(GameObject rolePrefab)
        {
            _scene = EditorSceneManager.NewPreviewScene();
            try
            {
                _owner = (GameObject)PrefabUtility.InstantiatePrefab(rolePrefab, _scene);
                _owner.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                _animator = _owner.GetComponentInChildren<Animator>();
                if (_animator == null || _animator.avatar == null || !_animator.avatar.isValid)
                    throw new InvalidOperationException("动作导出需要角色预制体上的有效 Animator Avatar。");

                _animator.runtimeAnimatorController = null;
                _animator.applyRootMotion = true;
                _animator.fireEvents = false;
                _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                _animation = _animator.GetComponent<AnimComponent>();
                if (_animation == null) _animation = _animator.gameObject.AddComponent<AnimComponent>();
                _animation.Initialize();
                _animation.SetManuallyDriven(true);
            }
            catch
            {
                EditorSceneManager.ClosePreviewScene(_scene);
                throw;
            }
        }

        public WorldActionMotionSample[] SampleClip(Clip clip, float? period = null)
        {
            Reset();
            var state = Play(clip, 0f, 0f);
            _animation.EvaluateManually(0f);
            return Sample(period ?? clip.animationClip.length, state);
        }

        public WorldActionMotionSample[] SampleTimeline(Clip first, Clip recovery, float duration)
        {
            Reset();
            var state = Play(first, 0f, first.BlendInDuration);
            _animation.EvaluateManually(0f);
            return Sample(duration, state, recovery);
        }

        // 按原片段开始顺序推进同一个动画图。片段结束不会自动停层，与 RuntimeAnimationProcess 一致。
        public Transform ResolveBone(ATEditor.HitBoxScopeConfig hit, string clipId)
        {
            var bone = new ATEditor.ATBoneGetter(_owner).GetBone(hit.bindPoint, hit.customBoneName);
            if (bone == _owner.transform)
                throw new InvalidOperationException($"命中片段 {clipId} 无法解析配置的骨骼 {hit.bindPoint} {hit.customBoneName}。");
            return bone;
        }

        public Vector3 BoneOffset(Transform bone) => _owner.transform.InverseTransformVector(
            _animator.transform.rotation * Vector3.Scale(_animator.transform.InverseTransformPoint(bone.position), _animator.transform.lossyScale));

        public WorldActionMotionSample[] SampleAuthoredTimeline(IReadOnlyList<Clip> slots, float duration,
            bool loop, out WorldActionMotionSample[] loopMotion, out WorldActionMotionSample[] entryMotion,
            Action<float> onSample = null)
        {
            Reset();
            var firstCycle = SampleCycle(slots, duration, onSample);
            // 回卷时图里的上一圈动画仍参与混合，采样坐标则以新一圈的起点为零。
            loopMotion = null;
            if (loop)
            {
                loopMotion = SampleCycle(slots, duration, null);
                var nextCycle = SampleCycle(slots, duration, null);
                for (int i = 0; i < loopMotion.Length; i++)
                {
                    // 两条累计曲线在同相位应重合，保留 1 mm 的动画求值精度余量。
                    if (Math.Abs((long)loopMotion[i].xMicrounits - nextCycle[i].xMicrounits) > 1000 ||
                        Math.Abs((long)loopMotion[i].zMicrounits - nextCycle[i].zMicrounits) > 1000)
                        throw new InvalidOperationException($"角色 {_owner.name} 的循环动画 {slots[0].animationClip.name} 在第 2、3 圈相位 {loopMotion[i].timeUs} μs 的位移尚未稳定。");
                }
            }
            // 实际切入的源动画仍有权重。另保存目标动画在完整权重下的位移供切入校验。
            entryMotion = null;
            if (slots.Count > 0 && slots[0].StartTime <= .001f)
            {
                Reset();
                entryMotion = SampleCycle(slots, duration, null, true);
            }
            return firstCycle;
        }

        private WorldActionMotionSample[] SampleCycle(IReadOnlyList<Clip> slots, float duration, Action<float> onSample,
            bool immediateEntry = false)
        {
            var samples = new List<WorldActionMotionSample> { new WorldActionMotionSample() };
            Vector3 position = Vector3.zero;
            float yaw = 0f;
            float cursor = 0f;
            int next = 0;
            void Advance(float end)
            {
                if (end <= cursor) return;
                _animation.EvaluateManually(end - cursor);
                position += _animator.deltaPosition;
                yaw += Mathf.DeltaAngle(0f, _animator.deltaRotation.eulerAngles.y);
                cursor = end;
            }
            int count = Mathf.Max(1, Mathf.CeilToInt(duration * SampleRate));
            for (int step = 1; step <= count; step++)
            {
                float time = step == count ? duration : step / (float)SampleRate;
                while (next < slots.Count && slots[next].StartTime <= time)
                {
                    var slot = slots[next++];
                    Advance(slot.StartTime);
                    if (slot.animationClip == null)
                        throw new InvalidOperationException($"动画片段 {slot.clipId} 缺少已解析的动画引用。");
                    if (slot.overrideMask != null)
                        throw new InvalidOperationException($"动画片段 {slot.clipId} 使用未采样的分层遮罩。");
                    Play(slot, 0f, immediateEntry && slot.StartTime <= .001f ? 0f : slot.BlendInDuration);
                    _animation.EvaluateManually(0f);
                    if (step == 1 && slot.StartTime == 0f) onSample?.Invoke(0f);
                }
                Advance(time);
                onSample?.Invoke(time);
                int timeUs = WorldActionExporter.ToMicroseconds(time);
                if (samples[samples.Count - 1].timeUs == timeUs) continue;
                samples.Add(new WorldActionMotionSample
                {
                    timeUs = timeUs, animationTimeUs = timeUs,
                    xMicrounits = Quantize(position.x, 1_000_000), zMicrounits = Quantize(position.z, 1_000_000),
                    yawMilliDegrees = Quantize(yaw, 1000)
                });
            }
            return samples.ToArray();
        }

        public WorldActionMotionSample[] SampleTransition(Clip source, float sourcePhase, Clip target,
            float targetEntry, float fade)
        {
            if (fade <= 0f) return Array.Empty<WorldActionMotionSample>();
            Reset();
            Play(source, sourcePhase, 0f);
            _animation.EvaluateManually(0f);
            var state = Play(target, targetEntry, fade);
            // 第一次 Evaluate 建立目标图的时间基线。它同时包含仍在播放的源片段根位移。
            return Sample(fade, state);
        }

        private AnimState Play(Clip clip, float phase, float blend)
        {
            var state = _animation.Play(clip.animationClip, (int)clip.layer, blend);
            state.Time = clip.GetResolvedAnimStartOffsetSeconds() + phase;
            _animation.SetLayerSpeed((int)clip.layer, clip.playbackSpeed);
            return state;
        }

        private void Reset()
        {
            _animation.ClearPlayGraph();
            _owner.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            _animator.Rebind();
            _animation.InitializeGraph();
        }

        private WorldActionMotionSample[] Sample(float duration, AnimState state, Clip recovery = null)
        {
            var samples = new List<WorldActionMotionSample>
            {
                new WorldActionMotionSample { animationTimeUs = WorldActionExporter.ToMicroseconds(state.Time) }
            };
            _position = Vector3.zero;
            _yaw = 0f;
            float previous = 0f;
            int steps = Mathf.CeilToInt(duration * SampleRate - 0.0001f);
            int recoveryUs = recovery != null ? WorldActionExporter.ToMicroseconds(
                Mathf.RoundToInt(recovery.StartTime * SampleRate) / (float)SampleRate) : -1;
            for (int step = 1; step <= steps; step++)
            {
                float time = step == steps ? duration : step / (float)SampleRate;
                int timeUs = WorldActionExporter.ToMicroseconds(time);
                _animation.EvaluateManually(time - previous);
                _position += _animator.deltaPosition;
                _yaw += Mathf.DeltaAngle(0f, _animator.deltaRotation.eulerAngles.y);
                samples.Add(new WorldActionMotionSample
                {
                    timeUs = timeUs,
                    animationTimeUs = WorldActionExporter.ToMicroseconds(recovery == null ? state.Time : time),
                    xMicrounits = Quantize(_position.x, 1_000_000),
                    zMicrounits = Quantize(_position.z, 1_000_000),
                    yawMilliDegrees = Quantize(_yaw, 1000)
                });
                if (recovery != null && timeUs == recoveryUs)
                    Play(recovery, 0f, recovery.BlendInDuration);
                previous = time;
            }
            return samples.ToArray();
        }

        private static int Quantize(float value, int scale)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                throw new InvalidOperationException("动画图输出了非有限根位移。");
            return checked((int)Math.Round((double)value * scale));
        }

        public void Dispose()
        {
            _animation.ClearPlayGraph();
            EditorSceneManager.ClosePreviewScene(_scene);
        }
    }
}
