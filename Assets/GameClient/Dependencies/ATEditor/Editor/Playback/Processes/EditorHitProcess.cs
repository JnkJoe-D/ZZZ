using UnityEngine;

namespace ATEditor.Editor
{
    /// <summary>
    /// 编辑器模式下的伤害检测预览。
    /// 由于编辑器预览环境不具备真实的怪物实体和数值组件，这里仅提供核心的时间轴触发日志提示，
    /// 帮助开发者确认伤害判定逻辑是否按期执行。
    /// </summary>
    [ProcessBinding(typeof(HitClip), PlayMode.EditorPreview)]
    public class EditorHitProcess : ProcessBase<HitClip>
    {
        private GameObject _previewPrefab;
        private Pose[] _initial;
        private int timesChecked = 0;
        private GameObject vfxInstance;
        public GameObject Instance => vfxInstance;
        

        private Vector3 spawnTargetPosition;
        private Quaternion spawnTargetRotation;

        public override void OnEnable()
        {
            base.OnEnable();
        }

        public override void OnEnter()
        {
            timesChecked = 0;
            var plan = clip.ReadSequence();
            _initial = new Pose[plan.rounds.Length];
            for (int i = 0; i < plan.rounds.Length; i++)
            {
                plan.rounds[i].Scope(clip).CaptureMatrix(context.OwnerTransform, context.GetService<IBoneGetter>(),
                    out var pos, out var rot);
                _initial[i] = new Pose(pos, rot);
            }

            if (context.OwnerTransform != null)
            {
                spawnTargetPosition = context.OwnerTransform.position;
                spawnTargetRotation = context.OwnerTransform.rotation;
            }
            else
            {
                spawnTargetPosition = Vector3.zero;
                spawnTargetRotation = Quaternion.identity;
            }

            RefreshPreview();
            LogDue(clip.StartTime);
        }

        private void RefreshPreview()
        {
            var prefab = clip.SelectedVisual?.hitVFXPrefab;
            if (_previewPrefab == prefab && vfxInstance != null)
            {
                UpdateTransform();
                return;
            }
            if (vfxInstance != null) EditorVFXManager.Instance.Return(vfxInstance);
            _previewPrefab = prefab;
            vfxInstance = prefab == null ? null : EditorVFXManager.Instance.Spawn(prefab, GetPreviewPosition(), GetPreviewRotation());
            UpdateTransform();
        }

        public override void OnUpdate(float currentTime, float deltaTime)
        {
            LogDue(currentTime);
            RefreshPreview();
            if (vfxInstance == null) return;
            var plan = clip.ReadSequence();
            int i = Mathf.Clamp(clip.selectedDetectIndex, 0, plan.rounds.Length - 1);
            var row = plan.rounds[i];
            int j = Mathf.Clamp(clip.selectedStrikeIndex, 0, row.strikes.Length - 1);
            float age = currentTime - clip.StartTime - plan.RoundTime(i, clip.Duration) - row.StrikeTime(j);
            vfxInstance.SetActive(age >= 0);
            if (age >= 0) EditorVFXManager.Instance.Sample(vfxInstance, age);
        }

        private void LogDue(float time)
        {
            var plan = clip.ReadSequence();
            while (timesChecked < plan.rounds.Length &&
                   clip.StartTime + plan.RoundTime(timesChecked, clip.Duration) <= time + 0.000001f)
            {
                int i = timesChecked++;
                var row = plan.rounds[i];
                var labels = new string[row.strikes.Length];
                for (int j = 0; j < labels.Length; j++)
                    labels[j] = $"+{row.StrikeTime(j):0.###}s {plan.Resolve(i, j).hitEffectId}";
                ATLog.Info($"打击预览 {clip.clipName} 第 {i + 1} 轮 {string.Join(" / ", labels)}");
            }
        }

        public override void OnExit()
        {
            if (vfxInstance != null)
            {
                EditorVFXManager.Instance.Return(vfxInstance);
                vfxInstance = null;
            }
        }

        public override void OnStop()
        {
            if (vfxInstance != null)
            {
                EditorVFXManager.Instance.Return(vfxInstance);
                vfxInstance = null;
            }
        }

        private Vector3 GetPreviewPosition()
        {
            var detect = clip.SelectedVisual;
            if (detect == null) return spawnTargetPosition;
            Vector3 localOffset = new Vector3(detect.hitVFXPreviewOffsetXZ.x, detect.hitVFXHeight, detect.hitVFXPreviewOffsetXZ.y);
            return spawnTargetPosition + spawnTargetRotation * localOffset;
        }

        private Quaternion GetPreviewRotation()
        {
            return spawnTargetRotation;
        }

        public void ForceUpdateTransform()
        {
            RefreshPreview();
        }

        private void UpdateTransform()
        {
            if (vfxInstance == null) return;
            var detect = clip.SelectedVisual;
            if (detect != null)
            {
                vfxInstance.transform.localScale = detect.hitVFXScale;
            }
            vfxInstance.transform.SetPositionAndRotation(GetPreviewPosition(), GetPreviewRotation());
        }

        public void GetCurrentRelativeOffset(out float height, out Vector2 offsetXZ)
        {
            var detect = clip.SelectedVisual;
            height = detect != null ? detect.hitVFXHeight : 1.0f;
            offsetXZ = detect != null ? detect.hitVFXPreviewOffsetXZ : Vector2.zero;

            if (vfxInstance == null) return;

            Vector3 localPos = Quaternion.Inverse(spawnTargetRotation) * (vfxInstance.transform.position - spawnTargetPosition);
            height = localPos.y;
            offsetXZ = new Vector2(localPos.x, localPos.z);
        }

        public bool TryGetDetectionStart(int index, out Vector3 start)
        {
            bool found = _initial != null && index >= 0 && index < _initial.Length;
            start = found ? _initial[index].position : Vector3.zero;
            return found;
        }

        public void GetHitBoxMatrix(out Vector3 pos, out Quaternion rot)
        {
            var scope = clip.SelectedRound.Scope(clip);
            int i = clip.selectedDetectIndex;
            if (_initial != null && i >= 0 && i < _initial.Length)
            {
                var start = _initial[i];
                scope.CalculateMatrix(context.OwnerTransform, context.GetService<IBoneGetter>(), start.position,
                    start.rotation, out pos, out rot);
            }
            else scope.CaptureMatrix(context.OwnerTransform, context.GetService<IBoneGetter>(), out pos, out rot);
        }
    }
}
