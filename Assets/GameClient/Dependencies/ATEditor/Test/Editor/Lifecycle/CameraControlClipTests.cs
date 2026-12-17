using NUnit.Framework;
using UnityEngine;

namespace ATEditor.Test
{
    [TestFixture]
    public class CameraControlClipTests
    {
        private GameObject _ownerGo;
        private MockCameraHandler _mockCameraHandler;
        private ProcessContext _context;

        [SetUp]
        public void SetUp()
        {
            _ownerGo = new GameObject("TestOwner_CameraControl");
            _mockCameraHandler = new MockCameraHandler();
            _context = new ProcessContext(_ownerGo, PlayMode.Runtime, (type, go) =>
            {
                if (type == typeof(ICameraHandler)) return _mockCameraHandler;
                return null;
            });
        }

        [TearDown]
        public void TearDown()
        {
            if (_ownerGo != null)
            {
                Object.DestroyImmediate(_ownerGo);
            }
        }

        [Test]
        public void CameraControlClip_FovTransitionDefaults_PreserveBackwardCompatibility()
        {
            var clip = new CameraControlClip();

            Assert.IsFalse(clip.fullBody);
            Assert.AreEqual(45.0f, clip.targetFOV, 0.001f);
            Assert.AreEqual(3.5f, clip.targetDistance, 0.001f);
            Assert.IsFalse(clip.instantOnEnter);
            Assert.AreEqual(5.0f, clip.blendInSpeed, 0.001f);
            Assert.AreEqual(5.0f, clip.blendOutSpeed, 0.001f);
            Assert.IsTrue(clip.restoreOnExit);

            Assert.IsFalse(clip.overridePitch);
            Assert.AreEqual(10.0f, clip.closeupPitch, 0.001f);
            Assert.IsFalse(clip.overrideYawOffset);
            Assert.AreEqual(0.0f, clip.closeupYawOffset, 0.001f);
            Assert.IsFalse(clip.overrideDutch);
            Assert.AreEqual(0.0f, clip.closeupDutch, 0.001f);
            Assert.IsFalse(clip.overrideScreenFraming);
            Assert.AreEqual(new Vector2(0.5f, 0.5f), clip.closeupScreenPosition);
            Assert.AreEqual(Vector3.zero, clip.closeupTrackedOffset);
            Assert.IsTrue(clip.overrideFollowDamping);
            Assert.AreEqual(Vector3.zero, clip.closeupFollowDamping);
            Assert.IsFalse(clip.lockRotationInput);
        }

        [Test]
        public void CameraControlClip_Clone_CopiesAllFovTransitionFields()
        {
            var clip = new CameraControlClip
            {
                controlMode = CameraControlMode.FovTransition,
                targetFOV = 34.0f,
                fullBody = true,
                bodyCoverage = .72f,
                returnSeconds = .16f,
                targetDistance = 1.6f,
                instantOnEnter = true,
                blendInSpeed = 12.0f,
                blendOutSpeed = 24.0f,
                restoreOnExit = false,
                overridePitch = true,
                closeupPitch = -8.5f,
                overrideYawOffset = true,
                closeupYawOffset = 22.0f,
                overrideDutch = true,
                closeupDutch = -6.0f,
                overrideScreenFraming = true,
                closeupScreenPosition = new Vector2(0.52f, 0.48f),
                closeupTrackedOffset = new Vector3(0f, 0.3f, 0f),
                overrideFollowDamping = true,
                closeupFollowDamping = new Vector3(0.02f, 0.03f, 0.01f),
                lockRotationInput = true
            };

            var clone = (CameraControlClip)clip.Clone();

            Assert.AreNotEqual(clip.clipId, clone.clipId);
            Assert.AreEqual(clip.controlMode, clone.controlMode);
            var body = clone.CreateCloseupParams();
            Assert.IsTrue(body.FullBody);
            Assert.AreEqual(.72f, body.BodyCoverage, .001f);
            Assert.AreEqual(.16f, body.ReturnSeconds, .001f);
            Assert.AreEqual(clip.targetFOV, clone.targetFOV, 0.001f);
            Assert.AreEqual(clip.targetDistance, clone.targetDistance, 0.001f);
            Assert.AreEqual(clip.instantOnEnter, clone.instantOnEnter);
            Assert.AreEqual(clip.blendInSpeed, clone.blendInSpeed, 0.001f);
            Assert.AreEqual(clip.blendOutSpeed, clone.blendOutSpeed, 0.001f);
            Assert.AreEqual(clip.restoreOnExit, clone.restoreOnExit);
            Assert.AreEqual(clip.overridePitch, clone.overridePitch);
            Assert.AreEqual(clip.closeupPitch, clone.closeupPitch, 0.001f);
            Assert.AreEqual(clip.overrideYawOffset, clone.overrideYawOffset);
            Assert.AreEqual(clip.closeupYawOffset, clone.closeupYawOffset, 0.001f);
            Assert.AreEqual(clip.overrideDutch, clone.overrideDutch);
            Assert.AreEqual(clip.closeupDutch, clone.closeupDutch, 0.001f);
            Assert.AreEqual(clip.overrideScreenFraming, clone.overrideScreenFraming);
            Assert.AreEqual(clip.closeupScreenPosition, clone.closeupScreenPosition);
            Assert.AreEqual(clip.closeupTrackedOffset, clone.closeupTrackedOffset);
            Assert.AreEqual(clip.overrideFollowDamping, clone.overrideFollowDamping);
            Assert.AreEqual(clip.closeupFollowDamping, clone.closeupFollowDamping);
            Assert.AreEqual(clip.lockRotationInput, clone.lockRotationInput);
        }

        [Test]
        public void RuntimeCameraControlProcess_FovTransition_ForwardsCloseupParamsAndResetsOnExitAndStop()
        {
            var process = new RuntimeCameraControlProcess();
            var clip = new CameraControlClip
            {
                controlMode = CameraControlMode.FovTransition,
                targetFOV = 35.0f,
                targetDistance = 1.5f,
                instantOnEnter = true,
                blendInSpeed = 10.0f,
                blendOutSpeed = 28.0f,
                restoreOnExit = true,
                overridePitch = true,
                closeupPitch = 4.0f,
                overrideYawOffset = true,
                closeupYawOffset = -15.0f,
                overrideDutch = true,
                closeupDutch = 3.5f,
                overrideScreenFraming = true,
                closeupScreenPosition = new Vector2(0.5f, 0.5f),
                closeupTrackedOffset = new Vector3(0f, 0.25f, 0f),
                overrideFollowDamping = true,
                closeupFollowDamping = Vector3.zero,
                lockRotationInput = true
            };

            process.Initialize(clip, _context);
            process.OnEnable();
            process.OnEnter();

            Assert.AreEqual(1, _mockCameraHandler.SetCloseupCalls.Count);
            var call = _mockCameraHandler.SetCloseupCalls[0];
            Assert.AreEqual(35.0f, call.TargetFOV, 0.001f);
            Assert.AreEqual(1.5f, call.TargetDistance, 0.001f);
            Assert.IsTrue(call.InstantOnEnter);
            Assert.IsTrue(call.OverridePitch);
            Assert.AreEqual(4.0f, call.CloseupPitch, 0.001f);
            Assert.IsTrue(call.OverrideYawOffset);
            Assert.AreEqual(-15.0f, call.CloseupYawOffset, 0.001f);
            Assert.IsTrue(call.OverrideDutch);
            Assert.AreEqual(3.5f, call.CloseupDutch, 0.001f);
            Assert.IsTrue(call.OverrideScreenFraming);
            Assert.AreEqual(new Vector2(0.5f, 0.5f), call.CloseupScreenPosition);
            Assert.AreEqual(new Vector3(0f, 0.25f, 0f), call.CloseupTrackedOffset);
            Assert.IsTrue(call.OverrideFollowDamping);
            Assert.AreEqual(Vector3.zero, call.CloseupFollowDamping);
            Assert.IsTrue(call.LockRotationInput);

            process.OnExit();
            Assert.AreEqual(1, _mockCameraHandler.ResetCloseupCalls.Count);
            Assert.AreEqual(28.0f, _mockCameraHandler.ResetCloseupCalls[0].Speed, 0.001f);
            Assert.IsTrue(_mockCameraHandler.ResetCloseupCalls[0].RestoreState);

            clip.restoreOnExit = false;
            process.OnStop();
            Assert.AreEqual(2, _mockCameraHandler.ResetCloseupCalls.Count);
            Assert.AreEqual(28.0f, _mockCameraHandler.ResetCloseupCalls[1].Speed, 0.001f);
            Assert.IsFalse(_mockCameraHandler.ResetCloseupCalls[1].RestoreState);
        }
    }
}
