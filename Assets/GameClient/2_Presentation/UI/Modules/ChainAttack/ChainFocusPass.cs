using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Game.UI
{
    /// <summary>本机选人时沿居中的角色施加径向模糊，全身构图由虚拟相机完成。</summary>
    internal sealed class ChainFocusPass : ScriptableRenderPass, IDisposable
    {
        private readonly Camera _camera;
        private readonly Material _material;
        private RTHandle _copy;
        private float _start;
        private bool _active;
        internal Vector4 Focus { get; private set; }

        private readonly ChainSelectionView _view;
#if UNITY_EDITOR
        internal int LastRenderedFrame { get; private set; } = -1;
#endif
        internal ChainFocusPass(Camera camera, ChainSelectionView view)
        {
            _camera = camera;
            _view = view;
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
            ConfigureInput(ScriptableRenderPassInput.Color);
            var shader = Resources.Load<Shader>("Shaders/ChainSelectionFocus");
            if (shader) _material = CoreUtils.CreateEngineMaterial(shader);
        }

        internal void SetActive(bool active)
        {
            if (_active == active || (active && (!_material || !_camera))) return;
            _active = active;
            if (active)
            {
                _start = Time.unscaledTime;
                RenderPipelineManager.beginCameraRendering += Enqueue;
            }
            else
            {
                RenderPipelineManager.beginCameraRendering -= Enqueue;
                Focus = Vector4.zero;
                if (_view) _view.SyncFocus(Focus);
                _copy?.Release();
                _copy = null;
            }
        }

        private void Enqueue(ScriptableRenderContext context, Camera camera)
        {
            if (camera != _camera || !camera.TryGetComponent<UniversalAdditionalCameraData>(out var data)) return;
            var settings = _view.Focus;
            float age = Time.unscaledTime - _start;
            float blur = Mathf.Lerp(settings.Burst, settings.Sustain, age / Mathf.Max(.01f, settings.DecaySeconds));
            // 禁用局部放大，避免第二次裁切头脚。SWITCH 遮挡和画面仍共享采样中心。
            Focus = new Vector4(.5f, .5f, 0f, blur);
            _view.SyncFocus(Focus);
            _material.SetVector("_ChainFocus", Focus);
            data.scriptableRenderer.EnqueuePass(this);
        }

        public override void OnCameraSetup(CommandBuffer cmd, ref RenderingData renderingData)
        {
            var desc = renderingData.cameraData.cameraTargetDescriptor;
            desc.depthBufferBits = 0;
            desc.msaaSamples = 1;
            RenderingUtils.ReAllocateIfNeeded(ref _copy, desc, FilterMode.Bilinear, TextureWrapMode.Clamp,
                name: "_ChainFocusCopy");
        }

        public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
        {
            if (!_active || !_material || renderingData.cameraData.camera != _camera) return;
            var color = renderingData.cameraData.renderer.cameraColorTargetHandle;
            var cmd = CommandBufferPool.Get("Chain Selection Focus");
            Blitter.BlitCameraTexture(cmd, color, _copy);
            Blitter.BlitCameraTexture(cmd, _copy, color, _material, 0);
            context.ExecuteCommandBuffer(cmd);
#if UNITY_EDITOR
            LastRenderedFrame = Time.frameCount;
#endif
            CommandBufferPool.Release(cmd);
        }

        public void Dispose()
        {
            SetActive(false);
            CoreUtils.Destroy(_material);
        }
    }
}
