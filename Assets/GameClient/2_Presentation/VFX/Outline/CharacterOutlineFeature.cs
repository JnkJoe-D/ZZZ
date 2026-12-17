using ATEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Game.Presentation.VFX
{
    public sealed class CharacterOutlineFeature : ScriptableRendererFeature
    {
        [SerializeField] private Shader shader;
        private Material _material;
        private OutlinePass _pass;

        public override void Create()
        {
            _pass?.Dispose();
            CoreUtils.Destroy(_material);
            _material = shader ? CoreUtils.CreateEngineMaterial(shader) : null;
            _pass = _material ? new OutlinePass(_material) : null;
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData data)
        {
            if (_pass == null || BattleCinematic.OwnsViewport ||
                (CharacterOutlineController.Active.Count == 0 && !CombatFeedbackLens.Screen(data.cameraData.camera, out _)) ||
                data.cameraData.renderType == CameraRenderType.Overlay ||
                data.cameraData.cameraType == CameraType.Reflection) return;
            var input = ScriptableRenderPassInput.Depth;
            if (CombatFeedbackLens.Screen(data.cameraData.camera, out _))
                input |= ScriptableRenderPassInput.Color;
            _pass.ConfigureInput(input);
            renderer.EnqueuePass(_pass);
        }

        protected override void Dispose(bool disposing)
        {
            _pass?.Dispose();
            CoreUtils.Destroy(_material);
        }

        private sealed class OutlinePass : ScriptableRenderPass
        {
            private static readonly int Mask = Shader.PropertyToID("_ActorOutlineMask");
            private static readonly int Tint = Shader.PropertyToID("_ActorOutlineTint");
            private static readonly int Pixel = Shader.PropertyToID("_ActorOutlinePixel");
            private RTHandle _copy;
            internal void Dispose() => _copy?.Release();
            private readonly Material _material;
            public OutlinePass(Material material)
            {
                _material = material;
                renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
            }

            public override void OnCameraSetup(CommandBuffer cmd, ref RenderingData data)
            {
                if (!CombatFeedbackLens.Screen(data.cameraData.camera, out _)) return;
                var desc = data.cameraData.cameraTargetDescriptor;
                desc.depthBufferBits = 0;
                desc.msaaSamples = 1;
                desc.bindMS = false;
                RenderingUtils.ReAllocateIfNeeded(ref _copy, desc, FilterMode.Bilinear, TextureWrapMode.Clamp,
                    name: "_CombatFeedbackCopy");
            }

            public override void Execute(ScriptableRenderContext context, ref RenderingData data)
            {
                var camera = data.cameraData.camera;
                var desc = data.cameraData.cameraTargetDescriptor;
                desc.msaaSamples = 1;
                desc.bindMS = false;
                desc.depthBufferBits = 0;
                desc.colorFormat = RenderTextureFormat.RG16;
                var cmd = CommandBufferPool.Get("角色描边");
                try
                {
                    if (_copy != null && CombatFeedbackLens.Screen(camera, out var screen))
                    {
                        var color = data.cameraData.renderer.cameraColorTargetHandle;
                        cmd.SetGlobalVector("_CombatScreen", screen);
                        Blitter.BlitCameraTexture(cmd, color, _copy);
                        Blitter.BlitCameraTexture(cmd, _copy, color, _material, 2);
                    }
                    bool allocated = false;
                    foreach (var pair in CharacterOutlineController.Active)
                    {
                        if (!pair.Key || !pair.Key.activeInHierarchy) continue;
                        var request = pair.Value.Current();
                        if (request == null) continue;
                        var tint = request.Tint();
                        if (tint.a <= 0) continue;
                        bool started = false;
                        foreach (var part in pair.Value.Parts)
                        {
                            var r = part.Renderer;
                            if (!r || !r.enabled || r.forceRenderingOff || !r.gameObject.activeInHierarchy ||
                                (camera.cullingMask & (1 << r.gameObject.layer)) == 0 ||
                                r.shadowCastingMode == ShadowCastingMode.ShadowsOnly ||
                                (part.Weapon && !request.Profile.weapons)) continue;
                            if (!started)
                            {
                                if (!allocated) cmd.GetTemporaryRT(Mask, desc, FilterMode.Bilinear);
                                allocated = started = true;
                                cmd.SetRenderTarget(Mask);
                                cmd.ClearRenderTarget(false, true, Color.clear);
                            }
                            for (int i = 0; i < part.Submeshes; i++) cmd.DrawRenderer(r, _material, i, 0);
                        }
                        if (!started) continue;
                        CoreUtils.SetRenderTarget(cmd, data.cameraData.renderer.cameraColorTargetHandle);
                        cmd.SetGlobalColor(Tint, tint);
                        cmd.SetGlobalVector(Pixel, new Vector4(1f / desc.width, 1f / desc.height,
                            Mathf.Clamp(request.Width, 1, 8), request.Profile.rim));
                        cmd.DrawProcedural(Matrix4x4.identity, _material, 1, MeshTopology.Triangles, 3);
                        if (request.Profile.sparks > 0 && request.Duration > 0)
                        {
                            var center = pair.Key.transform.position + request.Profile.sparkOffset;
                            cmd.SetGlobalVector("_OutlineBurst", new Vector4(center.x, center.y, center.z,
                                Mathf.Clamp01(request.Age / request.Duration)));
                            cmd.DrawProcedural(Matrix4x4.identity, _material, 3, MeshTopology.Triangles,
                                6 * Mathf.Clamp(request.Profile.sparks, 1, 64));
                        }
                    }
                    if (allocated) cmd.ReleaseTemporaryRT(Mask);
                    context.ExecuteCommandBuffer(cmd);
                }
                finally { CommandBufferPool.Release(cmd); }
            }
        }
    }
}
