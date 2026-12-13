using Game.GamePlay;
using UnityEngine;
using UnityEngine.UI;

namespace Game.UI
{
    /// <summary>艾莲主副位急冻充能。每个新增格独立闪光一次。</summary>
    public sealed class EllenFlashFreezeView : BaseMechanicView
    {
        private const int Capacity = 6;
        private const float Rise = 0.05f;
        private const float Duration = 0.25f;

        [SerializeField] private Image[] _points;
        [SerializeField] private Image[] _lights;

        private int _count = -1;
        private readonly float[] _startedAt = new float[Capacity];
        private bool _flashing;

        public override void BindSlot(int viewSlotIndex, MechanicData? snapshot)
        {
            // 槽位根节点控制显隐。换位只同步快照，不重播已获得的格子。
            StopFlashes();
            _count = -1;
            if (snapshot.HasValue && snapshot.Value.Attribute == AttributeId.Ellen_FlashFreeze)
                UpdateView(snapshot.Value);
            else
                ShowPoints(0);
        }

        public override void UpdateView(MechanicData data)
        {
            if (data.Attribute != AttributeId.Ellen_FlashFreeze) return;

            int next = Mathf.Clamp(data.StackCount, 0, Capacity);
            if (next == _count) return;

            int previous = _count;
            ShowPoints(next);
            _count = next;
            if (previous < 0 || next < previous || data.IsCorrection || !isActiveAndEnabled)
            {
                StopFlashes();
                return;
            }

            // 同批新增格同步起亮。短时间内再得点，之前的格子按各自的时间淡出。
            float now = Time.unscaledTime;
            for (int i = previous; i < next; i++)
            {
                _startedAt[i] = now;
                SetIntensity(_lights[i], 0);
                _lights[i].enabled = true;
            }
            _flashing = true;
        }

        private void ShowPoints(int count)
        {
            for (int i = 0; i < Capacity; i++)
                _points[i].enabled = i < count;
        }

        private void Update()
        {
            if (_flashing) RefreshFlashes(Time.unscaledTime);
        }

#if UNITY_EDITOR
        // 只供独立预览场景逐帧采样，复用正式点亮和淡出逻辑。
        public void PreviewGain(int slot, int previous, int next, float elapsed)
        {
            var data = new MechanicData { Attribute = AttributeId.Ellen_FlashFreeze, StackCount = previous };
            BindSlot(slot, data);
            if (elapsed < 0) return;
            data.StackCount = next;
            UpdateView(data);
            if (_flashing) RefreshFlashes(Time.unscaledTime + elapsed);
        }
#endif

        private void RefreshFlashes(float now)
        {
            _flashing = false;
            for (int i = 0; i < Capacity; i++)
            {
                var light = _lights[i];
                if (!light.enabled) continue;
                float elapsed = now - _startedAt[i];
                if (elapsed >= Duration)
                {
                    StopLight(light);
                    continue;
                }

                _flashing = true;
                SetIntensity(light, elapsed < Rise ? elapsed / Rise :
                    Mathf.SmoothStep(1, 0, Mathf.InverseLerp(Rise, Duration, elapsed)));
            }
        }

        private static void SetIntensity(Image light, float amount)
        {
            light.color = new Color(0.65f, 0.96f, 1, 0.76f * amount);
            light.rectTransform.localScale = Vector3.one * (1 + 0.08f * amount);
        }

        private static void StopLight(Image light)
        {
            light.enabled = false;
            light.rectTransform.localScale = Vector3.one;
        }

        private void OnDisable() => StopFlashes();

        private void StopFlashes()
        {
            if (!_flashing) return;
            foreach (var light in _lights)
                if (light.enabled) StopLight(light);
            _flashing = false;
        }
    }
}
