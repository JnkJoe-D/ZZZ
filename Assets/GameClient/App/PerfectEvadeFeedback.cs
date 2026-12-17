using Game.GamePlay;
using Game.Presentation;
using Game.Presentation.VFX.CrossFlash;
using UnityEngine;

namespace Game.App
{
    // 主机根据裁决结果附加成功状态。远端模型只消费视觉，不写入玩法数据。
    internal static class PerfectEvadeFeedback
    {
        private static CombatFeedbackProfile _profile;

        internal static void Prepare()
        {
            _profile = Resources.Load<CombatFeedbackProfile>("CombatBuffs/PerfectEvadeFeedback");
            if (!_profile || !_profile.success)
                Debug.LogError("缺少极限闪避反馈或成功状态配置。");
        }

        internal static void Confirm(PerfectEvadeTriggeredEvent evt)
        {
            if (!_profile || !(evt.Evader is RoleEntity role) || !role) return;
            role.StatusModule?.Buffs?.AddBuff(_profile.success, new BuffApplyContext { Instigator = role });
            if (!role.gameObject.activeInHierarchy || BattleCinematic.OwnsViewport) return;
            Play(role.gameObject);
            if (role == TeamManager.Instance.LocalCharacter && role.CameraController is RoleCameraController camera)
                camera.PlayFeedback(_profile);
        }

        internal static BuffConfigAsset.VisualGroup Remote(GameObject owner, out float duration)
        {
            duration = 0;
            if (!_profile || !_profile.success || !owner || !owner.activeInHierarchy) return null;
            if (!BattleCinematic.OwnsViewport) Play(owner);
            duration = ConfigManager.Instance.Tables.TbBuff.GetOrDefault(_profile.success.logicBuffId)?.BaseDuration ?? 0;
            return duration > 0 ? _profile.success.PlayVisuals(owner) : null;
        }

        private static void Play(GameObject owner)
        {
            var root = owner.transform;
            var center = root.position + _profile.offset;
            if (_profile.flash.Duration > 0)
                CrossFlashManager.Instance.Play(center, root, _profile.offset, _profile.flash);
            if (_profile.particles)
            {
                var burst = Object.Instantiate(_profile.particles, center, root.rotation);
                Object.Destroy(burst, Mathf.Max(.1f, _profile.duration));
            }
            if (_profile.sound) AudioSource.PlayClipAtPoint(_profile.sound, center);
        }
    }
}
