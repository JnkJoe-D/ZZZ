using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ATEditor
{
    [ProcessBinding(typeof(VisualFadingClip), PlayMode.Runtime | PlayMode.EditorPreview)]
    public class RuntimeVisualFadingProcess : ProcessBase<VisualFadingClip>
    {
        private readonly List<(Renderer Renderer, bool Hidden)> _original = new();
        private readonly List<Mesh> _snapshots = new();
        private GameObject _effect;
        private LineRenderer _line;
        private Material _ribbon, _ghost;
        private Vector3 _origin;
        private static readonly int Progress = Shader.PropertyToID("_Progress");

        public override void OnEnter()
        {
            Restore();
            if (context.Owner == null) return;
            Transform root = null;
            foreach (var child in context.Owner.GetComponentsInChildren<Transform>(true))
                if (child.CompareTag("CharacterVisual")) { root = child; break; }
            if (!root) root = context.OwnerTransform.Find("Visual") ?? context.OwnerTransform;
            _origin = context.OwnerTransform.position + Vector3.up * .95f;
            if (!clip.Inverse && clip.travelShader && clip.travelShader.isSupported)
            {
                _effect = new GameObject("穿越轨迹") { hideFlags = HideFlags.HideAndDontSave, layer = root.gameObject.layer };
                _ribbon = new Material(clip.travelShader) { hideFlags = HideFlags.HideAndDontSave };
                _ghost = new Material(_ribbon) { hideFlags = HideFlags.HideAndDontSave };
                _ghost.SetFloat("_Ghost", 1);
                _line = _effect.AddComponent<LineRenderer>();
                _line.sharedMaterial = _ribbon;
                _line.shadowCastingMode = ShadowCastingMode.Off;
                _line.receiveShadows = false;
                _line.useWorldSpace = true;
                _line.positionCount = 2;
                _line.startWidth = 1.15f;
                _line.endWidth = 1.65f;
                _line.SetPosition(0, _origin);
                _line.SetPosition(1, _origin);
            }
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (clip.TargetType == RendererTargetType.SkinnedMeshRenderer && !(r is SkinnedMeshRenderer) ||
                    clip.TargetType == RendererTargetType.MeshRenderer && !(r is MeshRenderer)) continue;
                _original.Add((r, r.forceRenderingOff));
                if (_ghost && !context.IsSeeking && !r.forceRenderingOff && r.enabled && r.gameObject.activeInHierarchy &&
                    r is SkinnedMeshRenderer skin && skin.sharedMesh) Snapshot(skin);
                r.forceRenderingOff = !clip.Inverse;
            }
        }

        // 仅在起点冻结一次姿势，原模型骨骼和挂点仍由 Animator 推进。
        private void Snapshot(SkinnedMeshRenderer skin)
        {
            var mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
            _snapshots.Add(mesh);
            skin.BakeMesh(mesh);
            var copy = new GameObject("起点残影") { hideFlags = HideFlags.HideAndDontSave, layer = skin.gameObject.layer };
            copy.transform.SetParent(_effect.transform, false);
            copy.transform.SetPositionAndRotation(skin.transform.position, skin.transform.rotation);
            copy.transform.localScale = skin.transform.lossyScale;
            copy.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = copy.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var materials = new Material[mesh.subMeshCount];
            for (int i = 0; i < materials.Length; ++i) materials[i] = _ghost;
            renderer.sharedMaterials = materials;
        }

        public override void OnUpdate(float currentTime, float deltaTime)
        {
            if (!_line || context.OwnerTransform == null) return;
            float t = Mathf.InverseLerp(clip.StartTime, clip.EndTime, currentTime);
            var tip = context.OwnerTransform.position + Vector3.up * .95f;
            _line.SetPosition(0, Vector3.Lerp(_origin, tip, Mathf.SmoothStep(0, .92f, Mathf.InverseLerp(.55f, 1, t))));
            _line.SetPosition(1, tip);
            _ghost.SetFloat(Progress, t);
            _ribbon.SetFloat(Progress, t);
        }

        public override void OnSeek(float targetTime)
        {
            if (_original.Count == 0) OnEnter();
            OnUpdate(targetTime, 0);
        }

        private static void Release(Object obj)
        {
            if (!obj) return;
            if (Application.isPlaying) Object.Destroy(obj);
            else Object.DestroyImmediate(obj);
        }

        private void Restore()
        {
            foreach (var item in _original)
                if (item.Renderer) item.Renderer.forceRenderingOff = item.Hidden;
            _original.Clear();
            if (_effect) _effect.SetActive(false);
            Release(_effect);
            Release(_ghost);
            Release(_ribbon);
            foreach (var mesh in _snapshots) Release(mesh);
            _snapshots.Clear();
            _effect = null;
            _line = null;
            _ghost = _ribbon = null;
        }

        public override void OnExit() => Restore();
        public override void OnStop() => Restore();
        public override void OnDisable() => Restore();
        public override void Reset() { Restore(); base.Reset(); }
    }
}
