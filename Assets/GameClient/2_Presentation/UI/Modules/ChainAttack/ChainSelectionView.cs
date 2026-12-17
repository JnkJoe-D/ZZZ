using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Game.UI
{
    /// <summary>战斗内限时选人。剩余时间只由外部世界时钟提供，本地时钟仅用于过渡。</summary>
    public sealed class ChainSelectionView : MonoBehaviour
    {
        public CanvasGroup Fade;
        public Image Word;
        public Image Charge;
        public Image[] Portraits;
        public Image[] Rings;
        public Image[] Flashes;
        public Sprite[] Digits;
        public Image[] Places;
        public Shader SilhouetteShader;
        public Shader SwitchShader;

        [Serializable]
        public sealed class FocusSettings
        {
            [Range(-35f, 35f), InspectorName("选人俯仰角")] public float Pitch = 0f;
            [Range(25f, 80f), InspectorName("垂直 FOV")] public float VerticalFov = 48f;
            [Range(.45f, .9f), InspectorName("全身占画幅比例")] public float BodyCoverage = .76f;
            [Range(.05f, .6f), InspectorName("回拉秒数")] public float ReturnSeconds = .18f;
            [Range(0f, .35f), InspectorName("初始径向模糊")] public float Burst = .2f;
            [Range(0f, .2f), InspectorName("维持径向模糊")] public float Sustain = .07f;
            [Min(.01f), InspectorName("衰减秒数")] public float DecaySeconds = .5f;
        }
        [InspectorName("选人镜头")] public FocusSettings Focus = new();

        internal void SyncFocus(Vector4 value)
        {
            if (_wordMaterial) _wordMaterial.SetVector("_ChainFocus", value);
        }

        private Material _wordMaterial;
        private Material _silhouette;
        private RenderTexture _mask;
        private CommandBuffer _commands;
        private readonly List<GameObject> _models = new();
        private readonly List<Renderer> _renderers = new();
        private readonly List<Renderer> _parts = new();
        private readonly List<Material> _materials = new();
        private float _opened;
        private float _closing;
        private float _fullWidth;
        private int _lastTime;
        private int _maskFrame = -1;

        private void Awake()
        {
            _fullWidth = Charge.rectTransform.sizeDelta.x;
            _wordMaterial = new Material(SwitchShader);
            _silhouette = new Material(SilhouetteShader);
            _commands = new CommandBuffer { name = "Chain Selection Silhouettes" };
            Word.material = _wordMaterial;
        }

        public void Open(Sprite left, Sprite right)
        {
            gameObject.SetActive(true);
            Portraits[0].sprite = left;
            Portraits[1].sprite = right;
            _opened = Time.unscaledTime;
            _closing = -1f;
            _lastTime = -1;
            Fade.alpha = 1f;
            Word.enabled = false;
        }

        public void Close()
        {
            if (!gameObject.activeSelf || _closing >= 0f) return;
            SetTime(0, 1);
            _closing = Time.unscaledTime;
        }

        public void SetTime(long remainingUs, long durationUs)
        {
            float ratio = Mathf.Clamp01((float)remainingUs / durationUs);
            Charge.rectTransform.sizeDelta = new Vector2(_fullWidth * ratio, Charge.rectTransform.sizeDelta.y);
            Charge.enabled = remainingUs > 0;
            int ticks = (int)Math.Min(599999L, (remainingUs + 9999) / 10000);
            if (_lastTime == ticks) return;
            _lastTime = ticks;
            int value = ticks / 6000 * 10000 + ticks % 6000;
            for (int i = Places.Length - 1; i >= 0; --i)
            {
                Sprite digit = Digits[value % 10];
                if (Places[i].sprite != digit) Places[i].sprite = digit;
                value /= 10;
            }
        }

        private void LateUpdate()
        {
            float age = Time.unscaledTime - _opened;
            if (_closing >= 0f)
            {
                Fade.alpha = Mathf.Clamp01(1f - (Time.unscaledTime - _closing) / .2f);
                if (Fade.alpha <= 0f)
                {
                    gameObject.SetActive(false);
                    return;
                }
            }

            float entrance = Mathf.Clamp01((age - .075f) / .125f);
            float pulse = .72f + .28f * Mathf.Cos((age - .2f) * (2f * Mathf.PI / .23f));
            float light = Mathf.Clamp01(1f - Mathf.Abs(age - .16f) / .07f);
            float reveal = Mathf.SmoothStep(0f, 1f, (age - .1f) / .08f);
            for (int i = 0; i < Rings.Length; i++)
            {
                Rings[i].rectTransform.localScale = Vector3.one * (1f + 12f * (1f - entrance) * (1f - entrance));
                Rings[i].color = new Color(1f, 1f, 1f, Mathf.Lerp(.14f, pulse, entrance));
                Portraits[i].color = new Color(1f, 1f, 1f, reveal);
                Flashes[i].color = new Color(1f, .82f, .22f, light * reveal);
            }
            _wordMaterial.SetFloat("_Age", age);
        }

        // 只画角色与怪物实体轮廓。不改模型材质、层级或主相机的剔除设置。
        public void DrawForeground(Camera camera, List<GameObject> models)
        {
            if (!isActiveAndEnabled || _maskFrame == Time.frameCount) return;
            _maskFrame = Time.frameCount;
            int width = Mathf.Max(1, camera.pixelWidth / 2);
            int height = Mathf.Max(1, camera.pixelHeight / 2);
            if (_mask == null || _mask.width != width || _mask.height != height)
            {
                ReleaseMask();
                _mask = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.R8);
                _mask.filterMode = FilterMode.Bilinear;
                _wordMaterial.SetTexture("_Foreground", _mask);
            }

            bool changed = models.Count != _models.Count;
            for (int i = 0; !changed && i < models.Count; ++i) changed = _models[i] != models[i];
            if (changed)
            {
                _models.Clear();
                _models.AddRange(models);
                _renderers.Clear();
                foreach (var model in models)
                {
                    model.GetComponentsInChildren(true, _parts);
                    foreach (var part in _parts)
                        if (part is SkinnedMeshRenderer or MeshRenderer) _renderers.Add(part);
                }
            }
            var vp = GL.GetGPUProjectionMatrix(camera.projectionMatrix, true) * camera.worldToCameraMatrix;
            _silhouette.SetMatrix("_ChainVP", vp);
            _commands.Clear();
            _commands.SetRenderTarget(_mask);
            _commands.ClearRenderTarget(false, true, Color.black);
            foreach (var part in _renderers)
            {
                if (!part || !part.enabled || !part.gameObject.activeInHierarchy || part.forceRenderingOff ||
                    (camera.cullingMask & (1 << part.gameObject.layer)) == 0) continue;
                part.GetSharedMaterials(_materials);
                for (int i = 0; i < _materials.Count; i++)
                {
                    var material = _materials[i];
                    if (material && material.renderQueue <= (int)RenderQueue.GeometryLast)
                        _commands.DrawRenderer(part, _silhouette, i, 0);
                }
            }
            Graphics.ExecuteCommandBuffer(_commands);
            Word.enabled = true;
        }

        private void ReleaseMask()
        {
            if (_mask == null) return;
            _wordMaterial.SetTexture("_Foreground", null);
            RenderTexture.ReleaseTemporary(_mask);
            _mask = null;
        }

        private void OnDisable()
        {
            ReleaseMask();
            _models.Clear();
            _renderers.Clear();
            _parts.Clear();
            _materials.Clear();
            _commands?.Clear();
            _maskFrame = -1;
        }

        private void OnDestroy()
        {
            _commands?.Release();
            if (_silhouette) Destroy(_silhouette);
            if (_wordMaterial) Destroy(_wordMaterial);
        }
    }
}
