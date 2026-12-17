using System;
using System.Collections.Generic;
using UnityEngine;

namespace ATEditor
{
    /// <summary>每个模型各自维护描边请求。时间由角色或远端表现宿主推进，渲染不推进时间。</summary>
    public static class CharacterOutlineController
    {
        public sealed class Handle : IDisposable
        {
            internal GameObject Owner;
            internal CharacterOutlineProfile Profile;
            internal float Age, Duration;
            internal bool ExternallySampled;
            public Color Color;
            public float Width, Intensity;
            public int Priority;

            public void Sample(float age, float duration)
            {
                ExternallySampled = true;
                Age = Mathf.Max(0, age);
                Duration = duration;
            }

            internal Color Tint()
            {
                var result = Color;
                float alpha = Profile.fadeIn > 0 ? Mathf.Clamp01(Age / Profile.fadeIn) : 1;
                if (Duration > 0 && Profile.fadeOut > 0)
                    alpha = Mathf.Min(alpha, Mathf.Clamp01((Duration - Age) / Profile.fadeOut));
                float pulse = Profile.frequency <= 0 ? 1 : Mathf.Lerp(Profile.minimum, 1,
                    .5f + .5f * Mathf.Cos(Age * Profile.frequency * 2 * Mathf.PI));
                result *= Intensity * pulse;
                result.a = Color.a * alpha;
                return result;
            }

            public void Dispose()
            {
                if (ReferenceEquals(Owner, null)) return;
                if (Active.TryGetValue(Owner, out var state))
                {
                    state.Requests.Remove(this);
                    if (state.Requests.Count == 0) Active.Remove(Owner);
                }
                Owner = null;
            }
        }

        internal sealed class State
        {
            internal readonly List<Handle> Requests = new();
            internal readonly List<(Renderer Renderer, int Submeshes, bool Weapon)> Parts = new();
            internal State(GameObject owner)
            {
                var root = owner.transform.Find("Visual") ?? owner.transform;
                foreach (var child in owner.GetComponentsInChildren<Transform>(true))
                    if (child.CompareTag("CharacterVisual")) { root = child; break; }
                foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                {
                    Mesh mesh = renderer is SkinnedMeshRenderer skin ? skin.sharedMesh :
                        renderer is MeshRenderer ? renderer.GetComponent<MeshFilter>()?.sharedMesh : null;
                    if (!mesh) continue;
                    bool weapon = false;
                    for (var node = renderer.transform; node && node != root; node = node.parent)
                        if (node.name.IndexOf("weapon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            node.name.IndexOf("wpn", StringComparison.OrdinalIgnoreCase) >= 0) { weapon = true; break; }
                    Parts.Add((renderer, mesh.subMeshCount, weapon));
                }
            }

            internal Handle Current()
            {
                Handle best = null;
                foreach (var request in Requests)
                    if (request.Profile && (best == null || request.Priority >= best.Priority)) best = request;
                return best;
            }
        }

        internal static readonly Dictionary<GameObject, State> Active = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => Active.Clear();

        public static Handle Play(GameObject owner, CharacterOutlineProfile profile, float duration = -1)
        {
            if (!owner || !profile || duration == 0) return null;
            if (!Active.TryGetValue(owner, out var state)) Active.Add(owner, state = new State(owner));
            var request = new Handle
            {
                Owner = owner, Profile = profile, Duration = duration, Priority = profile.priority,
                Color = profile.color, Width = profile.width, Intensity = profile.intensity
            };
            state.Requests.Add(request);
            return request;
        }

        public static void Advance(GameObject owner, float delta)
        {
            if (delta <= 0 || !owner || !Active.TryGetValue(owner, out var state)) return;
            for (int i = state.Requests.Count - 1; i >= 0; i--)
            {
                var item = state.Requests[i];
                if (item.ExternallySampled) continue;
                item.Age += delta;
                if (item.Duration > 0 && item.Age >= item.Duration) item.Dispose();
            }
        }

        public static void Clear(GameObject owner)
        {
            if (!ReferenceEquals(owner, null)) Active.Remove(owner);
        }
    }
}
