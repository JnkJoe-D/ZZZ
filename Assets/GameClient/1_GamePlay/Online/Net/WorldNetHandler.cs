using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Game.Framework;
using Game.Online.Protocol;
using Game.Online.Motion;
using Google.Protobuf;

namespace Game.GamePlay.Online
{
    /// <summary>世界票据与 KCP 消息在此转换为场景会话可消费的数据。</summary>
    internal sealed class WorldNetHandler : IDisposable
    {
        private const uint JoinRequestSequence = 1;
        private readonly KcpClientChannel _channel;
        private readonly OnlineWorldEndpoint _endpoint;

        public event Action<long, ulong, OnlineWorldActor[], OnlineCombatTarget> Joined;
        public event Action<OnlineCombatHit> CombatHit;
        public event Action<OnlineWorldActor> ActorJoined;
        public event Action<long> ActorLeft;
        public event Action<long, int> ActorAction;
        public event Action<long, OnlineWorldAction> ActionStarted;
        public event Action<ulong, OnlineWorldPose[]> Snapshot;
        public event Action<string> Closed;
        public event Action<int[]> PartyRoster;
        public event Action<WorldPartyActionState> PartyAction;
        public event Action<WorldChainState> ChainState;
        public event Action<ulong, WorldPose> PartyPose;

        public WorldNetHandler(OnlineWorldEndpoint endpoint)
        {
            _endpoint = endpoint;
            _channel = new KcpClientChannel(endpoint.Mtu);
            _channel.Connected += SendJoin;
            _channel.Received += Receive;
            _channel.Closed += reason => Closed?.Invoke(reason);
        }

        public static async Task<(OnlineWorldEndpoint Endpoint, OnlineRoster Roster)> RequestTicketAsync(
            OnlineControlProtocol protocol, OnlineWorldCompatibility compatibility, CancellationToken token)
        {
            var request = new GetWorldTicketRequest
            {
                Compatibility = compatibility.ToMessage(),
                ReplacePartyAdmission = compatibility.UsesParty
            };
            var reply = await protocol.ExchangeAsync(MessageId.GetWorldTicket, request, token);
            var ticket = reply.WorldTicket;
            if (ticket != null && ticket.MapRevision != compatibility.MapRevision)
                throw new OnlineRequestException(OnlineControlProtocol.Message(OnlineCode.WorldModeMismatch), false);
            if (ticket != null && !compatibility.Matches(ticket.Compatibility))
                throw new OnlineRequestException(OnlineControlProtocol.Message(OnlineCode.WorldActionDataMismatch), false);
            if (ticket == null || string.IsNullOrEmpty(ticket.Ticket) || !IPAddress.TryParse(ticket.Host, out var address) ||
                !IPAddress.IsLoopback(address) || ticket.Port == 0 || ticket.Port > ushort.MaxValue ||
                ticket.MapId != "first-plaza" || ticket.TickRate == 0 || ticket.TickRate > 1000 ||
                ticket.ValidForSeconds == 0 || ticket.Mtu != 1200 || !IsFinite(ticket.ArenaHalfSize) || ticket.ArenaHalfSize <= 0)
                throw new OnlineRequestException("世界票据与当前本机地图不兼容。", false);

            if (compatibility.UsesParty && reply.Roster == null)
                throw new OnlineRequestException("服务端缺少队伍入场档案，请使用匹配的服务端版本。", false);

            var endpoint = new OnlineWorldEndpoint(ticket.Host, (ushort)ticket.Port, ticket.Ticket,
                ticket.TickRate, ticket.ArenaHalfSize, (int)ticket.Mtu, compatibility);
            var roster = compatibility.UsesParty ? OnlineControlProtocol.ReadRoster(reply.Roster) : null;
            return (endpoint, roster);
        }

        public uint RoundTripMilliseconds => _channel.RoundTripMilliseconds;

        public void Connect() => _channel.Connect(_endpoint.Address, _endpoint.Port);
        public void Tick() => _channel.Tick();

        public void SendMove(uint sequence, float x, float z) =>
            Send(MessageId.MoveInput, 0, new WorldMoveInput { InputSequence = sequence, MoveX = x, MoveZ = z }, false);

        public void SendAction(int actionId) =>
            Send(MessageId.WorldActionInput, 0, new WorldActionInput { ActionId = actionId }, true);

        public void SendMoveEdge(uint generation, bool pressed, float x, float z, float rawX, float rawZ,
            uint semanticPhase = 0)
        {
            var message = new WorldMoveEdge
            {
                Generation = generation, Pressed = pressed, MoveX = x, MoveZ = z, RawX = rawX, RawZ = rawZ
            };
            if (semanticPhase != 0) message.SemanticPhase = semanticPhase;
            Send(MessageId.WorldMoveEdge, 0, message, true);
        }

        public void SendMoveDirection(uint generation, uint sequence, float x, float z, float rawX, float rawZ) =>
            Send(MessageId.WorldMoveDirection, 0, new WorldMoveDirection
            {
                Generation = generation, SampleSequence = sequence, MoveX = x, MoveZ = z, RawX = rawX, RawZ = rawZ
            }, false);

        public void SendStrike(uint sequence, ulong sourceActionInstance) =>
            Send(MessageId.WorldStrikeInput, 0, new WorldStrikeInput
            {
                InputSequence = sequence, SourceActionInstance = sourceActionInstance
            }, true);

        public void SendEvade(uint sequence, bool pressed, bool startsAction) =>
            Send(MessageId.WorldEvadeInput, 0, new WorldEvadeInput
            {
                InputSequence = sequence, Pressed = pressed, StartsAction = startsAction
            }, true);

        public void SendPartyAction(WorldPartyActionIntent action)
        {
            Send(MessageId.WorldPartyActionIntent, 0, action, true);
            // 只推进发包，避免预测切人时重入收包回调。按键与意图仍走同一可靠队列。
            if (action.SwitchThreat != null) _channel.TickOutgoing();
        }
        public void SendChainChoice(WorldChainChoice choice) =>
            Send(MessageId.WorldChainChoice, 0, choice, true);
        public void SendPartyInput(WorldPartyInput input) =>
            Send(MessageId.WorldPartyInput, 0, input, true);
        public void SendPartyPose(WorldPartyPoseSample pose) =>
            Send(MessageId.WorldPartyPoseSample, 0, pose, false);

        private void SendJoin() =>
            Send(MessageId.JoinWorld, JoinRequestSequence, new WorldJoinRequest
            {
                Ticket = _endpoint.Ticket,
                Compatibility = _endpoint.Compatibility.ToMessage()
            }, true);

        private void Send(MessageId id, uint sequence, IMessage message, bool reliable) =>
            _channel.Send(PacketCodec.Encode((ushort)id, sequence, message.ToByteArray()), reliable);

        private void Receive(ArraySegment<byte> data, bool reliable)
        {
            if (!PacketCodec.TryReadDatagram(data, out var id, out var sequence, out var payload))
                return;

            try
            {
                switch ((MessageId)id)
                {
                    case MessageId.JoinWorld when reliable && sequence == JoinRequestSequence:
                        var reply = WorldJoinReply.Parser.ParseFrom(payload.Array, payload.Offset, payload.Count);
                        if (reply.Code == OnlineCode.Ok)
                        {
                            Joined?.Invoke(reply.EntityId, reply.Tick, reply.Actors.Select(ReadActor).ToArray(),
                                _endpoint.Compatibility.UsesCombat || (_endpoint.Compatibility.UsesParty && reply.CombatTarget != null)
                                    ? ReadCombatTarget(reply.CombatTarget) : null);
                            if (_endpoint.Compatibility.UsesParty)
                            {
                                PartyRoster?.Invoke(reply.PartyRoles.ToArray());
                                foreach (var member in reply.Actors.SelectMany(actor => actor.PartyMembers))
                                    PartyAction?.Invoke(member);
                                if (reply.Chain != null) ChainState?.Invoke(reply.Chain);
                            }
                        }
                        else
                            Closed?.Invoke(reply.Code switch
                            {
                                OnlineCode.WorldFull => "世界已满，请稍后重试。",
                                OnlineCode.WorldModeMismatch or OnlineCode.WorldActionDataMismatch or OnlineCode.WorldCharacterUnsupported
                                    => OnlineControlProtocol.Message(reply.Code),
                                _ => "入场被拒绝，请重新获取票据。"
                            });
                        break;
                    case MessageId.WorldActorJoined when reliable && sequence == 0:
                        var info = WorldActorInfo.Parser.ParseFrom(payload.Array, payload.Offset, payload.Count);
                        ActorJoined?.Invoke(ReadActor(info));
                        if (_endpoint.Compatibility.UsesParty)
                            foreach (var member in info.PartyMembers) PartyAction?.Invoke(member);
                        break;
                    case MessageId.WorldActorLeft when reliable && sequence == 0:
                        ActorLeft?.Invoke(WorldActorLeft.Parser.ParseFrom(payload.Array, payload.Offset, payload.Count).EntityId);
                        break;
                    case MessageId.WorldActorAction when reliable && sequence == 0 && !_endpoint.Compatibility.UsesAuthority:
                        var action = WorldActorAction.Parser.ParseFrom(payload.Array, payload.Offset, payload.Count);
                        if (action.EntityId > 0 && action.ActionId > 0)
                            ActorAction?.Invoke(action.EntityId, action.ActionId);
                        break;
                    case MessageId.WorldChainState when reliable && sequence == 0 && _endpoint.Compatibility.UsesParty:
                        ChainState?.Invoke(WorldChainState.Parser.ParseFrom(payload.Array, payload.Offset, payload.Count));
                        break;
                    case MessageId.WorldPartyActionState when reliable && sequence == 0 && _endpoint.Compatibility.UsesParty:
                        PartyAction?.Invoke(WorldPartyActionState.Parser.ParseFrom(payload.Array, payload.Offset, payload.Count));
                        break;
                    case MessageId.WorldActionStarted when reliable && sequence == 0 && _endpoint.Compatibility.UsesAuthority:
                        var started = WorldActionStarted.Parser.ParseFrom(payload.Array, payload.Offset, payload.Count);
                        if (started.EntityId <= 0)
                            throw new InvalidDataException("世界服务器返回了无效的动作角色。");
                        ActionStarted?.Invoke(started.EntityId, ReadAction(started.Action));
                        break;
                    case MessageId.WorldCombatHit when reliable && sequence == 0 &&
                        (_endpoint.Compatibility.UsesCombat || _endpoint.Compatibility.UsesParty):
                        CombatHit?.Invoke(ReadCombatHit(WorldCombatHit.Parser.ParseFrom(payload.Array, payload.Offset, payload.Count)));
                        break;
                    case MessageId.WorldSnapshot when !reliable && sequence == 0:
                        var snapshot = WorldSnapshot.Parser.ParseFrom(payload.Array, payload.Offset, payload.Count);
                        if (_endpoint.Compatibility.UsesParty)
                        {
                            foreach (var pose in snapshot.Actors)
                            {
                                ReadPose(pose);
                                PartyPose?.Invoke(snapshot.Tick, pose);
                            }
                        }
                        else Snapshot?.Invoke(snapshot.Tick, snapshot.Actors.Select(ReadPose).ToArray());
                        break;
                }
            }
            catch (InvalidProtocolBufferException)
            {
                Closed?.Invoke("世界服务器返回了无效消息。");
            }
            catch (InvalidDataException ex)
            {
                Closed?.Invoke(ex.Message);
            }
        }

        private static OnlineCombatTarget ReadCombatTarget(WorldCombatTarget target)
        {
            if (target == null || target.EntityId <= 0 || !IsFinite(target.X) || !IsFinite(target.Y) || !IsFinite(target.Z) ||
                !IsFinite(target.Radius) || target.Radius <= 0 || !IsFinite(target.HalfHeight) || target.HalfHeight <= 0 ||
                !IsFinite(target.Hp) || !IsFinite(target.MaxHp) || target.Hp < 0 || target.MaxHp <= 0 || target.Hp > target.MaxHp)
                throw new InvalidDataException("世界服务器返回了无效的战斗靶标。");

            return new OnlineCombatTarget(target.EntityId, target.X, target.Y, target.Z, target.Radius,
                target.HalfHeight, target.Hp, target.MaxHp, target.Revision);
        }

        private OnlineCombatHit ReadCombatHit(WorldCombatHit hit)
        {
            if (hit.AttackerEntityId <= 0 || hit.TargetEntityId <= 0 || hit.ActionInstance == 0 ||
                hit.ActionId <= 0 || !Guid.TryParse(hit.ClipId, out _) || hit.HitEffectId <= 0 ||
                !IsFinite(hit.Damage) || hit.Damage <= 0 || !IsFinite(hit.RemainingHp) || hit.RemainingHp < 0 ||
                (hit.AppliedAnomaly && hit.DamageElement is not (3 or 4)) ||
                (hit.AnomalyKind != AnomalyDamageKind.None && (hit.Critical || hit.AppliedAnomaly)) ||
                hit.SourceRoleId < 0 || hit.TargetRevision == 0 || hit.OffsetUs > 1_000_000 / _endpoint.TickRate)
                throw new InvalidDataException("世界服务器返回了无效的权威命中。");

            return new OnlineCombatHit(hit.AttackerEntityId, hit.ActionInstance, hit.ActionId, hit.ClipId,
                hit.TargetEntityId, hit.HitEffectId, hit.Damage, hit.RemainingHp, hit.TargetRevision, hit.Tick, hit.OffsetUs,
                hit.SourceRoleId, (cfg.ZZZ.ElementType)hit.DamageElement, hit.Critical, hit.AppliedAnomaly, hit.AnomalyKind);
        }

        private OnlineWorldActor ReadActor(WorldActorInfo info) => new(info.PlayerId, info.CharacterDefinitionId,
            ReadPose(info.Pose), _endpoint.Compatibility.UsesAuthority && !_endpoint.Compatibility.UsesParty ? ReadAction(info.CurrentAction) : null);

        private OnlineWorldAction ReadAction(WorldActionInstance action)
        {
            int stepUs = (int)(1_000_000 / _endpoint.TickRate);
            if (action == null || action.Instance == 0 || action.ActionId <= 0 || action.EntryUs < 0 ||
                action.PhaseUs < 0 || action.StartOffsetUs < 0 || action.StartOffsetUs > stepUs ||
                action.ObservedOffsetUs < 0 || action.ObservedOffsetUs > stepUs ||
                action.ObservedTick < action.StartedTick ||
                (action.ObservedTick == action.StartedTick && action.ObservedOffsetUs < action.StartOffsetUs))
                throw new InvalidDataException("世界服务器返回了无效的权威动作实例。");

            return new OnlineWorldAction(action.Instance, action.ActionId, action.StartedTick, action.StartOffsetUs,
                action.EntryUs, action.PhaseUs, action.ObservedTick, action.ObservedOffsetUs);
        }

        private OnlineWorldPose ReadPose(WorldPose pose)
        {
            if (pose == null || pose.EntityId <= 0 || !IsFinite(pose.X) || !IsFinite(pose.Z) || !IsFinite(pose.YawDegrees))
                throw new InvalidDataException("世界服务器返回了无效角色位姿。");
            var checkpoint = pose.Movement;
            if (checkpoint == null) return new OnlineWorldPose(pose.EntityId, pose.X, pose.Z, pose.YawDegrees);
            var action = ReadAction(checkpoint.Action);
            if (checkpoint.ElapsedUs < 0 || !IsFinite(checkpoint.SourcePhaseUs) || checkpoint.SourcePhaseUs < 0 ||
                !IsFinite(checkpoint.MoveX) || !IsFinite(checkpoint.MoveZ) ||
                !IsFinite(checkpoint.SmoothedMagnitude) || checkpoint.SmoothedMagnitude < 0f || !IsFinite(checkpoint.SmoothVelocity) ||
                !IsFinite(checkpoint.RawX) || !IsFinite(checkpoint.RawZ) ||
                !IsFinite(checkpoint.ResidualX) || !IsFinite(checkpoint.ResidualZ) ||
                !IsFinite(checkpoint.ResidualVelocityX) || !IsFinite(checkpoint.ResidualVelocityZ))
                throw new InvalidDataException("世界服务器返回了无效移动确认。");
            var state = new WorldActionState(action.Instance, action.ActionId, action.StartedTick, action.StartOffsetUs,
                action.EntryUs, action.PhaseUs);
            var frame = new WorldMotionCheckpoint(new WorldActionPose(pose.X, pose.Z, pose.YawDegrees), state,
                checkpoint.ElapsedUs, checkpoint.FromActionId, checkpoint.SourcePhaseUs, checkpoint.Generation,
                checkpoint.SampleSequence, checkpoint.Pressed, checkpoint.MoveX, checkpoint.MoveZ,
                checkpoint.SmoothedMagnitude, checkpoint.SmoothVelocity, checkpoint.EvadePressed,
                new Vector2(checkpoint.RawX, checkpoint.RawZ), new Vector2(checkpoint.ResidualX, checkpoint.ResidualZ),
                new Vector2(checkpoint.ResidualVelocityX, checkpoint.ResidualVelocityZ));
            return new OnlineWorldPose(pose.EntityId, pose.X, pose.Z, pose.YawDegrees, frame,
                checkpoint.LastStrikeSequence, checkpoint.LastEvadeSequence);
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        public void Dispose() => _channel.Dispose();
    }
}
