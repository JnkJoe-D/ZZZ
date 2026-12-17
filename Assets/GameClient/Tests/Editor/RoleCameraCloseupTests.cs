using ATEditor;
using Cinemachine;
using Game.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace Game.Tests.Presentation
{
    [TestFixture]
    public class RoleCameraCloseupTests
    {
        private GameObject _controllerGo;
        private GameObject _vcamGo;
        private RoleCameraController _controller;
        private CinemachineVirtualCamera _vcam;
        private CinemachineFramingTransposer _framing;
        private CinemachinePOV _pov;

        [SetUp]
        public void SetUp()
        {
            _controllerGo = new GameObject("TestRoleCameraController");
            _controller = _controllerGo.AddComponent<RoleCameraController>();

            _vcamGo = new GameObject("TestVirtualCamera");
            _vcam = _vcamGo.AddComponent<CinemachineVirtualCamera>();
            _framing = _vcam.AddCinemachineComponent<CinemachineFramingTransposer>();
            _pov = _vcam.AddCinemachineComponent<CinemachinePOV>();

            _vcam.m_Lens.FieldOfView = 60f;
            _vcam.m_Lens.Dutch = 0f;
            _vcam.PreviousStateIsValid = true;

            _framing.m_CameraDistance = 2.5f;
            _framing.m_ScreenX = 0.38f;
            _framing.m_ScreenY = 0.44f;
            _framing.m_TrackedObjectOffset = new Vector3(0.2f, 0.1f, 0f);
            _framing.m_XDamping = 1.0f;
            _framing.m_YDamping = 0.5f;
            _framing.m_ZDamping = 0.1f;
            _framing.m_DeadZoneWidth = 0.1f;
            _framing.m_DeadZoneHeight = 0.1f;
            _framing.m_DeadZoneDepth = 0.2f;

            _pov.m_VerticalAxis.m_MinValue = -70f;
            _pov.m_VerticalAxis.m_MaxValue = 70f;
            _pov.m_VerticalAxis.Value = 12f;
            _pov.m_VerticalAxis.m_InputAxisName = "Mouse Y";

            _pov.m_HorizontalAxis.m_MinValue = -180f;
            _pov.m_HorizontalAxis.m_MaxValue = 180f;
            _pov.m_HorizontalAxis.m_Wrap = true;
            _pov.m_HorizontalAxis.Value = 170f;
            _pov.m_HorizontalAxis.m_InputAxisName = "Mouse X";

            _controller.AssignVirtualCamera(_vcam);
        }

        [TearDown]
        public void TearDown()
        {
            if (_controllerGo != null) Object.DestroyImmediate(_controllerGo);
            if (_vcamGo != null) Object.DestroyImmediate(_vcamGo);
        }

        [Test]
        public void SetCameraCloseup_InstantCenteredCloseup_AndFastRestore_RestoresAllBaselineValues()
        {
            var settings = new CameraCloseupParams
            {
                TargetFOV = 34f,
                TargetDistance = 1.4f,
                InstantOnEnter = true,
                BlendInSpeed = 10f,
                OverridePitch = true,
                CloseupPitch = -5f,
                OverrideYawOffset = true,
                CloseupYawOffset = 25f, // 170 + 25 = 195 -> -165
                OverrideDutch = true,
                CloseupDutch = -4f,
                OverrideScreenFraming = true,
                CloseupScreenPosition = new Vector2(0.5f, 0.5f),
                CloseupTrackedOffset = Vector3.zero,
                OverrideFollowDamping = true,
                CloseupFollowDamping = Vector3.zero,
                LockRotationInput = true
            };

            _controller.SetCameraCloseup(settings);

            Assert.IsFalse(_vcam.PreviousStateIsValid);
            Assert.AreEqual(34f, _vcam.m_Lens.FieldOfView, 0.001f);
            Assert.AreEqual(-4f, _vcam.m_Lens.Dutch, 0.001f);
            Assert.AreEqual(1.4f, _framing.m_CameraDistance, 0.001f);
            Assert.AreEqual(0.5f, _framing.m_ScreenX, 0.001f);
            Assert.AreEqual(0.5f, _framing.m_ScreenY, 0.001f);
            Assert.AreEqual(Vector3.zero, _framing.m_TrackedObjectOffset);
            Assert.AreEqual(0f, _framing.m_XDamping, 0.001f);
            Assert.AreEqual(0f, _framing.m_YDamping, 0.001f);
            Assert.AreEqual(0f, _framing.m_ZDamping, 0.001f);
            Assert.AreEqual(0f, _framing.m_DeadZoneWidth, 0.001f);
            Assert.AreEqual(0f, _framing.m_DeadZoneHeight, 0.001f);
            Assert.AreEqual(0f, _framing.m_DeadZoneDepth, 0.001f);
            Assert.AreEqual(-5f, _pov.m_VerticalAxis.Value, 0.001f);
            Assert.AreEqual(-165f, _pov.m_HorizontalAxis.Value, 0.01f);
            Assert.AreEqual(string.Empty, _pov.m_HorizontalAxis.m_InputAxisName);
            Assert.AreEqual(string.Empty, _pov.m_VerticalAxis.m_InputAxisName);

            _controller.ResetCameraCloseup(30f, true);

            // 解锁输入应立即生效
            Assert.AreEqual("Mouse X", _pov.m_HorizontalAxis.m_InputAxisName);
            Assert.AreEqual("Mouse Y", _pov.m_VerticalAxis.m_InputAxisName);

            // 模拟快速回归帧步进
            var tickMethod = typeof(RoleCameraController).GetMethod("TickLensStep",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(tickMethod);
            for (int i = 0; i < 40; i++)
            {
                tickMethod.Invoke(_controller, new object[] { 1f / 60f });
            }

            Assert.AreEqual(60f, _vcam.m_Lens.FieldOfView, 0.02f);
            Assert.AreEqual(0f, _vcam.m_Lens.Dutch, 0.02f);
            Assert.AreEqual(2.5f, _framing.m_CameraDistance, 0.02f);
            Assert.AreEqual(0.38f, _framing.m_ScreenX, 0.005f);
            Assert.AreEqual(0.44f, _framing.m_ScreenY, 0.005f);
            Assert.AreEqual(0.2f, _framing.m_TrackedObjectOffset.x, 0.005f);
            Assert.AreEqual(0.1f, _framing.m_TrackedObjectOffset.y, 0.005f);
            Assert.AreEqual(1.0f, _framing.m_XDamping, 0.02f);
            Assert.AreEqual(0.5f, _framing.m_YDamping, 0.02f);
            Assert.AreEqual(0.1f, _framing.m_ZDamping, 0.02f);
            Assert.AreEqual(0.1f, _framing.m_DeadZoneWidth, 0.001f);
            Assert.AreEqual(0.1f, _framing.m_DeadZoneHeight, 0.001f);
            Assert.AreEqual(0.2f, _framing.m_DeadZoneDepth, 0.001f);
            Assert.AreEqual(12f, _pov.m_VerticalAxis.Value, 0.05f);
            Assert.AreEqual(170f, _pov.m_HorizontalAxis.Value, 0.05f);
        }

        [TestCase(0f)]
        [TestCase(-10f)]
        public void BodyShot_CentersAnimatedPose_WithoutChangingBaseCamera(float pitch)
        {
            Transform Bone(string name, Vector3 position)
            {
                var bone = new GameObject(name).transform;
                bone.SetParent(_controllerGo.transform, false);
                bone.localPosition = position;
                return bone;
            }
            Vector3 offset = new Vector3(1.8f, .2f, -.6f);
            var head = Bone("Bip001 Head", offset + Vector3.up * 1.52f);
            var left = Bone("Bip001 L Foot", offset + Vector3.up * .1f);
            Bone("Bip001 R Foot", left.position);
            _controller.SetCameraCloseup(new CameraCloseupParams
            {
                FullBody = true, BodyCoverage = .78f, CloseupPitch = pitch, TargetFOV = 48f, ReturnSeconds = .18f
            });
            var shot = _vcam.GetComponent<CinemachineExtension>();
            Assert.IsNotNull(shot);
            var state = CameraState.Default;
            shot.InvokePostPipelineStageCallback(_vcam, CinemachineCore.Stage.Finalize, ref state, 0f);
            Assert.AreEqual(48f, state.Lens.FieldOfView, .001f);
            Assert.AreEqual(pitch, Mathf.DeltaAngle(0, state.FinalOrientation.eulerAngles.x), .01f);
            Quaternion inverse = Quaternion.Inverse(state.FinalOrientation);
            var top = inverse * (head.position - state.FinalPosition);
            var bottom = inverse * (left.position - state.FinalPosition);
            float tangent = Mathf.Tan(24f * Mathf.Deg2Rad);
            Assert.AreEqual(0f, top.x, .001f);
            Assert.AreEqual(.78f, (top.y + .21f) / (top.z * tangent), .001f);
            Assert.AreEqual(-.78f, (bottom.y - .1f) / (bottom.z * tangent), .001f);
            Assert.AreEqual(60f, _vcam.m_Lens.FieldOfView, .001f);
            Assert.AreEqual(2.5f, _framing.m_CameraDistance, .001f);
            _controller.ResetCameraCloseup(3f);
            Assert.AreEqual("Mouse X", _pov.m_HorizontalAxis.m_InputAxisName);
        }

        [Test]
        public void ResetCameraCloseup_WithRestoreFalse_UnlocksInputAndKeepsCloseupState()
        {
            var settings = new CameraCloseupParams
            {
                TargetFOV = 40f,
                TargetDistance = 1.8f,
                InstantOnEnter = true,
                OverridePitch = true,
                CloseupPitch = 0f,
                LockRotationInput = true
            };

            _controller.SetCameraCloseup(settings);
            Assert.AreEqual(string.Empty, _pov.m_VerticalAxis.m_InputAxisName);

            _controller.ResetCameraCloseup(20f, false);
            var tickMethod = typeof(RoleCameraController).GetMethod("TickLensStep",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(tickMethod);
            tickMethod.Invoke(_controller, new object[] { 0.1f });

            Assert.AreEqual("Mouse X", _pov.m_HorizontalAxis.m_InputAxisName);
            Assert.AreEqual("Mouse Y", _pov.m_VerticalAxis.m_InputAxisName);
            Assert.AreEqual(40f, _vcam.m_Lens.FieldOfView, 0.001f);
            Assert.AreEqual(1.8f, _framing.m_CameraDistance, 0.001f);
            Assert.AreEqual(0f, _pov.m_VerticalAxis.Value, 0.001f);
        }
    }
}
