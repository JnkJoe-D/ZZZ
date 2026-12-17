using System;
using System.Collections.Generic;
using UnityEngine;

namespace ATEditor
{
    [Serializable]
    [ClipDefinition(typeof(CombatTrack), "打击")]
    public class HitClip : ClipBase
    {
        // ── 检测盒与范围定义 ──
        [Header("检测盒与范围")]
        [ActionProperty("检测盒范围")]
        public HitBoxScopeConfig hitBoxScope = new HitBoxScopeConfig();

        // ── 打击判定与效果策略 ──
        [Header("判定规则与表现")]
        [ActionProperty("攻击检测策略")]
        public AttackDetectionPolicy attackPolicy = new AttackDetectionPolicy();

        [HideInInspector] public HitSequence sequence = new HitSequence();
        public bool HasSequence => sequence?.rounds?.Length > 0;
        public HitSequence ReadSequence() => HasSequence ? sequence : HitSequence.FromLegacy(attackPolicy);

        public IEnumerable<StrikeSettings> AuthoredSettings()
        {
            if (!HasSequence)
            {
                if (detects != null) foreach (var item in detects) yield return item;
                yield break;
            }
            yield return sequence.defaults;
            foreach (var row in sequence.rounds)
            {
                yield return row.defaults;
                foreach (var item in row.strikes) yield return item;
            }
        }

        // --- 便捷代理属性 (方便快速访问，保持代码精炼并支持双向读写) ---
        public HitBoxShape shape
        {
            get => hitBoxScope?.shape;
            set { if (hitBoxScope != null) hitBoxScope.shape = value; }
        }
        public BindPoint bindPoint
        {
            get => hitBoxScope != null ? hitBoxScope.bindPoint : BindPoint.LogicRoot;
            set { if (hitBoxScope != null) hitBoxScope.bindPoint = value; }
        }
        public string customBoneName
        {
            get => hitBoxScope != null ? hitBoxScope.customBoneName : "";
            set { if (hitBoxScope != null) hitBoxScope.customBoneName = value; }
        }
        public Vector3 positionOffset
        {
            get => hitBoxScope != null ? hitBoxScope.positionOffset : Vector3.zero;
            set { if (hitBoxScope != null) hitBoxScope.positionOffset = value; }
        }
        public Vector3 rotationOffset
        {
            get => hitBoxScope != null ? hitBoxScope.rotationOffset : Vector3.zero;
            set { if (hitBoxScope != null) hitBoxScope.rotationOffset = value; }
        }
        public HitBoxFollowMode hitBoxFollowMode
        {
            get => hitBoxScope != null ? hitBoxScope.hitBoxFollowMode : HitBoxFollowMode.PositionOnly;
            set { if (hitBoxScope != null) hitBoxScope.hitBoxFollowMode = value; }
        }
        public bool showHitBoxGizmos
        {
            get => hitBoxScope != null && hitBoxScope.showHitBoxGizmos;
            set { if (hitBoxScope != null) hitBoxScope.showHitBoxGizmos = value; }
        }

        public Frequency detectFrequency
        {
            get => HasSequence ? (sequence.rounds.Length == 1 ? Frequency.Once : Frequency.Times) : attackPolicy?.detectFrequency ?? Frequency.Once;
            set { if (attackPolicy != null) attackPolicy.detectFrequency = value; }
        }
        public int times
        {
            get => HasSequence ? sequence.rounds.Length : attackPolicy != null ? attackPolicy.times : 1;
            set { if (attackPolicy != null) attackPolicy.times = value; }
        }
        public int maxHitTargets
        {
            get => attackPolicy != null ? attackPolicy.maxHitTargets : 0;
            set { if (attackPolicy != null) attackPolicy.maxHitTargets = value; }
        }
        public TargetSortMode targetSortMode
        {
            get => attackPolicy != null ? attackPolicy.targetSortMode : TargetSortMode.Closest;
            set { if (attackPolicy != null) attackPolicy.targetSortMode = value; }
        }
        public HitDirectionMode hitDirectionMode
        {
            get => attackPolicy != null ? attackPolicy.hitDirectionMode : HitDirectionMode.AttackerToTarget;
            set { if (attackPolicy != null) attackPolicy.hitDirectionMode = value; }
        }
        public Vector2 customHitDirection
        {
            get => attackPolicy != null ? attackPolicy.customHitDirection : new Vector2(0, 1);
            set { if (attackPolicy != null) attackPolicy.customHitDirection = value; }
        }
        public LayerMask hitLayerMask
        {
            get => attackPolicy != null ? attackPolicy.hitLayerMask : (LayerMask)(-1);
            set { if (attackPolicy != null) attackPolicy.hitLayerMask = value; }
        }
        public bool isSelfImpacted
        {
            get => attackPolicy != null && attackPolicy.isSelfImpacted;
            set { if (attackPolicy != null) attackPolicy.isSelfImpacted = value; }
        }
        public DetectConfig[] detects
        {
            get => attackPolicy?.detects;
            set { if (attackPolicy != null) attackPolicy.detects = value; }
        }

        // --- 编辑器辅助 ---
        public enum HitVFXHandleType { None, Position, Scale }
        
        [NonSerialized][HideInInspector]
        public HitVFXHandleType activeVFXHandleType = HitVFXHandleType.None;

        /// <summary>当前在编辑器中选中的检测轮次（用于 SceneGUI 预览）</summary>
        [NonSerialized][HideInInspector]
        public int selectedDetectIndex = 0;

        public HitClip()
        {
            clipName = "Damage Clip";
            duration = 0.5f;
        }

        [NonSerialized] public int selectedStrikeIndex;
        [NonSerialized] public bool showOtherScopes;

        // 手柄编辑只改本击，避免拖动继承的特效时连带修改整轮。
        public StrikeConfig EditSelectedVisual()
        {
            var visual = SelectedVisual;
            if (!HasSequence)
            {
                sequence = ReadSequence();
                detects = Array.Empty<DetectConfig>();
            }
            var row = SelectedRound;
            var item = row.strikes[Mathf.Clamp(selectedStrikeIndex, 0, row.strikes.Length - 1)];
            if ((item.overrides & StrikeGroup.Visual) == 0 && visual != null)
            {
                item.CopyFrom(visual, StrikeGroup.Visual);
                item.overrides |= StrikeGroup.Visual;
            }
            return item;
        }

        public DetectionRound SelectedRound
        {
            get
            {
                var rows = ReadSequence().rounds;
                return rows[Mathf.Clamp(selectedDetectIndex, 0, rows.Length - 1)];
            }
        }

        public StrikeSettings SelectedVisual
        {
            get
            {
                if (!HasSequence)
                    return detects?.Length > 0 ? detects[Mathf.Clamp(selectedDetectIndex, 0, detects.Length - 1)] : null;
                var row = SelectedRound;
                var strike = row.strikes[Mathf.Clamp(selectedStrikeIndex, 0, row.strikes.Length - 1)];
                // 预览取当前提供特效的那一层。
                if ((strike.overrides & StrikeGroup.Visual) != 0) return strike;
                if ((row.defaults.overrides & StrikeGroup.Visual) != 0) return row.defaults;
                return sequence.defaults;
            }
        }

        public override ClipBase Clone()
        {
            return new HitClip
            {
                clipId = Guid.NewGuid().ToString(),
                clipName = this.clipName,
                startTime = this.startTime,
                duration = this.duration,
                isEnabled = this.isEnabled,
                sequence = sequence?.Clone() ?? new HitSequence(),
                selectedStrikeIndex = this.selectedStrikeIndex,

                hitBoxScope = this.hitBoxScope?.Clone() ?? new HitBoxScopeConfig(),
                attackPolicy = this.attackPolicy?.Clone() ?? new AttackDetectionPolicy(),

                activeVFXHandleType = this.activeVFXHandleType,
                selectedDetectIndex = this.selectedDetectIndex
            };
        }
    }
}
