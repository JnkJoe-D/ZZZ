using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Playables;

namespace ATEditor.Runtime
{
    /// <summary>
    /// SO 时间轴的准备会话。结果只读共享，Process 和播放进度仍由每个 Runner 创建。
    /// 结束会话前先停止使用这些副本的播放；取消单个等待者不应 Dispose 此会话。
    /// </summary>
    public sealed class TimelinePreparationSession : IDisposable
    {
        private sealed class TimelineReferenceComparer : IEqualityComparer<ActionTimeline>
        {
            public bool Equals(ActionTimeline x, ActionTimeline y) => ReferenceEquals(x, y);
            public int GetHashCode(ActionTimeline value) => RuntimeHelpers.GetHashCode(value);
        }

        private readonly CachedAssetLoader _loader;
        private readonly Dictionary<ActionTimeline, ActionTimeline> _prepared = new(new TimelineReferenceComparer());
        private readonly Dictionary<ActionTimeline, TaskCompletionSource<ActionTimeline>> _pending = new(new TimelineReferenceComparer());
        private readonly List<ActionTimeline> _copies = new();
        private bool _disposed;

        public IAssetLoader AssetLoader => _loader;
        public bool IsDisposed => _disposed;

        internal TimelinePreparationSession(IAssetLoader backend)
        {
            _loader = new CachedAssetLoader(backend);
        }

        /// <summary>同一源 SO 共用任务与准备结果；不按动作 ID 合并。主线程调用。</summary>
        public Task<ActionTimeline> PrepareAsync(ActionTimeline source)
        {
            EnsureActive();
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (_prepared.TryGetValue(source, out var prepared) && prepared != null) return Task.FromResult(prepared);
            if (_pending.TryGetValue(source, out var pending)) return pending.Task;
            var completion = new TaskCompletionSource<ActionTimeline>();
            _pending.Add(source, completion);
            _ = PrepareCoreAsync(source, completion);
            return completion.Task;
        }

        /// <summary>播放前只查就绪结果；不触发加载，未准备时返回 false。</summary>
        public bool TryGetPrepared(ActionTimeline source, out ActionTimeline prepared)
        {
            EnsureActive();
            prepared = null;
            return source != null && _prepared.TryGetValue(source, out prepared) && prepared != null;
        }

        private async Task PrepareCoreAsync(ActionTimeline source, TaskCompletionSource<ActionTimeline> completion)
        {
            ActionTimeline copy = null;
            try
            {
                // Unity 复制序列化树及 SerializeReference，保留原 clipId 和直接 Unity 资源引用。
                // 不使用制作时会重新分配 clipId 的 Clone，也不通过 JSON 丢失直接引用。
                copy = UnityEngine.Object.Instantiate(source);
                copy.name = source.name;
                copy.hideFlags = HideFlags.DontSave;
                copy.Id = source.Id; // Id 当前是非序列化属性。
                _copies.Add(copy);
                await ResolveMissingAssetsAsync(copy);
                EnsureActive();
                _prepared[source] = copy;
                _pending.Remove(source);
                completion.TrySetResult(copy);
            }
            catch (Exception error)
            {
                _pending.Remove(source);
                _copies.Remove(copy);
                DestroyCopy(copy);
                if (_disposed || error is OperationCanceledException) completion.TrySetCanceled();
                else completion.TrySetException(error);
            }
        }

        private async Task ResolveMissingAssetsAsync(ActionTimeline timeline)
        {
            foreach (var track in timeline.AllTracks)
            {
                if (track?.clips == null) continue;
                foreach (var clip in track.clips)
                {
                    EnsureActive();
                    if (clip is AnimationClip animation)
                    {
                        animation.animationClip = await ResolveAsync(animation.animationClip, animation.clipRef);
                        animation.overrideMask = await ResolveAsync(animation.overrideMask, animation.maskRef);
                    }
                    else if (clip is VFXClip vfx)
                        vfx.effectPrefab = await ResolveAsync(vfx.effectPrefab, vfx.vfxRef);
                    else if (clip is SpawnClip spawn)
                        spawn.prefab = await ResolveAsync(spawn.prefab, spawn.prefabRef);
                    else if (clip is HitClip hit && hit.detects != null)
                    {
                        foreach (var detect in hit.detects)
                        {
                            if (detect == null) continue;
                            detect.hitVFXPrefab = await ResolveAsync(detect.hitVFXPrefab, detect.hitVFXRef);
                            detect.hitAudioClip = await ResolveAsync(detect.hitAudioClip, detect.hitAudioRef);
                        }
                    }
                    else if (clip is AudioClip audio)
                    {
                        if (audio.audioRefs == null) continue;
                        audio.audioClips ??= new List<UnityEngine.AudioClip>();
                        // 保持随机音频列表的原索引和已有直接引用，不像 JSON 恢复流程那样清空。
                        while (audio.audioClips.Count < audio.audioRefs.Count) audio.audioClips.Add(null);
                        for (int i = 0; i < audio.audioRefs.Count; i++)
                            audio.audioClips[i] = await ResolveAsync(audio.audioClips[i], audio.audioRefs[i]);
                    }
                    else if (clip is CameraAnimationClip camera)
                    {
                        camera.cameraPrefab = await ResolveAsync(camera.cameraPrefab, camera.cameraRef);
                        camera.timelineAsset = await ResolveAsync<PlayableAsset>(camera.timelineAsset, camera.timelineRef);
                    }
                }
            }
        }

        private async Task<T> ResolveAsync<T>(T existing, ActionAssetReference reference) where T : UnityEngine.Object
        {
            EnsureActive();
            if (existing != null) return existing;
            if (reference == null || string.IsNullOrEmpty(reference.assetPath) &&
                string.IsNullOrEmpty(reference.guid) && string.IsNullOrEmpty(reference.assetName)) return null;
            if (string.IsNullOrEmpty(reference.assetPath))
                throw new InvalidDataException("缺失资源没有有效地址，不能用 GUID 或显示名称猜测加载地址：" + reference.assetName);

            bool subAsset = !string.IsNullOrEmpty(reference.assetName) &&
                (typeof(T) == typeof(UnityEngine.AnimationClip) || typeof(T) == typeof(AvatarMask));
            T asset = subAsset
                ? await _loader.LoadSubAssetAsync<T>(reference.assetPath, reference.assetName)
                : await _loader.LoadAssetAsync<T>(reference.assetPath);
            EnsureActive();
            if (asset == null)
                throw new FileNotFoundException($"时间轴资源加载失败：{reference.assetPath}，类型 {typeof(T).Name}，子资源 {(subAsset ? reference.assetName : "无")}。");
            return asset;
        }

        private void EnsureActive()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(TimelinePreparationSession));
        }

        private static void DestroyCopy(ActionTimeline copy)
        {
            if (copy == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(copy);
            else UnityEngine.Object.DestroyImmediate(copy);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            ActionSystemContext.EndPreparationSession(this);
            var pending = new List<TaskCompletionSource<ActionTimeline>>(_pending.Values);
            _pending.Clear();
            _prepared.Clear();
            _loader.Dispose();
            foreach (var completion in pending) completion.TrySetCanceled();
            foreach (var copy in _copies) DestroyCopy(copy);
            _copies.Clear();
        }
    }
}
