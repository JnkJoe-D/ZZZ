using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ATEditor.Editor
{
    public partial class CombatDetectionCardDrawer
    {
        private bool _defaultsOpen, _roundDefaultsOpen, _geometryOpen, _seconds;
        private static readonly string[] BatchLabels = { "命中效果", "顿帧", "硬直", "特效", "音效" };
        private int _fps;
        private readonly HashSet<int> _batch = new HashSet<int>();
        private HitClip _batchOwner;
        private int _batchRound;
        private StrikeGroup _apply = StrikeGroup.Effect;

        private void DrawSequence(HitClip clip, CardDrawContext context)
        {
            var plan = clip.ReadSequence();
            _fps = Mathf.Max(1, context.State?.frameRate ?? 60);
            if (UndoContext?.Length > 0 && Event.current.type != EventType.Layout && Event.current.type != EventType.Repaint)
                Undo.RecordObjects(UndoContext, "编辑打击序列");

            EditorGUI.BeginChangeCheck();
            int count = 0;
            float end = 0;
            for (int i = 0; i < plan.rounds.Length; i++)
            {
                var row = plan.rounds[i];
                count += row.strikes.Length;
                end = Mathf.Max(end, plan.RoundTime(i, clip.Duration) + row.StrikeTime(row.strikes.Length - 1));
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField($"{plan.rounds.Length} 轮 · {count} 击　最晚 {TimeLabel(clip.StartTime + end)}", EditorStyles.boldLabel);
                bool changed = GUI.changed;
                _seconds = GUILayout.Toolbar(_seconds ? 1 : 0, new[] { "帧", "秒" }, GUILayout.Width(72)) == 1;
                GUI.changed = changed;
            }
            var overview = GUILayoutUtility.GetRect(10, 12 + 17 * plan.rounds.Length, GUILayout.ExpandWidth(true));
            DrawMarkers(clip, plan, overview, Mathf.Max(clip.Duration, end), true);
            string error = plan.TimingError(clip.Duration);
            if (error != null) EditorGUILayout.HelpBox(error, MessageType.Error);
            else if (end > clip.Duration)
                EditorGUILayout.HelpBox("有延迟命中超出检测片段。动作提前中断会取消尚未执行的命中。", MessageType.Info);

            if (Fold(ref _defaultsOpen, "片段默认配置"))
            {
                DrawDetectionDefaults(context);
                DrawDefaultInspector(plan.defaults);
            }
            EditorGUILayout.Space();
            bool custom = EditorGUILayout.Toggle("自定义检测时间", plan.customTiming);
            if (custom && !plan.customTiming)
                for (int i = 0; i < plan.rounds.Length; i++) plan.rounds[i].offset = plan.RoundTime(i, clip.Duration);
            plan.customTiming = custom;

            if (EditList("检测", ref plan.rounds, ref clip.selectedDetectIndex, row => row.Clone()))
            {
                clip.selectedStrikeIndex = 0;
                _batch.Clear();
            }
            for (int i = 0; i < plan.rounds.Length; i++)
            {
                var row = plan.rounds[i];
                string label = $"检测 {i + 1:00}    {TimeLabel(clip.StartTime + plan.RoundTime(i, clip.Duration))}    {row.Scope(clip).shape.shapeType}    {row.strikes.Length} 击";
                if (SelectButton(label, i == clip.selectedDetectIndex))
                    Select(clip, i, 0);
            }
            if (plan.rounds.Length > 1)
            {
                bool previous = GUI.changed;
                clip.showOtherScopes = EditorGUILayout.Toggle("对照其他检测范围", clip.showOtherScopes);
                if (GUI.changed != previous) SceneView.RepaintAll();
                GUI.changed = previous;
            }
            int r = clip.selectedDetectIndex;
            var active = plan.rounds[r];
            if (custom) active.offset = EditTime("距片段起点", active.offset);
            if (Fold(ref _geometryOpen, $"检测 {r + 1} · 范围、目标与方向"))
            {
                if (Override("独立检测盒", ref active.overrideScope)) active.scope = clip.hitBoxScope.Clone();
                if (active.overrideScope)
                {
                    DrawSubField(active.scope, "shape");
                    DrawSubField(active.scope, "bindPoint");
                    if (active.scope.bindPoint == BindPoint.CustomBone) DrawCustomBoneField(active.scope, context);
                    DrawSubField(active.scope, "hitBoxFollowMode");
                    DrawSubField(active.scope, "positionOffset");
                    DrawSubField(active.scope, "rotationOffset");
                    DrawSubField(active.scope, "showHitBoxGizmos");
                }
                if (Override("独立目标筛选", ref active.overrideFilter)) active.targets.CopyFilter(clip.attackPolicy);
                if (active.overrideFilter) DrawFilter(active.targets);
                if (Override("独立受击方向", ref active.overrideDirection)) active.targets.CopyDirection(clip.attackPolicy);
                if (active.overrideDirection) DrawDirection(active.targets);
                if (GUILayout.Button("复制本轮范围、目标与方向到全部检测"))
                {
                    foreach (var row in plan.rounds)
                    {
                        if (row == active) continue;
                        row.overrideScope = active.overrideScope;
                        row.scope = active.scope.Clone();
                        row.overrideFilter = active.overrideFilter;
                        row.overrideDirection = active.overrideDirection;
                        row.targets = active.targets.Copy();
                    }
                    GUI.changed = true;
                }
            }
            if (Fold(ref _roundDefaultsOpen, "本轮默认命中配置"))
                DrawOverrides(active.defaults, plan.defaults);

            EditorGUILayout.Space();
            bool manual = EditorGUILayout.Toggle("自定义命中时间", active.customTiming);
            if (manual && !active.customTiming)
                for (int i = 0; i < active.strikes.Length; i++) active.strikes[i].offset = active.StrikeTime(i);
            active.customTiming = manual;
            if (!manual && active.strikes.Length > 1) active.duration = EditTime("多段总时长", active.duration);
            if (EditList("命中", ref active.strikes, ref clip.selectedStrikeIndex, item => item.Clone()) || _batchOwner != clip || _batchRound != r)
            {
                _batchOwner = clip;
                _batchRound = r;
                _batch.Clear();
            }
            var parent = active.defaults.Resolve(plan.defaults);
            for (int j = 0; j < active.strikes.Length; j++)
            {
                var item = active.strikes[j];
                int effectId = item.EffectId(parent);
                using (new EditorGUILayout.HorizontalScope())
                {
                    bool changed = GUI.changed;
                    if (GUILayout.Toggle(_batch.Contains(j), new GUIContent("", "选中以批量应用"), GUILayout.Width(16)))
                        _batch.Add(j);
                    else _batch.Remove(j);
                    GUI.changed = changed;
                    string label = $"第 {j + 1} 击    +{TimeLabel(active.StrikeTime(j))}    {HitEffectName?.Invoke(effectId)}  {effectId}" +
                        (item.overrides == 0 ? "  ·  继承" : "");
                    if (SelectButton(label, j == clip.selectedStrikeIndex)) Select(clip, r, j);
                }
            }
            int k = clip.selectedStrikeIndex;
            var strike = active.strikes[k];
            EditorGUILayout.LabelField($"检测 {r + 1} / 命中 {k + 1}    {TimeLabel(clip.StartTime + plan.RoundTime(r, clip.Duration) + active.StrikeTime(k))}", EditorStyles.boldLabel);
            if (manual) strike.offset = EditTime("距本轮检测", strike.offset);
            DrawOverrides(strike, parent);
            bool wasChanged = GUI.changed;
            _apply = (StrikeGroup)EditorGUILayout.MaskField("批量应用字段", (int)_apply, BatchLabels) & StrikeGroup.All;
            GUI.changed = wasChanged;
            using (new EditorGUILayout.HorizontalScope())
            {
                bool all = GUILayout.Button("应用到本轮");
                bool selected;
                using (new EditorGUI.DisabledScope(_batch.Count == 0))
                    selected = GUILayout.Button($"应用到勾选 ({_batch.Count})");
                if (all || selected)
                {
                    var resolved = strike.Resolve(parent);
                    for (int j = 0; j < active.strikes.Length; j++)
                    {
                        var item = active.strikes[j];
                        if (item == strike || (!all && !_batch.Contains(j))) continue;
                        item.CopyFrom(resolved, _apply);
                        item.overrides |= _apply & StrikeGroup.All;
                    }
                    GUI.changed = true;
                }
            }
            if (!EditorGUI.EndChangeCheck()) return;
            clip.sequence = plan;
            clip.detects = Array.Empty<DetectConfig>();
            if (UndoContext != null)
                foreach (var target in UndoContext) if (target != null) EditorUtility.SetDirty(target);
            SceneView.RepaintAll();
        }

        private static bool EditList<T>(string name, ref T[] items, ref int index, Func<T, T> clone)
        {
            index = Mathf.Clamp(index, 0, items.Length - 1);
            using var line = new EditorGUILayout.HorizontalScope();
            GUILayout.Label(name + "次数", GUILayout.Width(62));
            int count = Mathf.Max(1, EditorGUILayout.DelayedIntField(items.Length, GUILayout.MinWidth(30)));
            bool copy = GUILayout.Button("复制", GUILayout.Width(45));
            bool remove;
            using (new EditorGUI.DisabledScope(items.Length == 1))
                remove = GUILayout.Button("删除", GUILayout.Width(45));
            if (!copy && !remove && count == items.Length) return false;
            if (count - items.Length > 100 && !EditorUtility.DisplayDialog("批量增加" + name,
                $"将一次新增 {count - items.Length} 条独立配置。", "继续", "取消")) return false;
            if (remove || count < items.Length)
            {
                string range = remove ? $"第 {index + 1} 条" : $"第 {count + 1} 至 {items.Length} 条";
                if (!EditorUtility.DisplayDialog("缩减" + name, $"将移除{range}{name}及其配置。", "移除", "取消")) return false;
            }
            var list = new List<T>(items);
            if (copy)
            {
                list.Insert(index + 1, clone(items[index]));
                index++;
            }
            else if (remove) list.RemoveAt(index);
            else if (count < list.Count) list.RemoveRange(count, list.Count - count);
            else while (list.Count < count) list.Add(clone(items[items.Length - 1]));
            items = list.ToArray();
            index = Mathf.Min(index, items.Length - 1);
            GUI.FocusControl(null);
            GUI.changed = true;
            return true;
        }

        private void DrawOverrides(StrikeConfig item, StrikeSettings parent)
        {
            bool Group(StrikeGroup group, string name)
            {
                bool enabled = (item.overrides & group) != 0;
                if (Override(name, ref enabled)) item.CopyFrom(parent, group);
                if (enabled) item.overrides |= group;
                else if ((item.overrides & group) != 0)
                {
                    item.overrides &= ~group;
                    item.CopyFrom(new StrikeSettings(), group);
                }
                return enabled;
            }

            bool own = Group(StrikeGroup.Effect, "独立命中效果");
            int current = own ? item.hitEffectId : parent.hitEffectId;
            int chosen = DrawHitEffectIdSelector(own ? "命中效果" : "命中效果（继承）", current);
            if (chosen != current)
            {
                item.overrides |= StrikeGroup.Effect;
                item.hitEffectId = chosen;
                GUI.changed = true;
            }
            if (Group(StrikeGroup.Stop, "独立顿帧"))
            {
                DrawSubField(item, "enableHitStop");
                if (item.enableHitStop)
                {
                    DrawSubField(item, "hitStopDuration");
                    DrawSubField(item, "hitStopScale");
                }
            }
            if (Group(StrikeGroup.Stun, "独立硬直")) DrawSubField(item, "hitStunDuration");
            if (Group(StrikeGroup.Visual, "独立特效"))
            {
                DrawSubField(item, "hitVFXPrefab");
                DrawSubField(item, "hitVFXHeight");
                DrawSubField(item, "hitVFXPreviewOffsetXZ");
                DrawSubField(item, "hitVFXScale");
                DrawSubField(item, "followTarget");
            }
            if (Group(StrikeGroup.Audio, "独立音效")) DrawSubField(item, "hitAudioClip");
            if (item.overrides != 0 && GUILayout.Button("恢复全部继承"))
            {
                item.overrides = StrikeGroup.None;
                item.CopyFrom(new StrikeSettings());
                GUI.changed = true;
            }
        }

        private void DrawFilter(DetectionTargets settings)
        {
            DrawSubField(settings, "maxHitTargets");
            if (settings.maxHitTargets > 0) DrawSubField(settings, "targetSortMode");
            DrawSubField(settings, "hitLayerMask");
            DrawSubField(settings, "isSelfImpacted");
        }

        private void DrawDirection(DetectionTargets settings)
        {
            DrawSubField(settings, "hitDirectionMode");
            if (settings.hitDirectionMode == HitDirectionMode.OnEnterCustomRelative)
                DrawSubField(settings, "customHitDirection");
        }

        private static bool Override(string label, ref bool enabled)
        {
            bool old = enabled;
            enabled = EditorGUILayout.Toggle(label, old);
            return enabled && !old;
        }

        private static bool Fold(ref bool open, string label)
        {
            bool changed = GUI.changed;
            open = EditorGUILayout.Foldout(open, label, true, EditorStyles.foldoutHeader);
            GUI.changed = changed;
            return open;
        }

        private float EditTime(string label, float value)
        {
            float scale = _seconds ? 1 : _fps;
            EditorGUI.BeginChangeCheck();
            float next = EditorGUILayout.FloatField(label + (_seconds ? " (秒)" : " (帧)"), value * scale);
            return EditorGUI.EndChangeCheck() ? Mathf.Max(0, next / scale) : value;
        }

        private string TimeLabel(float time) => _seconds ? $"{time:0.###} s" : $"{time * _fps:0.##} F";

        private static bool SelectButton(string label, bool selected)
        {
            Color previous = GUI.backgroundColor;
            if (selected) GUI.backgroundColor = new Color(0.35f, 0.85f, 1f);
            bool changed = GUI.changed;
            bool clicked = GUILayout.Button(label, EditorStyles.miniButton, GUILayout.ExpandWidth(true));
            GUI.changed = changed;
            GUI.backgroundColor = previous;
            return clicked;
        }

        private static void Select(HitClip clip, int round, int strike)
        {
            clip.selectedDetectIndex = round;
            clip.selectedStrikeIndex = strike;
            GUI.FocusControl(null);
            TrackObjectUtility.RefreshWindows();
            SceneView.RepaintAll();
        }

        internal static void DrawMarkers(HitClip clip, HitSequence plan, Rect rect, float length, bool expanded)
        {
            if (length <= 0 || rect.width <= 6) return;
            if (expanded) EditorGUI.DrawRect(rect, new Color(0.1f, 0.12f, 0.15f));
            for (int i = 0; i < plan.rounds.Length; i++)
            {
                var row = plan.rounds[i];
                float y = rect.y + (expanded ? 4 + 17 * i : 2);
                float start = plan.RoundTime(i, clip.Duration);
                void Point(float time, int strike)
                {
                    if (time > length) return;
                    float x = rect.x + 3 + (rect.width - 6) * time / length;
                    bool detection = strike < 0;
                    var mark = new Rect(x - 2, detection ? y : (expanded ? y + 7 : rect.yMax - 6), 5, 5);
                    bool active = i == clip.selectedDetectIndex && (detection || strike == clip.selectedStrikeIndex);
                    EditorGUI.DrawRect(mark, active ? Color.white : detection ? Color.cyan : new Color(1f, 0.7f, 0.24f));
                    var ev = Event.current;
                    if (ev.type != EventType.MouseDown || ev.button != 0 || !mark.Contains(ev.mousePosition)) return;
                    Select(clip, i, Mathf.Max(0, strike));
                    // 主轨道继续由 TimelineClipInteraction 处理选择、拖拽和缩放。
                    if (expanded) ev.Use();
                }
                Point(start, -1);
                for (int j = 0; j < row.strikes.Length; j++) Point(start + row.StrikeTime(j), j);
            }
        }
    }
}
