using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Game.UI
{
    /// <summary>只给世界浮标重建遮挡深度，保留主相机中的怪物颜色和原始场景深度。</summary>
    internal sealed class EnemyGaugePass : ScriptableRenderPass, IDisposable
    {
        private readonly RectTransform _bounds;
        private readonly Plane[] _planes = new Plane[6];
        private readonly List<ShaderTagId> _depthTags = new()
        {
            new ShaderTagId("DepthOnly"), new ShaderTagId("UniversalForward"),
            new ShaderTagId("UniversalForwardOnly"), new ShaderTagId("SRPDefaultUnlit")
        };
        private readonly List<ShaderTagId> _uiTags = new()
        {
            new ShaderTagId("SRPDefaultUnlit"), new ShaderTagId("UniversalForward"),
            new ShaderTagId("UniversalForwardOnly")
        };
        private FilteringSettings _occluders;
        private FilteringSettings _gauge;
        private RenderStateBlock _depthOnly;
        private RTHandle _depth;

        internal EnemyGaugePass(RectTransform bounds)
        {
            _bounds = bounds;
            renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;
            profilingSampler = new ProfilingSampler("Enemy Gauge");
            _occluders = new FilteringSettings(RenderQueueRange.opaque, ~LayerMask.GetMask("EnemyVisual", "EnemyGauge"));
            _gauge = new FilteringSettings(RenderQueueRange.transparent, LayerMask.GetMask("EnemyGauge"));

            // 没有 DepthOnly 的材质沿用自身顶点变形和裁切，禁止向相机颜色写入。
            var blend = BlendState.defaultValue;
            var target = blend.blendState0;
            target.writeMask = 0;
            blend.blendState0 = target;
            _depthOnly = new RenderStateBlock(RenderStateMask.Blend | RenderStateMask.Depth | RenderStateMask.Stencil)
            {
                blendState = blend,
                depthState = new DepthState(true, CompareFunction.LessEqual),
                stencilState = StencilState.defaultValue
            };
        }

        public override void OnCameraSetup(CommandBuffer cmd, ref RenderingData renderingData)
        {
            var descriptor = renderingData.cameraData.cameraTargetDescriptor;
            descriptor.colorFormat = RenderTextureFormat.Depth;
            descriptor.depthBufferBits = 24;
            descriptor.useMipMap = false;
            descriptor.autoGenerateMips = false;
            RenderingUtils.ReAllocateIfNeeded(ref _depth, descriptor, name: "_EnemyGaugeDepth");
            ConfigureTarget(renderingData.cameraData.renderer.cameraColorTargetHandle, _depth);
            ConfigureClear(ClearFlag.Depth, Color.clear);
            ConfigureDepthStoreAction(RenderBufferStoreAction.DontCare);
        }

        public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
        {
            var camera = renderingData.cameraData.camera;
            if (_bounds == null || !camera.TryGetCullingParameters(out var parameters)) return;

            // 仅提交浮标矩形与相机之间的遮挡物。使用原投影绘制，保证角色边缘与主画面一致。
            var rect = _bounds.rect;
            Vector3 min = camera.WorldToViewportPoint(_bounds.TransformPoint(rect.min));
            Vector3 max = camera.WorldToViewportPoint(_bounds.TransformPoint(rect.max));
            if (max.x <= min.x || max.y <= min.y) return;
            var crop = Matrix4x4.identity;
            crop.m00 = 1f / (max.x - min.x);
            crop.m11 = 1f / (max.y - min.y);
            crop.m03 = (1f - min.x - max.x) * crop.m00;
            crop.m13 = (1f - min.y - max.y) * crop.m11;
            var matrix = crop * camera.cullingMatrix;
            GeometryUtility.CalculateFrustumPlanes(matrix, _planes);
            _planes[5] = new Plane(-camera.transform.forward, _bounds.position);
            parameters.cullingMatrix = matrix;
            parameters.cullingPlaneCount = _planes.Length;
            for (int i = 0; i < _planes.Length; ++i) parameters.SetCullingPlane(i, _planes[i]);
            // 怪物本身不能参与本次遮挡剔除，也不需要重新计算光照和阴影。
            parameters.cullingOptions = CullingOptions.None;
            var visible = context.Cull(ref parameters);
            var depth = CreateDrawingSettings(_depthTags, ref renderingData, SortingCriteria.CommonOpaque);
            depth.perObjectData = PerObjectData.None;
            context.DrawRenderers(visible, ref depth, ref _occluders, ref _depthOnly);

            var ui = CreateDrawingSettings(_uiTags, ref renderingData, SortingCriteria.CommonTransparent);
            var test = new RenderStateBlock(RenderStateMask.Depth)
            {
                depthState = new DepthState(false, CompareFunction.LessEqual)
            };
            context.DrawRenderers(renderingData.cullResults, ref ui, ref _gauge, ref test);
        }

        public void Dispose()
        {
            _depth?.Release();
            _depth = null;
        }
    }
}
