using System;
using System.Collections.Generic;
using Game.GamePlay;
using Game.Presentation;
using Game.GamePlay.Online;
using Game.Online.Motion;
using Game.UI;
using UnityEngine;
using MouseInput = UnityEngine.Input;
using Object = UnityEngine.Object;

namespace Game.App
{
    /// <summary>只为本机的选人窗口读输入。确认、超时和关闭均由会话裁决。</summary>
    internal sealed class OnlineChainSelection : IDisposable
    {
        private readonly OnlineWorldSession _world;
        private readonly OnlinePartySettings _settings;
        private readonly ChainSelectionView _view;
        private readonly ChainFocusPass _focus;
        private RoleCameraController _cameraController;
        private readonly List<GameObject> _models = new();
        private readonly List<Canvas> _hidden = new();
        private ulong _window;
        private int _left, _right, _openedFrame;
        private long _durationUs;

        public OnlineChainSelection(OnlineWorldSession world, OnlinePartySettings settings, Camera camera)
        {
            _world = world;
            _settings = settings;
            _view = Object.Instantiate(settings.ChainSelection);
            _focus = new ChainFocusPass(camera, _view);
            _view.gameObject.SetActive(false);
            Refresh();
        }

#if UNITY_EDITOR
        internal string FocusDiagnostics => _window == 0 ? "选人关闭" :
            $"焦点 {_focus.Focus.x:F2}, {_focus.Focus.y:F2}  全身特写 {_cameraController != null}  模糊 {_focus.Focus.w:F3}  渲染帧 {_focus.LastRenderedFrame}";
#endif

        public void Refresh()
        {
            var state = _world.ChainWindow;
            if (state == null || state.Candidates.Count == 0)
            {
                _window = 0;
                CloseShot(false);
                _focus.SetActive(false);
                _view.Close();
                RestoreHud();
                return;
            }
            if (_window == state.WindowId) return;
            _window = state.WindowId;
            _durationUs = (long)(state.DeadlineTick - state.StartTick) * WorldActionMotor.StepUs;
            _openedFrame = Time.frameCount;
            _left = state.Candidates[0];
            _right = state.Candidates[state.Candidates.Count - 1];
            OpenShot();
            _focus.SetActive(true);
            _view.Open(Portrait(_left), Portrait(_right));
            _view.SetTime(_world.ChainRemainingUs, _durationUs);
        }

        private Sprite Portrait(int role)
        {
            foreach (var entry in _settings.Characters)
                if (entry.CharacterDefinitionId == role) return entry.Role.UIConfig.RoleIconCircle;
            return null;
        }

        private void OpenShot()
        {
            var active = TeamManager.Instance.LocalCharacter;
            if (!active || !(active.CameraController is RoleCameraController controller)) return;
            var settings = _view.Focus;
            if (controller.CutToBody(this, settings.Pitch, settings.VerticalFov, settings.BodyCoverage, settings.ReturnSeconds))
                _cameraController = controller;
        }

        private void CloseShot(bool immediate)
        {
            if (_cameraController) _cameraController.EndBodyShot(this, immediate);
            _cameraController = null;
        }

        public void Tick(bool inputEnabled)
        {
            if (_window == 0) return;
            if (!_world.HasChainWindow)
            {
                Refresh();
                return;
            }
            if (!_cameraController) OpenShot();
            Hide(UIManager.Instance.Get<StatusPanelModule>());
            Hide(UIManager.Instance.Get<SkillBtnModule>());
            long remaining = _world.ChainRemainingUs;
            _view.SetTime(remaining, _durationUs);
            if (!inputEnabled || !Application.isFocused || _world.ChainChoicePending ||
                remaining <= 0 || Time.frameCount == _openedFrame) return;

            if (MouseInput.GetMouseButtonDown(2)) _world.TryChooseChain(_window, null);
            else if (MouseInput.GetMouseButtonDown(0)) _world.TryChooseChain(_window, _left);
            else if (MouseInput.GetMouseButtonDown(1)) _world.TryChooseChain(_window, _right);
        }

        private void Hide(UIModuleBase module)
        {
            if (module?.IsVisible != true || !module.View) return;
            var canvas = module.View.Canvas;
            if (!canvas.enabled) return;
            _hidden.Add(canvas);
            canvas.enabled = false;
        }

        private void RestoreHud()
        {
            foreach (var canvas in _hidden)
                if (canvas) canvas.enabled = true;
            _hidden.Clear();
        }

        public void Draw(Camera camera, Dictionary<int, OnlinePartyMemberLink> local, OnlinePartyReplicas replicas)
        {
            if (!_view.isActiveAndEnabled) return;
            _models.Clear();
            foreach (var member in local.Values)
                if (member.Role && member.Visible) _models.Add(member.Role.gameObject);
            replicas.CollectVisibleModels(_models);
            _view.DrawForeground(camera, _models);
        }

        public void Dispose()
        {
            RestoreHud();
            CloseShot(true);
            _focus.Dispose();
            if (_view) Object.Destroy(_view.gameObject);
        }
    }
}
