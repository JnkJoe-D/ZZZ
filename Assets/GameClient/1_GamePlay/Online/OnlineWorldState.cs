using System;
using System.Collections.Generic;
using Game.Online.Motion;

namespace Game.GamePlay.Online
{
    internal readonly struct OnlineWorldEndpoint
    {
        public readonly string Address;
        public readonly ushort Port;
        public readonly string Ticket;
        public readonly uint TickRate;
        public readonly float ArenaHalfSize;
        public readonly int Mtu;
        public readonly OnlineWorldCompatibility Compatibility;

        public OnlineWorldEndpoint(string address, ushort port, string ticket, uint tickRate, float arenaHalfSize, int mtu,
            OnlineWorldCompatibility compatibility)
        {
            Address = address;
            Port = port;
            Ticket = ticket;
            TickRate = tickRate;
            ArenaHalfSize = arenaHalfSize;
            Mtu = mtu;
            Compatibility = compatibility;
        }
    }

    internal readonly struct OnlineWorldPose
    {
        public readonly long EntityId;
        public readonly float X;
        public readonly float Z;
        public readonly float Yaw;

        public readonly WorldMotionCheckpoint? Movement;
        public readonly uint LastStrikeSequence;
        public readonly uint LastEvadeSequence;

        public OnlineWorldPose(long entityId, float x, float z, float yaw, WorldMotionCheckpoint? movement = null,
            uint lastStrikeSequence = 0, uint lastEvadeSequence = 0)
        {
            EntityId = entityId;
            X = x;
            Z = z;
            Yaw = yaw;
            Movement = movement;
            LastStrikeSequence = lastStrikeSequence;
            LastEvadeSequence = lastEvadeSequence;
        }
    }

    internal readonly struct OnlineWorldAction
    {
        public readonly ulong Instance;
        public readonly int ActionId;
        public readonly ulong StartedTick;
        public readonly int StartOffsetUs;
        public readonly int EntryUs;
        public readonly int PhaseUs;
        public readonly ulong ObservedTick;
        public readonly int ObservedOffsetUs;

        public long ObservedUs => (long)ObservedTick * WorldActionMotor.StepUs + ObservedOffsetUs;
        public WorldActionState State => new(Instance, ActionId, StartedTick, StartOffsetUs, EntryUs, PhaseUs);

        public OnlineWorldAction(ulong instance, int actionId, ulong startedTick, int startOffsetUs, int entryUs,
            int phaseUs, ulong observedTick, int observedOffsetUs)
        {
            Instance = instance;
            ActionId = actionId;
            StartedTick = startedTick;
            StartOffsetUs = startOffsetUs;
            EntryUs = entryUs;
            PhaseUs = phaseUs;
            ObservedTick = observedTick;
            ObservedOffsetUs = observedOffsetUs;
        }
    }

    internal readonly struct OnlineActionFrame
    {
        public readonly WorldActionState Action;
        public readonly long ElapsedUs;
        public readonly long WorldUs;
        public readonly double MoveX;
        public readonly double MoveZ;

        public OnlineActionFrame(WorldActionState action, long elapsedUs, long worldUs, double moveX, double moveZ)
        {
            Action = action;
            ElapsedUs = elapsedUs;
            WorldUs = worldUs;
            MoveX = moveX;
            MoveZ = moveZ;
        }

        public static long StartUs(WorldActionState action) =>
            (long)action.StartedTick * WorldActionMotor.StepUs + action.StartOffsetUs;
    }

    internal readonly struct OnlineCombatHit
    {
        public readonly long Attacker;
        public readonly ulong Instance;
        public readonly int ActionId;
        public readonly string ClipId;
        public readonly long Target;
        public readonly int HitEffectId;
        public readonly int SourceRoleId;
        public readonly cfg.ZZZ.ElementType DamageElement;
        public readonly bool Critical;
        public readonly bool AppliedAnomaly;
        public readonly Game.Online.Protocol.AnomalyDamageKind AnomalyKind;
        public readonly float Damage;
        public readonly float RemainingHp;
        public readonly ulong Revision;
        public readonly ulong Tick;
        public readonly uint OffsetUs;

        public OnlineCombatHit(long attacker, ulong instance, int actionId, string clipId, long target, int hitEffectId,
            float damage, float remainingHp, ulong revision, ulong tick, uint offsetUs,
            int sourceRoleId = 0, cfg.ZZZ.ElementType damageElement = cfg.ZZZ.ElementType.None, bool critical = false,
            bool appliedAnomaly = false, Game.Online.Protocol.AnomalyDamageKind anomalyKind = default)
        {
            Attacker = attacker;
            Instance = instance;
            ActionId = actionId;
            ClipId = clipId;
            Target = target;
            HitEffectId = hitEffectId;
            SourceRoleId = sourceRoleId;
            DamageElement = damageElement;
            Critical = critical;
            AppliedAnomaly = appliedAnomaly;
            AnomalyKind = anomalyKind;
            Damage = damage;
            RemainingHp = remainingHp;
            Revision = revision;
            Tick = tick;
            OffsetUs = offsetUs;
        }
    }

    internal sealed class OnlineCombatTarget
    {
        public long EntityId { get; }
        public float X { get; }
        public float Y { get; }
        public float Z { get; }
        public float Radius { get; }
        public float HalfHeight { get; }
        public float Hp { get; private set; }
        public float MaxHp { get; }
        public ulong Revision { get; private set; }
        public OnlineCombatHit? LastHit { get; private set; }
        // 以入场快照为下界，乱序到达的伤害可独立通知，但不能回滚生命值。
        private ulong _delivered;
        private readonly HashSet<ulong> _outOfOrder = new();

        public OnlineCombatTarget(long entityId, float x, float y, float z, float radius, float halfHeight,
            float hp, float maxHp, ulong revision)
        {
            EntityId = entityId;
            X = x;
            Y = y;
            Z = z;
            Radius = radius;
            HalfHeight = halfHeight;
            Hp = hp;
            MaxHp = maxHp;
            _delivered = Revision = revision;
        }

        public bool Apply(OnlineCombatHit hit)
        {
            if (hit.Target != EntityId || hit.Revision <= _delivered) return false;
            if (hit.Revision > Revision)
            {
                if (hit.RemainingHp > Hp) return false;
                Hp = hit.RemainingHp;
                Revision = hit.Revision;
                LastHit = hit;
            }
            if (hit.Revision != _delivered + 1) return _outOfOrder.Add(hit.Revision);
            ++_delivered;
            while (_outOfOrder.Remove(_delivered + 1)) ++_delivered;
            return true;
        }
    }

    internal sealed class OnlineWorldActor
    {
        public readonly long PlayerId;
        public readonly int CharacterDefinitionId;
        public OnlineWorldPose Pose { get; private set; }
        public bool IsMoving { get; private set; }
        public int ActionId { get; private set; }
        public ulong ActionRevision { get; private set; }
        public long PoseUs { get; private set; }
        private const int ActionHistoryCapacity = 16;
        private readonly Queue<OnlineWorldAction> _actionStarts = new();
        private ulong _latestActionInstance;
        private WorldMotionCheckpoint? _previousMotion;
        private long _previousPoseUs;

        public OnlineWorldActor(long playerId, int characterDefinitionId, OnlineWorldPose pose,
            OnlineWorldAction? initialAction = null)
        {
            PlayerId = playerId;
            CharacterDefinitionId = characterDefinitionId;
            Pose = pose;
            if (initialAction is { } action)
            {
                PoseUs = action.ObservedUs;
                ApplyAuthoritativeAction(action);
            }
        }

        public void ApplyAction(int actionId)
        {
            ActionId = actionId;
            ActionRevision++;
        }

        public void ApplyAuthoritativeAction(OnlineWorldAction action)
        {
            if (action.Instance <= _latestActionInstance) return;
            _latestActionInstance = action.Instance;
            if (_actionStarts.Count == ActionHistoryCapacity) _actionStarts.Dequeue();
            _actionStarts.Enqueue(action);
        }

        public void ApplyPose(OnlineWorldPose pose, ulong tick)
        {
            float x = pose.X - Pose.X;
            float z = pose.Z - Pose.Z;
            IsMoving = x * x + z * z > 0.000001f;
            _previousMotion = Pose.Movement;
            _previousPoseUs = PoseUs;
            PoseUs = ((long)tick + 1) * WorldActionMotor.StepUs;
            Pose = pose;
        }

        public bool TryGetPresentation(long timeUs, out OnlineActionFrame frame)
        {
            if (Pose.Movement is not { } newest)
            {
                if (_actionStarts.Count == 0)
                {
                    frame = default;
                    return false;
                }
                var initial = _actionStarts.Peek();
                frame = new OnlineActionFrame(initial.State, initial.ObservedUs - OnlineActionFrame.StartUs(initial.State),
                    initial.ObservedUs, 0d, 0d);
                return true;
            }

            long sampleUs = _previousMotion.HasValue ? Math.Clamp(timeUs, _previousPoseUs, PoseUs) : PoseUs;
            var previous = _previousMotion ?? newest;
            var action = previous.Action;
            if (newest.Action.Instance >= action.Instance && OnlineActionFrame.StartUs(newest.Action) <= sampleUs)
                action = newest.Action;

            // 优先在确认的起点播放可靠动作。快照也携带实例，可用于恢复跨过的消息。
            foreach (var started in _actionStarts)
            {
                if (started.Instance <= action.Instance) continue;
                if (OnlineActionFrame.StartUs(started.State) > sampleUs) break;
                action = started.State;
            }

            // 方向取服务器已消费的世界空间输入。新一代输入触发切换时，给新动作使用该方向。
            var move = sampleUs >= PoseUs ||
                (previous.Generation != newest.Generation && action.Instance == newest.Action.Instance &&
                 action.Instance != previous.Action.Instance) ? newest : previous;
            long elapsedUs = Math.Max(0L, sampleUs - OnlineActionFrame.StartUs(action));
            frame = new OnlineActionFrame(action, elapsedUs, sampleUs, move.MoveX, move.MoveZ);
            return true;
        }
    }
}
