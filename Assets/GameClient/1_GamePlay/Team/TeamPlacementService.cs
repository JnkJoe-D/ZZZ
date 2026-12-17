using UnityEngine;

namespace Game.GamePlay
{
    /// <summary>
    /// 换人空间坐标解算与防卡死避障服务。
    /// 负责计算切入角色的安全坐标、几何候选偏移及物理阻挡检测。
    /// </summary>
    public class TeamPlacementService
    {
        private static readonly Collider[] _blockCheckBuffer = new Collider[1];

        public void ResolveSwitchInPlacement(
            Transform originTransform, 
            RoleEntity switchInEntity, 
            TeamConfigAsset teamConfig, 
            out Vector3 targetPos, 
            out Quaternion targetRot)
        {
            if (originTransform == null)
            {
                targetPos = Vector3.zero;
                targetRot = Quaternion.identity;
                return;
            }

            GetInvalidPosSwitchIn(originTransform, switchInEntity, teamConfig, out targetPos, out targetRot);
        }

        // 从目标指向前台的半径开始，沿前台看向目标时的左右方向选点。
        internal bool TryTargetSide(SwitchPipelineContext ctx)
        {
            var config = ctx.Manager.TeamConfig;
            var outgoing = ctx.OutgoingEntity;
            var incoming = ctx.IncomingEntity;
            var target = ctx.TargetAttacker ? ctx.TargetAttacker.transform : outgoing.TargetFinder?.GetEffectiveTarget();
            if (!config || !target || config.AssistEntryAngles == null || config.AssistEntryRadius <= 0f) return false;
            var origin = outgoing.transform;
            var center = target.position;
            center.y = origin.position.y;
            var forward = center - origin.position;
            if (forward.sqrMagnitude < .0001f) forward = Vector3.ProjectOnPlane(origin.forward, Vector3.up);
            if (forward.sqrMagnitude < .0001f) forward = Vector3.forward;
            forward.Normalize();
            var right = Vector3.Cross(Vector3.up, forward);
            var enemy = target.GetComponentInParent<CharacterEntity>();
            float radius = incoming.MovementComponent?.CharacterRadius ?? .5f;
            float gap = radius + config.AssistEntryClearance;
            float distance = Mathf.Max(config.AssistEntryRadius, gap + (enemy?.MovementComponent?.CharacterRadius ?? .5f));
            int layers = config.blockLayer.value | LayerMask.GetMask("Character", "LocalRole", "Wall", "Obstacle");
            float height = incoming.MovementComponent?.CharacterHeight ?? 2f;
            foreach (float angle in config.AssistEntryAngles)
            {
                float radians = angle * Mathf.Deg2Rad;
                float lateral = distance * Mathf.Sin(radians);
                if (Mathf.Abs(lateral) < gap) continue;
                var point = center - forward * (distance * Mathf.Cos(radians)) + right * lateral;
                var separation = outgoing.MovementComponent?.CharacterRadius ?? .5f;
                if ((point - origin.position).sqrMagnitude < (gap + separation) * (gap + separation)) continue;
                int count = Physics.OverlapCapsuleNonAlloc(point + Vector3.up * radius,
                    point + Vector3.up * Mathf.Max(radius, height - radius), gap, _assistBlockers, layers,
                    QueryTriggerInteraction.Ignore);
                bool blocked = count == _assistBlockers.Length;
                for (int i = 0; i < count; i++)
                {
                    if (!_assistBlockers[i].transform.IsChildOf(incoming.transform)) blocked = true;
                    _assistBlockers[i] = null;
                }
                if (blocked) continue;
                ctx.SpawnPosition = point;
                ctx.SpawnRotation = Quaternion.LookRotation(center - point);
                ctx.TargetAttacker = enemy;
                return true;
            }
            return false;
        }

        private readonly Collider[] _assistBlockers = new Collider[16];

        public void ResolvePlacementAtPosition(
            Vector3 position, 
            Quaternion rotation, 
            RoleEntity switchInEntity, 
            TeamConfigAsset teamConfig, 
            out Vector3 targetPos, 
            out Quaternion targetRot)
        {
            GetInvalidPosItself(position, rotation, switchInEntity, teamConfig, out targetPos, out targetRot);
        }

        private void GetInvalidPosSwitchIn(
            Transform originTransform, 
            RoleEntity switchInEntity, 
            TeamConfigAsset teamConfig, 
            out Vector3 targetPos, 
            out Quaternion targetRot)
        {
            Vector3 originPos = originTransform.position;
            Quaternion originRot = originTransform.rotation;

            var offsets = teamConfig != null ? teamConfig.SwitchInOffset : null;
            if (offsets != null)
            {
                for (int i = 0; i < offsets.Count; ++i)
                {
                    Vector3 testPos = originTransform.TransformPoint(offsets[i]);
                    if (!IsPositionBlocked(testPos, switchInEntity, teamConfig))
                    {
                        targetPos = testPos;
                        targetRot = originRot;
                        return;
                    }
                }
            }

            if (!IsPositionBlocked(originPos, switchInEntity, teamConfig))
            {
                targetPos = originPos;
                targetRot = originRot;
                return;
            }

            targetPos = originPos;
            targetRot = originRot;
        }

        private void GetInvalidPosItself(
            Vector3 position, 
            Quaternion rotation, 
            RoleEntity switchInEntity, 
            TeamConfigAsset teamConfig, 
            out Vector3 targetPos, 
            out Quaternion targetRot)
        {
            targetPos = position;
            targetRot = rotation;

            if (IsPositionBlocked(position, switchInEntity, teamConfig))
            {
                var offsets = teamConfig != null ? teamConfig.SwitchInOffset : null;
                if (offsets != null)
                {
                    for (int i = 0; i < offsets.Count; ++i)
                    {
                        Vector3 testPos = position + rotation * offsets[i];
                        if (!IsPositionBlocked(testPos, switchInEntity, teamConfig))
                        {
                            targetPos = testPos;
                            break;
                        }
                    }
                }
            }
        }

        public bool IsPositionBlocked(Vector3 pos, RoleEntity entity, TeamConfigAsset teamConfig)
        {
            float radius = entity.MovementComponent != null ? entity.MovementComponent.CharacterRadius : 0.5f;
            float checkRadius = radius * (teamConfig != null ? teamConfig.blockRadiusMultipier : 1.0f);

            float height = entity.MovementComponent != null ? entity.MovementComponent.CharacterHeight : 2.0f;

            Vector3 point1 = pos + Vector3.up * checkRadius;
            Vector3 point2 = pos + Vector3.up * Mathf.Max(checkRadius, height - checkRadius);

            int obstacleLayerMask = LayerMask.GetMask("Default", "Ground", "Obstacle", "Wall");
            if (obstacleLayerMask == 0)
            {
                obstacleLayerMask = ~LayerMask.GetMask("Player", "Ignore Raycast");
            }

            int hitCount = Physics.OverlapCapsuleNonAlloc(
                point1,
                point2,
                checkRadius,
                _blockCheckBuffer,
                obstacleLayerMask,
                QueryTriggerInteraction.Ignore);

            return hitCount > 0;
        }
    }
}
