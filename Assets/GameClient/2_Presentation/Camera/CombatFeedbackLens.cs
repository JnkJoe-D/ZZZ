using Cinemachine;
using Game.GamePlay;
using UnityEngine;

namespace Game.Presentation
{
    // 在常规跟随计算之后叠加本帧偏移，不改虚拟相机的基础参数。
    public sealed class CombatFeedbackLens : CinemachineExtension
    {
        private static CombatFeedbackLens _current;
        private CombatFeedbackProfile _profile;
        private RoleEntity _role;
        private Transform _output;
        private float _start;

        internal void Play(CombatFeedbackProfile profile, RoleEntity role, Transform output)
        {
            _profile = profile;
            _role = role;
            _output = output;
            _start = Time.unscaledTime;
            _current = this;
        }

        internal static void Cancel() => _current = null;

        private bool Sample(out float t)
        {
            t = 0;
            if (_current != this) return false;
            if (!_profile || !_role || _role != TeamManager.Instance.LocalCharacter ||
                BattleCinematic.OwnsViewport || !isActiveAndEnabled ||
                (t = (Time.unscaledTime - _start) / Mathf.Max(.01f, _profile.duration)) >= 1)
            {
                Cancel();
                return false;
            }
            return true;
        }

        internal static bool Screen(Camera camera, out Vector4 values)
        {
            values = default;
            var lens = _current;
            if (!lens || lens._output != camera.transform || !lens.Sample(out float t)) return false;
            var p = lens._profile;
            values = new Vector4(p.vignette, p.desaturation, p.blur, Mathf.Clamp01(p.screenCurve.Evaluate(t)));
            return true;
        }

        protected override void PostPipelineStageCallback(CinemachineVirtualCameraBase vcam,
            CinemachineCore.Stage stage, ref CameraState state, float deltaTime)
        {
            if (stage != CinemachineCore.Stage.Finalize || vcam != VirtualCamera || !Sample(out float t)) return;
            var lens = state.Lens;
            lens.FieldOfView = Mathf.Clamp(lens.FieldOfView + _profile.fov * _profile.fovCurve.Evaluate(t), 1, 175);
            state.Lens = lens;
            var forward = state.FinalOrientation * Vector3.forward;
            float distance = Vector3.Distance(state.FinalPosition, _role.transform.position);
            float pull = distance * _profile.pullback * _profile.distanceCurve.Evaluate(t);
            float kick = _profile.kick * Mathf.Sin(t * 45) * Mathf.Exp(-12 * t);
            state.PositionCorrection += state.FinalOrientation * Vector3.up * kick - forward * pull;
        }
    }
}
