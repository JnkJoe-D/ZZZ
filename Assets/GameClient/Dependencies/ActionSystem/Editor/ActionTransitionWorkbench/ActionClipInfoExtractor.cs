// 提炼来源：Assets/Editor/ActionTransitionWorkbench/ActionClipInfoExtractor.cs；原文件保持不变。
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using ATEditor;

namespace ActionSystem.Editor.ActionTransition
{
    /// <summary>
    /// 动作动画与时间轴信息提取器。
    /// 负责从 ActionConfigAsset 及其关联的 ActionTimeline 中提取底层全部动画片段、默认混合时间以及路由有效窗口。
    /// </summary>
    public static class ActionClipInfoExtractor
    {
        public struct SkillClipItem
        {
            public UnityEngine.AnimationClip AnimationClip;
            public float StartTime;
            public float Duration;
            public float BlendIn;
        }

        public struct ExtractedClipData
        {
            public List<SkillClipItem> Clips;
            public float DefaultBlendIn;
            public float TimelineDuration;
            public bool IsLoop;
            public ActionTimeline TimelineSO;

            public UnityEngine.AnimationClip PrimaryClip => Clips != null && Clips.Count > 0 ? Clips[0].AnimationClip : null;

            /// <summary>
            /// 在动作时间轴给定全局时刻下，采样匹配激活的动画片段和局部时间偏移
            /// </summary>
            public (UnityEngine.AnimationClip clip, float localTime) SampleAt(float time)
            {
                if (Clips == null || Clips.Count == 0)
                {
                    return (null, 0f);
                }

                // 优先寻找包含当前时间戳的片段
                for (int i = 0; i < Clips.Count; i++)
                {
                    var item = Clips[i];
                    if (time >= item.StartTime && time <= item.StartTime + item.Duration)
                    {
                        return (item.AnimationClip, Mathf.Max(0f, time - item.StartTime));
                    }
                }

                // 若超出末尾，停留在最后一个片段末尾
                if (time > Clips[Clips.Count - 1].StartTime + Clips[Clips.Count - 1].Duration)
                {
                    var last = Clips[Clips.Count - 1];
                    return (last.AnimationClip, last.Duration);
                }

                // 若在开始前，停留在第一个片段开头
                var first = Clips[0];
                return (first.AnimationClip, 0f);
            }
        }

        public struct RouteWindowRange
        {
            public bool HasWindow;
            public float StartTime;
            public float EndTime;
            public string Tag;
        }

        /// <summary>
        /// 从 ActionConfigAsset 中提取核心动画数据（支持收集主动画轨道的所有多片段）
        /// </summary>
        public static ExtractedClipData Extract(ActionConfigAsset action)
        {
            var result = new ExtractedClipData
            {
                Clips = new List<SkillClipItem>(),
                DefaultBlendIn = 0.15f,
                TimelineDuration = 1.0f
            };

            if (action == null) return result;

            ActionTimeline timeline = action.actionTimelineSO;
            result.TimelineSO = timeline;

            if (timeline != null)
            {
                result.TimelineDuration = Mathf.Max(timeline.Duration, 0.1f);
                result.IsLoop = timeline.isLoop;

                // 使用扩展方法安全获取所有动画片段，解除对 AnimationTrack 和具体片段类型的直接依赖
                var animClips = timeline.GetAnimationClips();
                foreach (var item in animClips)
                {
                    result.Clips.Add(new SkillClipItem
                    {
                        AnimationClip = item.Clip,
                        StartTime = item.StartTime,
                        Duration = item.Duration,
                        BlendIn = item.BlendInDuration
                    });
                }

                result.DefaultBlendIn = timeline.GetDefaultBlendInDuration();
            }

            return result;
        }

        /// <summary>
        /// 提取派生路由在源动作时间轴上的有效窗口区间（用于时间轴高亮和模拟按键游标限制）
        /// </summary>
        public static RouteWindowRange ExtractRouteWindow(ActionConfigAsset sourceAction, ActionRoute route)
        {
            var range = new RouteWindowRange
            {
                HasWindow = false,
                StartTime = 0f,
                EndTime = 1f,
                Tag = string.Empty
            };

            if (sourceAction == null || route == null) return range;

            var clipData = Extract(sourceAction);
            range.EndTime = clipData.TimelineDuration;

            var requiredWindow = route.TriggerStrategy?.RequiredWindow;
            string windowTag = requiredWindow?.Tag;

            range.Tag = windowTag;
            if (string.IsNullOrEmpty(windowTag) || clipData.TimelineSO == null)
            {
                return range;
            }

            // 使用扩展方法检索匹配 Tag 的 RouteWindowClip
            var matchedClips = clipData.TimelineSO.FindRouteWindowClips(windowTag);
            matchedClips.RemoveAll(clip => clip.routewindow == null || clip.routewindow.GetType() != requiredWindow.GetType());
            if (matchedClips.Count > 0)
            {
                var rwClip = matchedClips[0];
                range.HasWindow = true;
                range.StartTime = rwClip.StartTime;
                range.EndTime = rwClip.StartTime + rwClip.Duration;
                return range;
            }

            return range;
        }
    }
}
