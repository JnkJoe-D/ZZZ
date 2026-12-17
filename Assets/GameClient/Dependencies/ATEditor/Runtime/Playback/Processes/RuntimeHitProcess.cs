using System.Collections.Generic;
using UnityEngine;

namespace ATEditor
{
    [ProcessBinding(typeof(HitClip), PlayMode.Runtime)]
    public class RuntimeHitProcess : ProcessBase<HitClip>, IProcessTickBoundary
    {
        private IHitHandler damageHandler;
        private readonly Collider[] _hitBuffer = new Collider[64];
        private readonly List<Collider> _cachedValidHits = new List<Collider>(16);
        private readonly HashSet<Object> _targets = new HashSet<Object>();
        private HitSequence _sequence;
        private Pose[] _initial;
        private Collider _pathTarget;
        private Quaternion _startRotation;
        private int _next;

        public float NextBoundary => damageHandler != null && _sequence != null && _next < _sequence.rounds.Length
            ? clip.StartTime + _sequence.RoundTime(_next, clip.Duration) : float.PositiveInfinity;

        public override void OnEnable() => damageHandler = context.GetService<IHitHandler>();

        public override void OnEnter()
        {
            _next = 0;
            if (damageHandler == null) return;
            _sequence = clip.ReadSequence();
            var error = _sequence.TimingError(clip.Duration);
            if (error != null)
            {
                ATLog.Warning($"{clip.clipName} {error}");
                _sequence = null;
                return;
            }
            _startRotation = context.OwnerTransform != null ? context.OwnerTransform.rotation : Quaternion.identity;
            _initial = new Pose[_sequence.rounds.Length];
            var bones = context.GetService<IBoneGetter>();
            for (int i = 0; i < _initial.Length; i++)
            {
                var scope = _sequence.rounds[i].Scope(clip);
                if (scope.shape.shapeType == HitBoxType.TravelPath && scope.shape.pathTargetRadius > 0f)
                    _pathTarget = context.GetService<ITransformHandler>()?.GetTargetCollider();
                scope.CaptureMatrix(context.OwnerTransform, bones, out var pos, out var rot);
                _initial[i] = new Pose(pos, rot);
            }
            if (context.IsSeeking) OnSeek(context.CurrentTime);
            else OnUpdate(context.CurrentTime, 0);
        }

        public override void OnSeek(float targetTime)
        {
            while (_sequence != null && _next < _sequence.rounds.Length && NextBoundary <= targetTime + 0.000001f)
                _next++;
        }

        public override void OnUpdate(float currentTime, float deltaTime)
        {
            if (_sequence == null || context.IsSeeking || context.IsInterrupted || damageHandler == null) return;
            while (_next < _sequence.rounds.Length && NextBoundary <= currentTime + 0.000001f)
            {
                int index = _next++;
                DoHitCheck(index);
                if (_sequence == null || context == null || context.IsInterrupted) return;
            }
        }

        private void DoHitCheck(int index)
        {
            var round = _sequence.rounds[index];
            var scope = round.Scope(clip);
            var filter = round.Filter(clip);
            var direction = round.Direction(clip);
            var resolver = context.GetService<IAttackTargetResolver>();
            var pose = _initial[index];
            scope.CalculateMatrix(context.OwnerTransform, context.GetService<IBoneGetter>(), pose.position,
                pose.rotation, out var center, out var rotation);
            var shape = scope.shape;
            int layerMask = filter.hitLayerMask.value;
            _targets.Clear();
            int hitCount = 0;
            Collider extraTarget = null;

            switch (shape.shapeType)
            {
                case HitBoxType.TravelPath:
                    Vector3 travel = Vector3.ProjectOnPlane(center - pose.position, Vector3.up);
                    if (travel.sqrMagnitude >= 0.0001f)
                        hitCount = Physics.OverlapBoxNonAlloc(center - travel * .5f,
                            new Vector3(shape.radius, shape.height * .5f, travel.magnitude * .5f),
                            _hitBuffer, Quaternion.LookRotation(travel), layerMask);
                    // 侧落或折回正面时可能没有穿过目标中心。只补入起始目标，沿用下方过滤和去重。
                    if (shape.pathTargetRadius > 0f && _pathTarget != null && _pathTarget.enabled &&
                        _pathTarget.gameObject.activeInHierarchy && (layerMask & (1 << _pathTarget.gameObject.layer)) != 0)
                    {
                        var bounds = _pathTarget.bounds;
                        var offset = bounds.center - center;
                        if (Mathf.Abs(offset.y) <= bounds.extents.y + shape.height * .5f &&
                            offset.x * offset.x + offset.z * offset.z <= shape.pathTargetRadius * shape.pathTargetRadius)
                            extraTarget = _pathTarget;
                    }
                    break;
                case HitBoxType.Sphere:
                    hitCount = Physics.OverlapSphereNonAlloc(center, shape.radius, _hitBuffer, layerMask);
                    break;
                case HitBoxType.Sector:
                case HitBoxType.Ring:
                    hitCount = Physics.OverlapBoxNonAlloc(center, new Vector3(shape.radius, shape.height / 2f, shape.radius), _hitBuffer, rotation, layerMask);
                    break;
                case HitBoxType.Box:
                    hitCount = Physics.OverlapBoxNonAlloc(center, shape.size / 2f, _hitBuffer, rotation, layerMask);
                    break;
                case HitBoxType.Capsule:
                    Vector3 up = rotation * Vector3.up;
                    float h = Mathf.Max(0, shape.height - shape.radius * 2);
                    Vector3 p1 = center - up * (h / 2);
                    Vector3 p2 = center + up * (h / 2);
                    hitCount = Physics.OverlapCapsuleNonAlloc(p1, p2, shape.radius, _hitBuffer, layerMask);
                    break;
            }

            if (hitCount == 0 && extraTarget == null) return;

            _cachedValidHits.Clear();
            for (int i = extraTarget != null ? -1 : 0; i < hitCount; i++)
            {
                var hit = i < 0 ? extraTarget : _hitBuffer[i];
                if (hit == null) continue;

                // 自己免疫伤害（排除挂载在骨骼或子节点上的 HurtBox 碰撞体）
                if (context.Owner != null && !filter.isSelfImpacted)
                {
                    if (hit.gameObject == context.Owner || hit.transform.root == context.Owner.transform.root)
                    {
                        continue;
                    }
                }

                Object target = resolver != null ? resolver.ResolveTarget(context.Owner, hit)
                    : hit.attachedRigidbody?.gameObject ?? hit.gameObject;
                if (target == null || _targets.Contains(target)) continue;
                if (shape.shapeType == HitBoxType.TravelPath && hit != extraTarget)
                {
                    Vector3 path = Vector3.ProjectOnPlane(center - pose.position, Vector3.up);
                    float along = Vector3.Dot(hit.bounds.center - pose.position, path);
                    if (along <= 0 || along > path.sqrMagnitude) continue;
                }

                // 圆柱体相关的过滤逻辑 (高度剔除、平面剔除)
                if (shape.shapeType == HitBoxType.Sector || shape.shapeType == HitBoxType.Ring)
                {
                    // 使用碰撞体的包围盒作为基准
                    Bounds bounds = hit.bounds;
                    
                    // 转到检测框自身的局部坐标系来判断（以 center 为原点，rotation 为方向）
                    Vector3 localCenter = Quaternion.Inverse(rotation) * (bounds.center - center);
                    
                    // 估算碰撞体在 XZ 平面上的最大投影半径（粗略但安全的包围圆）
                    float targetRadius = Mathf.Max(bounds.extents.x, bounds.extents.z);
                    
                    // 1. 高度过滤 (Y轴方向)
                    float boundMinY = localCenter.y - bounds.extents.y;
                    float boundMaxY = localCenter.y + bounds.extents.y;
                    float shapeHalfHeight = shape.height / 2f;
                    
                    if (boundMinY > shapeHalfHeight || boundMaxY < -shapeHalfHeight)
                    {
                        continue;
                    }

                    // 2. 局部 2D 平面 (XZ平面) 的距离判断
                    Vector2 localPos2D = new Vector2(localCenter.x, localCenter.z);
                    float dist2D = localPos2D.magnitude;

                    // 外圈剔除
                    if (dist2D - targetRadius > shape.radius)
                    {
                        continue;
                    }

                    if (shape.shapeType == HitBoxType.Sector)
                    {
                        if (dist2D > targetRadius)
                        {
                            float angle2D = Vector2.Angle(Vector2.up, localPos2D);
                            float angleTolerance = Mathf.Asin(Mathf.Clamp01(targetRadius / dist2D)) * Mathf.Rad2Deg;
                            
                            if (angle2D - angleTolerance > shape.angle / 2f)
                            {
                                continue;
                            }
                        }
                    }
                    else if (shape.shapeType == HitBoxType.Ring)
                    {
                        if (dist2D + targetRadius < shape.innerRadius)
                            continue;
                    }
                }

                _targets.Add(target);
                _cachedValidHits.Add(hit);
            }

            // 清理全局静态缓冲区引用，防止 Unity 对象泄漏
            System.Array.Clear(_hitBuffer, 0, hitCount);

            // 容量截断 / 排序
            if (filter.maxHitTargets > 0)
            {
                if (filter.targetSortMode == TargetSortMode.Closest)
                {
                    _cachedValidHits.Sort((a, b) => 
                        Vector3.Distance(a.transform.position, center).CompareTo(Vector3.Distance(b.transform.position, center)));
                }
                else if (filter.targetSortMode == TargetSortMode.Random)
                {
                    for (int i = 0; i < _cachedValidHits.Count; i++)
                    {
                        var temp = _cachedValidHits[i];
                        int randomIndex = Random.Range(i, _cachedValidHits.Count);
                        _cachedValidHits[i] = _cachedValidHits[randomIndex];
                        _cachedValidHits[randomIndex] = temp;
                    }
                }

                int takeCount = Mathf.Min(filter.maxHitTargets, _cachedValidHits.Count);
                if (takeCount < _cachedValidHits.Count)
                {
                    _cachedValidHits.RemoveRange(takeCount, _cachedValidHits.Count - takeCount);
                }
            }

            if (_cachedValidHits.Count == 0) return;
            var local = direction.customHitDirection;
            var data = new HitData
            {
                sourceClipId = clip.clipId, deployer = context.Owner, hitBoxCenter = center,
                targetsCollilders = _cachedValidHits.ToArray(), hitDirectionMode = direction.hitDirectionMode,
                customHitDirection = local,
                customWorldDirection = _startRotation * (local.sqrMagnitude < 0.0001f
                    ? Vector3.forward : new Vector3(local.x, 0f, local.y).normalized)
            };
            LegacyHitDataFactory.SetSequence(ref data, _sequence, index);
            damageHandler.OnHitDetect(data);
        }

        public override void OnExit() => OnStop();

        public override void OnStop()
        {
            _sequence = null;
            _initial = null;
            _pathTarget = null;
            _cachedValidHits.Clear();
            _targets.Clear();
        }

        public override void Reset()
        {
            OnStop();
            damageHandler = null;
            base.Reset();
        }
    }
}
