using Game.GamePlay;
using UnityEngine;
using UnityEngine.UI;

namespace Game.UI
{
    /// <summary>按角色实例显示闪络电压。阈值只控制表现，不参与技能裁决。</summary>
    public sealed class QingYiVoltageView : BaseMechanicView
    {
        private const float Ready = 0.75f;
        private const float NoFlash = -10f;

        [SerializeField] private Image _blue;
        [SerializeField] private Image _gold;

        private static readonly int FillAmount = Shader.PropertyToID("_FillAmount");
        private static readonly int FlashStart = Shader.PropertyToID("_FlashStart");
        private static readonly int PulseHz = Shader.PropertyToID("_PulseHz");
        private Material _material;
        private float _progress = -1;

        public override void OnInit()
        {
            if (_material) return;
            // 同一成员的蓝、金条互斥，共用这一份实例。不同队员不共用可变参数。
            _material = new Material(_blue.material) { hideFlags = HideFlags.HideAndDontSave };
            _blue.material = _gold.material = _material;
        }

        public override void BindSlot(int viewSlotIndex, MechanicData? snapshot)
        {
            float progress = snapshot.HasValue && snapshot.Value.Attribute == AttributeId.QingYi_Voltage
                ? snapshot.Value.Progress : 0f;
            Show(progress, true, Time.time);
        }

        public override void UpdateView(MechanicData data)
        {
            if (data.Attribute != AttributeId.QingYi_Voltage) return;
            Show(data.Progress, data.IsCorrection, Time.time);
        }

        private void Show(float progress, bool silent, float now)
        {
            progress = Mathf.Clamp01(progress);
            if (!silent && _progress == progress) return;

            bool ready = progress >= Ready;
            _blue.enabled = !ready && progress > 0;
            _gold.enabled = ready;
            _material.SetFloat(FillAmount, progress);
            _material.SetFloat(PulseHz, ready ? 1.8f : 0.9f);
            if (silent || !ready || _progress < 0 || !isActiveAndEnabled)
                _material.SetFloat(FlashStart, NoFlash);
            else if (_progress < Ready)
                _material.SetFloat(FlashStart, now);

            _progress = progress;
        }

        private void OnDisable()
        {
            if (_material) _material.SetFloat(FlashStart, NoFlash);
        }

        private void OnDestroy()
        {
            if (!_material) return;
            if (Application.isPlaying) Destroy(_material);
            else DestroyImmediate(_material);
        }

#if UNITY_EDITOR
        // 编辑器隔离预览复用正式组件的层级、切色和填充，独立传入试排时钟。
        public Material PreviewMaterial => _material;

        public void Preview(float progress, float time, float flashStart)
        {
            Show(progress, true, time);
            _material.SetFloat("_PreviewTime", time);
            _material.SetFloat(FlashStart, progress >= Ready ? flashStart : NoFlash);
        }
#endif
    }
}
